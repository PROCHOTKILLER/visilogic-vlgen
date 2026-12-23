using System.Diagnostics;
using System.Text;
using VisiLogicGenerators.Core.Git;

namespace VisiLogicGenerators.Tests;

/// <summary>A throwaway repository in the temporary directory, set up with the real git found on PATH.</summary>
internal sealed class GitTestRepository : IDisposable
{
    private readonly string _git;

    public GitTestRepository(bool initialize = true)
    {
        _git = GitClient.FindExecutable(Environment.GetEnvironmentVariable("PATH"))
            ?? throw new InvalidOperationException("The tests need git on PATH.");
        Root = Directory.CreateTempSubdirectory("vlgen_gittest_").FullName;
        if (initialize)
        {
            Run("init", "-q");

            // Line endings must be stored and restored byte for byte.
            Run("config", "core.autocrlf", "false");
        }
    }

    public string Root { get; }

    public string Write(string relativePath, string content) => Write(relativePath, Encoding.UTF8.GetBytes(content));

    public string Write(string relativePath, byte[] content)
    {
        var path = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    public void Commit(string message)
    {
        Run("add", "-A");
        Run("-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgsign=false", "commit", "-q", "-m", message);
    }

    public void Run(params string[] arguments)
    {
        var start = new ProcessStartInfo(_git)
        {
            WorkingDirectory = Root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("git did not start.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        _ = output.GetAwaiter().GetResult();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException("git " + string.Join(' ', arguments) + " failed: " + error);
        }
    }

    public void Dispose()
    {
        try
        {
            // git marks its object files read-only, which blocks a recursive delete on Windows.
            foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(Root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover temporary directory must not fail a test.
        }
    }
}
