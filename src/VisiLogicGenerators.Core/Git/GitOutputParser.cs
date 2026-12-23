using System.Globalization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Git;

/// <summary>Pure parsers of the NUL separated (<c>-z</c>) output of git.</summary>
public static class GitOutputParser
{
    /// <summary>Output of <c>ls-tree -r -z -l</c>: records <c>mode type oid size TAB path</c>.</summary>
    public static IReadOnlyList<GitTreeEntry> ParseTree(string output)
    {
        ArgumentNullException.ThrowIfNull(output);

        var entries = new List<GitTreeEntry>();
        foreach (var record in output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var tab = record.IndexOf('\t', StringComparison.Ordinal);
            if (tab < 0 || tab == record.Length - 1)
            {
                throw Corrupt();
            }

            // The size column is padded with spaces, hence the removal of empty parts.
            var head = record[..tab].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (head.Length != 4)
            {
                throw Corrupt();
            }

            long? size = null;
            if (head[3] != "-")
            {
                if (!long.TryParse(head[3], NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                {
                    throw Corrupt();
                }

                size = value;
            }

            entries.Add(new GitTreeEntry(record[(tab + 1)..], head[1], size));
        }

        return entries;
    }

    /// <summary>Output of <c>diff --name-status -z</c>: a status token followed by one path, or two for renames and copies.</summary>
    public static IReadOnlyList<GitFileChange> ParseNameStatus(string output)
    {
        ArgumentNullException.ThrowIfNull(output);

        var changes = new List<GitFileChange>();
        if (output.Length == 0)
        {
            return changes;
        }

        if (output[^1] != '\0')
        {
            throw Corrupt();
        }

        var tokens = output[..^1].Split('\0');
        var index = 0;
        while (index < tokens.Length)
        {
            var status = tokens[index++];
            var kind = status.Length == 0 ? throw Corrupt() : KindOf(status);
            var paths = kind is GitChangeKind.Renamed or GitChangeKind.Copied ? 2 : 1;
            if (index + paths > tokens.Length)
            {
                throw Corrupt();
            }

            var oldPath = paths == 2 ? tokens[index++] : null;
            var path = tokens[index++];
            if (path.Length == 0 || oldPath is { Length: 0 })
            {
                throw Corrupt();
            }

            changes.Add(new GitFileChange(kind, path, oldPath));
        }

        return changes;
    }

    // R and C carry a similarity score (R087); the other letters stand alone.
    private static GitChangeKind KindOf(string status) => status[0] switch
    {
        'A' when status.Length == 1 => GitChangeKind.Added,
        'D' when status.Length == 1 => GitChangeKind.Deleted,
        'M' when status.Length == 1 => GitChangeKind.Modified,
        'T' when status.Length == 1 => GitChangeKind.TypeChanged,
        'U' when status.Length == 1 => GitChangeKind.Unmerged,
        'R' when IsScore(status) => GitChangeKind.Renamed,
        'C' when IsScore(status) => GitChangeKind.Copied,
        _ => throw Corrupt(),
    };

    private static bool IsScore(string status) => status.Skip(1).All(char.IsAsciiDigit);

    private static GitException Corrupt() => new(GitIssueCodes.GitFailed, CoreText.Git_BadOutput);
}
