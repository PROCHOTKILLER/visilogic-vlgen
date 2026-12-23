namespace VisiLogicGenerators.Core.Git;

/// <summary>An entry of a commit tree; <see cref="Size"/> is null for entries without a blob (submodules).</summary>
public sealed record GitTreeEntry(string Path, string Type, long? Size);

/// <summary>Kind of change reported by <c>git diff --name-status</c>.</summary>
public enum GitChangeKind
{
    Added,
    Deleted,
    Modified,
    Renamed,
    Copied,
    TypeChanged,
    Unmerged,
}

/// <summary>A changed file; <see cref="OldPath"/> is set only for renames and copies. Paths are relative to the top level.</summary>
public sealed record GitFileChange(GitChangeKind Status, string Path, string? OldPath);
