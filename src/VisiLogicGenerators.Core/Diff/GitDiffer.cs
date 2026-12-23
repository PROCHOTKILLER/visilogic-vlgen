using System.Data.OleDb;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Git;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Diff;

/// <summary>How a file of a repository is compared.</summary>
public enum FileDiffKind
{
    Semantic,
    Text,
    Skipped,
}

/// <summary>Differences of one file against its version in a commit; exactly one of the two reports is set.</summary>
public sealed record GitFileDiff(
    string Reference,
    string Commit,
    string Path,
    FileDiffKind Kind,
    ProjectDiffReport? Diff,
    TextDiffReport? TextDiff,
    IReadOnlyList<ToolIssue> Issues);

/// <summary>One changed file of a repository; added and deleted files carry the status only.</summary>
public sealed record GitTreeFileDiff(
    string Path,
    string? OldPath,
    string Status,
    string Kind,
    IReadOnlyDictionary<string, object?>? Counts,
    ProjectDiffReport? Diff,
    TextDiffReport? TextDiff,
    string? Error);

/// <summary>Differences of the working tree against a commit.</summary>
public sealed record GitTreeDiff(
    string Reference,
    string Commit,
    IReadOnlyList<GitTreeFileDiff> Files,
    IReadOnlyList<ToolIssue> Issues);

/// <summary>Facade of <c>diff --ref</c>: the base side comes from a commit, the other side from the working tree.</summary>
public static class GitDiffer
{
    /// <summary>VisiLogic files are compared semantically, .json/.csv/.xml as text, everything else is skipped.</summary>
    public static FileDiffKind KindOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return System.IO.Path.GetExtension(path).ToUpperInvariant() switch
        {
            ".VLP" or ".VLX" or ".VLD" or ".UDB" => FileDiffKind.Semantic,
            ".JSON" or ".CSV" or ".XML" => FileDiffKind.Text,
            _ => FileDiffKind.Skipped,
        };
    }

    /// <summary>Compares one file on disk with its version in <paramref name="reference"/>.</summary>
    public static GitFileDiff DiffFile(
        GitClient client,
        VisiLogicDatabaseOptions database,
        string file,
        string reference,
        DiffSections sections)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(file);

        var kind = KindOf(file);
        if (kind == FileDiffKind.Skipped)
        {
            throw new InvalidDataException(Msg.Format(CoreText.TextDiff_Unsupported, System.IO.Path.GetExtension(file)));
        }

        using var baseFile = GitBaseFile.Open(client, file, reference);
        var full = System.IO.Path.GetFullPath(file);
        var (diff, textDiff, issues) = Compare(database, kind, baseFile, full, sections);
        return new GitFileDiff(reference, baseFile.Commit, full, kind, diff, textDiff, issues);
    }

    /// <summary>Compares every changed tracked file of the repository that contains <paramref name="directory"/>.</summary>
    public static GitTreeDiff DiffTree(
        GitClient client,
        VisiLogicDatabaseOptions database,
        string directory,
        string reference,
        DiffSections sections)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        var commit = client.ResolveCommit(directory, reference);
        var topLevel = client.TopLevel(directory);
        var tree = client.ListTree(topLevel, commit);

        var files = new List<GitTreeFileDiff>();
        var issues = new List<ToolIssue>();
        var skipped = 0;
        foreach (var change in client.DiffNameStatus(topLevel, commit))
        {
            var kind = KindOf(change.Path);
            var entry = new GitTreeFileDiff(change.Path, change.OldPath, StatusName(change.Status), KindName(kind), null, null, null, null);
            if (kind == FileDiffKind.Skipped)
            {
                skipped++;
                files.Add(entry);
                continue;
            }

            if (change.Status is GitChangeKind.Added or GitChangeKind.Deleted or GitChangeKind.Unmerged)
            {
                files.Add(entry);
                continue;
            }

            try
            {
                var basePath = change.OldPath ?? change.Path;
                var treeEntry = GitBaseFile.FindEntry(tree, basePath) ?? throw GitBaseFile.NotInRef(basePath, reference);
                using var baseFile = GitBaseFile.Create(client, topLevel, commit, reference, treeEntry);
                var full = System.IO.Path.GetFullPath(System.IO.Path.Combine(topLevel, change.Path));
                var (diff, textDiff, found) = Compare(database, kind, baseFile, full, sections);
                files.Add(entry with { Counts = CountsOf(diff, textDiff), Diff = diff, TextDiff = textDiff });
                issues.AddRange(found.Select(issue => issue with { Location = change.Path }));
            }
            catch (Exception ex) when (ex is GitException or IOException or InvalidDataException or UnauthorizedAccessException or OleDbException)
            {
                // [ERROR HANDLING AND EDGE CASES]
                // One unreadable file is reported and the comparison of the others goes on.
                files.Add(entry with { Error = ex.Message });
                issues.Add(new ToolIssue(
                    ToolIssueSeverity.Error,
                    GitIssueCodes.FileDiffFailed,
                    Msg.Format(CoreText.Git_FileDiffFailed, change.Path, ex.Message),
                    change.Path));
            }
        }

        if (skipped > 0)
        {
            issues.Add(new ToolIssue(ToolIssueSeverity.Info, GitIssueCodes.FileSkipped, Msg.Format(CoreText.Git_FilesSkipped, skipped)));
        }

        return new GitTreeDiff(reference, commit, files, issues);
    }

    private static (ProjectDiffReport? Diff, TextDiffReport? TextDiff, IReadOnlyList<ToolIssue> Issues) Compare(
        VisiLogicDatabaseOptions database,
        FileDiffKind kind,
        GitBaseFile baseFile,
        string full,
        DiffSections sections)
    {
        if (kind == FileDiffKind.Text)
        {
            var text = TextDiffer.Compare(baseFile.DisplayName, full, TextDiffer.ReadText(baseFile.TempPath), TextDiffer.ReadText(full));
            return (null, text, []);
        }

        var result = ProjectDiffer.Diff(database, baseFile.TempPath, full, sections);

        // The temporary path says nothing to the reader: the report names the commit version instead.
        return (result.Report with { Base = baseFile.DisplayName, File = full }, null, result.Issues);
    }

    private static Dictionary<string, object?> CountsOf(ProjectDiffReport? diff, TextDiffReport? textDiff)
    {
        var counts = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (diff is not null)
        {
            foreach (var (key, value) in ProjectDiffBuilder.Count(diff))
            {
                counts[key] = value;
            }
        }

        if (textDiff is not null)
        {
            counts["linesAdded"] = textDiff.LinesAdded;
            counts["linesRemoved"] = textDiff.LinesRemoved;
        }

        return counts;
    }

    private static string KindName(FileDiffKind kind) => kind switch
    {
        FileDiffKind.Semantic => "semantic",
        FileDiffKind.Text => "text",
        _ => "skipped",
    };

    private static string StatusName(GitChangeKind status) => status switch
    {
        GitChangeKind.Added => "added",
        GitChangeKind.Deleted => "deleted",
        GitChangeKind.Modified => "modified",
        GitChangeKind.Renamed => "renamed",
        GitChangeKind.Copied => "copied",
        GitChangeKind.TypeChanged => "typeChanged",
        _ => "unmerged",
    };
}
