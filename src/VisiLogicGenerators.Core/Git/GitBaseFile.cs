using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Git;

/// <summary>
/// The version of a file from a commit, written to a private temporary directory that <see cref="Dispose"/> removes
/// (the database provider needs a file on disk).
/// </summary>
public sealed class GitBaseFile : IDisposable
{
    private readonly string _workDirectory;

    private GitBaseFile(string workDirectory, string tempPath, string commit, string reference, string repoPath, string topLevel)
    {
        _workDirectory = workDirectory;
        TempPath = tempPath;
        Commit = commit;
        Reference = reference;
        RepoPath = repoPath;
        TopLevel = topLevel;
    }

    /// <summary>The temporary copy; it keeps the extension of the file.</summary>
    public string TempPath { get; }

    public string DisplayName => Reference + ":" + RepoPath;

    public string Commit { get; }

    public string Reference { get; }

    /// <summary>Path relative to the top level, with forward slashes.</summary>
    public string RepoPath { get; }

    public string TopLevel { get; }

    /// <summary>Retrieves the version of <paramref name="filePath"/> (which must exist on disk) from <paramref name="reference"/>.</summary>
    public static GitBaseFile Open(GitClient client, string filePath, string reference)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException(Msg.Format(CoreText.Common_FileMissing, filePath), filePath);
        }

        var full = Path.GetFullPath(filePath);
        var directory = Path.GetDirectoryName(full)!;
        var commit = client.ResolveCommit(directory, reference);
        var topLevel = client.TopLevel(directory);

        // The prefix comes from git, so it does not depend on short names, links or the letter case of the given directory.
        var repoPath = client.ShowPrefix(directory) + Path.GetFileName(full);
        var entry = FindEntry(client.ListTree(topLevel, commit), repoPath)
            ?? throw NotInRef(repoPath, reference);
        return Create(client, topLevel, commit, reference, entry);
    }

    /// <summary>Exact path first, then the single match that differs only in letter case.</summary>
    internal static GitTreeEntry? FindEntry(IReadOnlyList<GitTreeEntry> tree, string repoPath)
    {
        var files = tree.Where(e => e.Type == "blob").ToList();
        var exact = files.Find(e => string.Equals(e.Path, repoPath, StringComparison.Ordinal));
        if (exact is not null)
        {
            return exact;
        }

        var loose = files.FindAll(e => string.Equals(e.Path, repoPath, StringComparison.OrdinalIgnoreCase));
        return loose.Count == 1 ? loose[0] : null;
    }

    internal static GitException NotInRef(string repoPath, string reference) =>
        new(GitIssueCodes.FileNotInRef, Msg.Format(CoreText.Git_FileNotInRef, repoPath, reference));

    /// <summary>Variant for a tree entry that is already known (the tree is listed once for many files).</summary>
    internal static GitBaseFile Create(GitClient client, string topLevel, string commit, string reference, GitTreeEntry entry)
    {
        if (entry.Size > HmiVldArchive.MaxDatabaseBytes)
        {
            throw new GitException(GitIssueCodes.GitFailed, Msg.Format(CoreText.Git_TooLarge, HmiVldArchive.MaxDatabaseBytes));
        }

        var work = HmiVldArchive.CreateWorkDirectory("vlgen_git");
        try
        {
            var target = Path.Combine(work, "base" + Path.GetExtension(entry.Path));
            client.SaveBlob(topLevel, commit, entry.Path, target, HmiVldArchive.MaxDatabaseBytes);
            return new GitBaseFile(work, target, commit, reference, entry.Path, topLevel);
        }
        catch
        {
            HmiVldArchive.TryDeleteDirectory(work);
            throw;
        }
    }

    public void Dispose() => HmiVldArchive.TryDeleteDirectory(_workDirectory);
}
