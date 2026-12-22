namespace VisiLogicGenerators.Core.Inspection;

/// <summary>
/// Result of <c>vlgen inspect</c> serialized to JSON (camelCase). Sections skipped by the filter are null and do not go into the JSON.
/// </summary>
public sealed record InspectionReport(
    string File,
    string Kind,
    string? DatabaseEntry,
    HardwareInfo? Hardware,
    IReadOnlyList<SubroutineInfo>? Subroutines,
    IReadOnlyList<OperandTypeInfo>? Operands,
    IReadOnlyList<DisplayInfo>? Displays,
    IReadOnlyList<TrendInfo>? Trends,
    IReadOnlyList<DatabaseTableInfo>? Tables,
    IReadOnlyList<LadderSubroutineInfo>? Ladder = null)
{
    /// <summary>Data Tables of the <c>tables</c> section (structure only, no cell data); null when the section is skipped or the data cannot be read.</summary>
    public IReadOnlyList<DataTableInfo>? DataTables { get; init; }
}

/// <summary>One Data Table of the project; <see cref="Rows"/> is the row count.</summary>
public sealed record DataTableInfo(int Id, string Name, long Rows, bool PartOfProject, IReadOnlyList<DataTableColumnInfo> Columns);

/// <summary>A Data Table column; <see cref="Type"/> is the type name or <c>type n</c>, <see cref="Bytes"/> the width in one row.</summary>
public sealed record DataTableColumnInfo(int Id, string Name, string Type, int Elements, int Bytes);

/// <summary>Ladder of one function (<c>ladder</c> section): rungs numbered from 1 in execution order.</summary>
public sealed record LadderSubroutineInfo(string Name, int FuncId, int FunctionType, IReadOnlyList<LadderRungInfo> Rungs);

/// <summary>
/// A ladder rung. <see cref="StripId"/> is the identifier in the database and <see cref="Fingerprint"/> is the content fingerprint (<c>fp1:</c>...);
/// both can be entered in <c>rungExpect</c> of the <c>ladder</c> manifest.
/// </summary>
public sealed record LadderRungInfo(int Number, string? Comment, string? Label, bool IsReturn, int Height, IReadOnlyList<LadderElementInfo> Elements)
{
    public int? StripId { get; init; }

    public string? Fingerprint { get; init; }
}

/// <summary>A rung element; <see cref="Dx"/>, <see cref="Dy"/> and <see cref="Flow"/> are omitted from the JSON when they are 0.</summary>
public sealed record LadderElementInfo(int X, int Y, string Type, int? Dx, int? Dy, int? Flow, IReadOnlyList<LadderOperandInfo> Operands);

/// <summary>Operand on an element pin in text form: <c>MB 257</c>, <c>#100</c> or <c>call:name</c>.</summary>
public sealed record LadderOperandInfo(string Pin, string Operand);

public sealed record HardwareInfo(string? PlcModel, IReadOnlyList<HardwareElementInfo> Elements, int IoAssignments);

/// <summary>
/// A hardware element. The additional fields are omitted from the JSON when there is no data (basic read of older schemas).
/// <see cref="InputsPnp"/> and <see cref="OutputsPnp"/> are the raw text <c>countXtype</c>, groups separated by commas.
/// </summary>
public sealed record HardwareElementInfo(int GeneralType, string Model, int Rail, int Position)
{
    public int? ElementId { get; init; }

    public string? InputsPnp { get; init; }

    public string? OutputsPnp { get; init; }

    /// <summary>Addresses of simple inputs (type I) collapsed into ranges.</summary>
    public IReadOnlyList<HardwareAddressRange>? Inputs { get; init; }

    /// <summary>Addresses of simple outputs (type O) collapsed into ranges.</summary>
    public IReadOnlyList<HardwareAddressRange>? Outputs { get; init; }

    /// <summary>Memory-linked inputs and outputs (AI, AO, HSC, reload, PWM etc.).</summary>
    public IReadOnlyList<HardwareMemoryLinkedInfo>? MemoryLinked { get; init; }
}

/// <summary>A range of consecutive I/O addresses, inclusive at both ends.</summary>
public sealed record HardwareAddressRange(int From, int To);

/// <summary>
/// A single Memory Linked IO of an element. <see cref="Fast"/> and <see cref="Filter"/> apply only to analog inputs (IOGeneralType 3).
/// </summary>
public sealed record HardwareMemoryLinkedInfo(
    int IoId,
    int IoGeneralType,
    string Kind,
    int IoType,
    string? Mode,
    int IoGeneralIndex,
    IReadOnlyList<HardwareOperandBinding> Operands)
{
    public int? FilterType { get; init; }

    public string? Filter { get; init; }

    public bool? Fast { get; init; }
}

/// <summary>An operand assigned to Memory Linked IO; <see cref="NetworkId"/> only when different from 0.</summary>
public sealed record HardwareOperandBinding(int OperandIndex, string Type, int Address)
{
    public int? NetworkId { get; init; }
}

public sealed record SubroutineInfo(int Id, string Name, int Rungs, int Elements, bool HasReturnStrip);

public sealed record OperandTypeInfo(string Type, int Count, string Ranges, IReadOnlyList<OperandInfo> Items);

public sealed record OperandInfo(int Address, string? Description, string? PowerUp, int LadderRefs, int HmiRefs, bool HardwareIo);

/// <summary>
/// An HMI screen. <see cref="Guid"/> is omitted when the schema has no GUID column; <see cref="Details"/> (elements with fields) only for <c>--display</c>.
/// </summary>
public sealed record DisplayInfo(int Id, string? Name, int Elements, int Jumps)
{
    public int? Guid { get; init; }

    public IReadOnlyList<DisplayElementInfo>? Details { get; init; }
}

/// <summary>A screen element operand from <c>HMI_Operands</c>: purpose (variable, touch, limits, visibility, unknown) and the operand as text.</summary>
public sealed record DisplayElementOperandInfo(string Purpose, string Operand);

/// <summary>
/// Screen element details (<c>inspect --section displays --display</c>). Fields without data (the column does not exist in the schema,
/// the property is missing from the bag) are null and disappear from the JSON.
/// </summary>
public sealed record DisplayElementInfo(int Id, int Type, string TypeName)
{
    public int? Guid { get; init; }

    public int? VarType { get; init; }

    public string? VarTypeName { get; init; }

    public int? X { get; init; }

    public int? Y { get; init; }

    public int? W { get; init; }

    public int? H { get; init; }

    public int? OrderIndex { get; init; }

    public int? Flat3D { get; init; }

    public int? FontNumber { get; init; }

    public int? ColorFore { get; init; }

    public int? ColorBack { get; init; }

    public int? ColorForeTouch { get; init; }

    public int? ColorBackTouch { get; init; }

    public string? Text { get; init; }

    public string? Txt1 { get; init; }

    public string? Txt2 { get; init; }

    public string? DrawingText { get; init; }

    public string? Format { get; init; }

    public string? Postfix { get; init; }

    public int? BagFontNumber { get; init; }

    public string? Variable { get; init; }

    public string? Touch { get; init; }

    public string? Visible { get; init; }

    public bool? Keypad { get; init; }

    public IReadOnlyList<DisplayElementOperandInfo>? Operands { get; init; }
}

public sealed record TrendInfo(int Id, string? Name, int SamplingInterval, int HistoryPoints, int Curves);
