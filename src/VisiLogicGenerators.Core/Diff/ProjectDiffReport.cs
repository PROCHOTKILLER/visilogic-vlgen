namespace VisiLogicGenerators.Core.Diff;

/// <summary>
/// Result of <c>vlgen diff</c> (serialized to camelCase JSON). Sections left out by the filter are null and are not written to JSON.
/// </summary>
/// <param name="Base">Base file (the "before" side).</param>
/// <param name="File">Compared file (the "after" side).</param>
public sealed record ProjectDiffReport(
    string Base,
    string File,
    DiffOperands? Operands,
    DiffLadder? Ladder,
    DiffDisplays? Displays,
    DiffHardware? Hardware);

/// <summary>Change of a single field: values as text (null = no value).</summary>
public sealed record DiffFieldChange(string Field, string? Before, string? After);

// ---------------------------------------------------------------- operands

public sealed record DiffOperandRef(string Type, int Address, string? Description);

public sealed record DiffOperandChange(string Type, int Address, IReadOnlyList<DiffFieldChange> Fields);

public sealed record DiffOperands(
    IReadOnlyList<DiffOperandRef> Added,
    IReadOnlyList<DiffOperandRef> Removed,
    IReadOnlyList<DiffOperandChange> Changed);

// ---------------------------------------------------------------- ladder

/// <summary>Added or removed rung: <see cref="Number"/> is counted in the file in which the rung exists.</summary>
public sealed record DiffRungRef(int StripId, int Number, string? Comment, string? Fingerprint);

/// <summary>
/// Rung with the same <c>stripId</c> and a different fingerprint. <see cref="LinesAdded"/> and <see cref="LinesRemoved"/> are the
/// <c>E|typ|x|y|dx|dy|flow|pin=operand;...</c> lines that occur on one side only.
/// </summary>
public sealed record DiffRungChange(
    int StripId,
    int NumberBefore,
    int NumberAfter,
    string? FingerprintBefore,
    string? FingerprintAfter,
    IReadOnlyList<string> LinesAdded,
    IReadOnlyList<string> LinesRemoved);

public sealed record DiffRungComment(int StripId, int Number, string? Before, string? After);

public sealed record DiffRungMove(int StripId, int From, int To);

/// <summary>Ladder changes of one subroutine that exists in both files.</summary>
public sealed record DiffLadderSubroutine(
    string Name,
    IReadOnlyList<DiffRungRef> Added,
    IReadOnlyList<DiffRungRef> Removed,
    IReadOnlyList<DiffRungChange> Changed,
    IReadOnlyList<DiffRungComment> CommentChanged,
    IReadOnlyList<DiffRungMove> Moved);

/// <summary>Subroutine added or removed, together with its number of rungs.</summary>
public sealed record DiffSubroutineRef(string Name, int Rungs);

/// <summary>
/// Rung with the same <c>stripId</c> moved from one subroutine to another (both exist in both files).
/// <see cref="Changed"/> additionally means that the rung fingerprint differs after the move.
/// </summary>
public sealed record DiffRungTransfer(
    int StripId,
    string FromSubroutine,
    string ToSubroutine,
    int FromNumber,
    int ToNumber,
    bool Changed);

public sealed record DiffLadder(
    IReadOnlyList<DiffSubroutineRef> AddedSubroutines,
    IReadOnlyList<DiffSubroutineRef> RemovedSubroutines,
    IReadOnlyList<DiffLadderSubroutine> Subroutines,
    IReadOnlyList<DiffRungTransfer> Transferred);

// ---------------------------------------------------------------- screens

public sealed record DiffDisplayRef(int Id, string? Name);

public sealed record DiffDisplayRename(int Id, string? Before, string? After);

public sealed record DiffElementRef(int Id, int Screen, int Type, string TypeName, string? Text);

public sealed record DiffElementChange(int Id, int Screen, IReadOnlyList<DiffFieldChange> Fields);

public sealed record DiffDisplays(
    IReadOnlyList<DiffDisplayRef> Added,
    IReadOnlyList<DiffDisplayRef> Removed,
    IReadOnlyList<DiffDisplayRename> Renamed,
    IReadOnlyList<DiffElementRef> ElementsAdded,
    IReadOnlyList<DiffElementRef> ElementsRemoved,
    IReadOnlyList<DiffElementChange> ElementsChanged);

// ---------------------------------------------------------------- hardware

/// <summary>Hardware element (module, unit, I/O configuration) identified by the key <c>type/rail/position</c>.</summary>
public sealed record DiffHardwareElementRef(string Key, string Model);

public sealed record DiffHardwareElementChange(string Key, IReadOnlyList<DiffFieldChange> Fields);

/// <summary>Memory Linked IO assignment identified by the key <c>element, channel kind, index</c>.</summary>
public sealed record DiffHardwareAssignmentRef(string Key, string? Mode, string Operands);

public sealed record DiffHardwareAssignmentChange(string Key, IReadOnlyList<DiffFieldChange> Fields);

public sealed record DiffHardware(
    DiffFieldChange? PlcModel,
    IReadOnlyList<DiffHardwareElementRef> ElementsAdded,
    IReadOnlyList<DiffHardwareElementRef> ElementsRemoved,
    IReadOnlyList<DiffHardwareElementChange> ElementsChanged,
    IReadOnlyList<DiffHardwareAssignmentRef> AssignmentsAdded,
    IReadOnlyList<DiffHardwareAssignmentRef> AssignmentsRemoved,
    IReadOnlyList<DiffHardwareAssignmentChange> AssignmentsChanged);
