using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Git;

/// <summary>Read-only access to a repository through <c>git.exe</c>.</summary>
/// <remarks>
/// [ARCHITECTURE AND ADR]
/// Only reading commands are used (rev-parse, ls-tree, cat-file, diff); the index and the working tree are never written.
/// Arguments are passed as a list (no shell), and repository paths come from git itself, never from user input.
/// </remarks>
public sealed class GitClient
{
    private const int TimeoutSeconds = 120;
    private const int MaxErrorLength = 500;
    private const long MaxTextOutputBytes = 256L * 1024 * 1024;

    private readonly string _executable;

    private GitClient(string executable) => _executable = executable;

    /// <summary>Client for the git found on PATH; a <see cref="GitException"/> (GIT001) when there is none.</summary>
    public static GitClient Create() =>
        FindExecutable(Environment.GetEnvironmentVariable("PATH")) is { } executable
            ? new GitClient(executable)
            : throw new GitException(GitIssueCodes.GitMissing, CoreText.Git_Missing);

    /// <summary>First <c>git.exe</c> in the fully qualified directories of a PATH value; null when not found.</summary>
    public static string? FindExecutable(string? pathVariable)
    {
        if (string.IsNullOrEmpty(pathVariable))
        {
            return null;
        }

        foreach (var entry in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // [WARNINGS AND CONSEQUENCES]
            // Relative entries (and the current directory) are skipped: a git.exe planted in a project folder must not run.
            var directory = entry.Trim('"');
            if (!Path.IsPathFullyQualified(directory))
            {
                continue;
            }

            var candidate = Path.Combine(directory, "git.exe");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Rejects values that git could read as an option or a path inside a tree.</summary>
    public static void ValidateRef(string reference)
    {
        if (string.IsNullOrEmpty(reference)
            || reference.StartsWith('-')
            || reference.Contains(':', StringComparison.Ordinal)
            || reference.Any(char.IsControl))
        {
            throw UnknownRef(reference);
        }
    }

    /// <summary>Top level directory of the work tree that contains <paramref name="directory"/>.</summary>
    public string TopLevel(string directory) => Path.GetFullPath(RevParse(directory, "--show-toplevel"));

    /// <summary>Path of <paramref name="directory"/> relative to the top level (empty, or ending with a slash).</summary>
    public string ShowPrefix(string directory) => RevParse(directory, "--show-prefix");

    /// <summary>Object id of the commit named by <paramref name="reference"/>.</summary>
    public string ResolveCommit(string directory, string reference)
    {
        ValidateRef(reference);
        _ = TopLevel(directory);

        using var output = new MemoryStream();
        var (exitCode, _) = Execute(directory, output, MaxTextOutputBytes, "rev-parse", "--verify", "--quiet", "--end-of-options", reference + "^{commit}");
        var oid = Decode(output).Trim();
        return exitCode == 0 && oid.Length is 40 or 64 && oid.All(char.IsAsciiHexDigit)
            ? oid
            : throw UnknownRef(reference);
    }

    /// <summary>All files of a commit, relative to the top level.</summary>
    public IReadOnlyList<GitTreeEntry> ListTree(string directory, string commit) =>
        GitOutputParser.ParseTree(ReadText(directory, "ls-tree", "-r", "-z", "-l", "--full-tree", commit));

    /// <summary>Files that differ between a commit and the working tree (tracked files only).</summary>
    public IReadOnlyList<GitFileChange> DiffNameStatus(string directory, string commit) =>
        GitOutputParser.ParseNameStatus(
            ReadText(TopLevel(directory), "diff", "--name-status", "-z", "--no-ext-diff", "--no-textconv", "--no-relative", "-M", commit, "--"));

    /// <summary>Writes the content of a file of a commit (checkout filters applied) to a new file.</summary>
    /// <param name="directory">Top level directory of the work tree.</param>
    /// <param name="commit">Commit object id.</param>
    /// <param name="repoPath">Path as returned by <see cref="ListTree"/>.</param>
    /// <param name="targetFile">File to create; it must not exist.</param>
    /// <param name="maxBytes">Size limit of the content.</param>
    public void SaveBlob(string directory, string commit, string repoPath, string targetFile, long maxBytes)
    {
        ArgumentException.ThrowIfNullOrEmpty(commit);
        ArgumentException.ThrowIfNullOrEmpty(repoPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetFile);

        using var output = new FileStream(targetFile, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var (exitCode, error) = Execute(directory, output, maxBytes, "cat-file", "--filters", commit + ":" + repoPath);
        ThrowOnFailure(exitCode, error);
    }

    private static GitException UnknownRef(string? reference) =>
        new(GitIssueCodes.UnknownRef, Msg.Format(CoreText.Git_UnknownRef, reference));

    private static string Decode(MemoryStream stream) => Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);

    private static void ThrowOnFailure(int exitCode, string error)
    {
        if (exitCode == 0)
        {
            return;
        }

        var text = error.Trim();
        if (text.Contains("not a git repository", StringComparison.OrdinalIgnoreCase))
        {
            throw new GitException(GitIssueCodes.NotARepository, CoreText.Git_NotARepository);
        }

        if (text.Length > MaxErrorLength)
        {
            text = text[..MaxErrorLength];
        }

        throw new GitException(GitIssueCodes.GitFailed, Msg.Format(CoreText.Git_Failed, exitCode, text));
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or AggregateException)
        {
            // The process has already ended or cannot be ended; the caller reports the original failure.
        }
    }

    private string RevParse(string directory, string option) => ReadText(directory, "rev-parse", option).TrimEnd('\r', '\n');

    private string ReadText(string directory, params string[] arguments)
    {
        using var output = new MemoryStream();
        var (exitCode, error) = Execute(directory, output, MaxTextOutputBytes, arguments);
        ThrowOnFailure(exitCode, error);
        return Decode(output);
    }

    private (int ExitCode, string Error) Execute(string directory, Stream output, long maxBytes, params string[] arguments)
    {
        var start = new ProcessStartInfo(_executable)
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8,
        };

        // [WARNINGS AND CONSEQUENCES]
        // core.fsmonitor may name a program in the repository configuration; reading must not start it.
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("core.fsmonitor=false");
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        // LC_ALL keeps the messages recognizable; no optional locks, so nothing in .git is rewritten.
        start.Environment["LC_ALL"] = "C";
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";

        // A git hook or alias exports the location of its own repository; the repository of the given file must be used.
        foreach (var name in new[] { "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_PREFIX", "GIT_OBJECT_DIRECTORY", "GIT_COMMON_DIR" })
        {
            start.Environment.Remove(name);
        }

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            throw new GitException(GitIssueCodes.GitFailed, Msg.Format(CoreText.Git_StartFailed, ex.Message), ex);
        }

        var completed = false;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var registration = timeout.Token.Register(() => Kill(process));
        try
        {
            process.StandardInput.Close();
            var errorTask = process.StandardError.ReadToEndAsync();
            var source = process.StandardOutput.BaseStream;
            var buffer = new byte[81920];
            var total = 0L;
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
                if (total > maxBytes)
                {
                    throw new GitException(GitIssueCodes.GitFailed, Msg.Format(CoreText.Git_TooLarge, maxBytes));
                }

                output.Write(buffer, 0, read);
            }

            process.WaitForExit();
            var error = errorTask.GetAwaiter().GetResult();
            if (timeout.IsCancellationRequested)
            {
                throw new GitException(GitIssueCodes.GitFailed, Msg.Format(CoreText.Git_Timeout, TimeoutSeconds));
            }

            completed = true;
            return (process.ExitCode, error);
        }
        finally
        {
            if (!completed)
            {
                Kill(process);
            }
        }
    }
}
