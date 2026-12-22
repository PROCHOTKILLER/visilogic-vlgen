using VisiLogicGenerators.Core.DataTables;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Function (subroutine) existing in the project; <see cref="FunctionType"/> 3 denotes a user subroutine.</summary>
public sealed record SnapshotFunction(int FuncId, string Name, int FunctionType);

/// <summary>Operand existing in the project (<c>LdrOperands</c>).</summary>
public sealed record SnapshotOperand(int Type, int Address, string Description);

/// <summary>Numeric constant (operand of type 37) existing in the project.</summary>
public sealed record SnapshotConstant(int Address, decimal Value);

/// <summary>HMI screen existing in the project (<c>Pages</c>); <see cref="ElementCount"/> is the number of its elements in <c>HMI_Elements</c>.</summary>
public sealed record SnapshotPage(int Id, string Description, int Guid, int ModuleId)
{
    /// <summary>Number of HMI elements of the screen (0 = empty screen).</summary>
    public int ElementCount { get; init; }
}

/// <summary>
/// HMI screen element (<c>HMI_Elements</c>) with the columns needed to edit screens; <see cref="Binary"/> is the property bag (null when the element has none).
/// </summary>
public sealed record SnapshotHmiElement(
    int Id,
    int DisplayId,
    int Guid,
    int Type,
    int VarType,
    int Xs,
    int Ys,
    int Dx,
    int Dy,
    string Text,
    int FontNumber,
    int ColorFore,
    int ColorBack,
    int ColorForeTouch,
    int ColorBackTouch,
    int Flat3D,
    int TouchOprndAddr,
    int VisibleOpAddr,
    int VarOprndType,
    int VarOprndAddr,
    byte[]? Binary);

/// <summary>Binding of an HMI element to an operand (<c>HMI_Operands</c>); <see cref="Purpose"/> 1 = variable, 2 = touch, 5 = visibility.</summary>
public sealed record SnapshotHmiOperand(int ElementId, int Type, int Address, int Purpose);

/// <summary>Trend existing in the project; <see cref="CurveCount"/> is the number of curves (grouped by CurveID).</summary>
public sealed record SnapshotTrend(int TrendId, string Name, int HistoryPoints, int CurveCount);

/// <summary>Ladder rung (<c>LdrStrips</c>): <see cref="Label"/> is <c>LblName</c>, <see cref="Comment"/> is the rung comment.</summary>
public sealed record SnapshotStrip(int StripId, int FuncId, int SeqNum, bool IsReturn, string Comment, string Label, int Height);

/// <summary>Rung element (<c>LdrElements</c>), including 100 and 101 lines; <see cref="Flow"/> is <c>LineFlowDirection</c>.</summary>
public sealed record SnapshotElement(int ElementId, int StripId, int Type, int Xs, int Ys, int Dx, int Dy, int Flow);

/// <summary>Binding of an element to an operand (<c>LdrElmsOprs</c>); the <see cref="Address"/> of a constant (type 37) is its index.</summary>
public sealed record SnapshotBinding(int ElementId, int Type, int Address, int InIdx, int OutIdx);

/// <summary>Row of the edge table (<c>RiseFallTbl</c>) of a 202 or 203 contact.</summary>
public sealed record SnapshotRiseFall(int RiseFallId, int ElementId, int StripId, int Index);

/// <summary>Hardware element of the project (<c>HW_Elements</c>): unit (GT1), I/O configuration (GT2) or module (GT3, rail 1, position 1..8).</summary>
public sealed record SnapshotHwElement(int ElementId, int GeneralType, string Model, int RailIndex, int Position);

/// <summary>Row of <c>HW_Elements_Operands</c>: a plain input/output (IOID -1) or an operand slot of a Memory Linked channel.</summary>
public sealed record SnapshotHwOperand(
    int ElementId,
    int IoId,
    int IoGeneralType,
    int IoType,
    int IoGeneralIndex,
    int OperandIndex,
    int OperandType,
    int Address,
    int NetworkId,
    int FilterType,
    int Units);

/// <summary>
/// State read from the project database that the planner needs: identifier maxima, name lists and written operands.
/// </summary>
/// <remarks>
/// [ARCHITECTURE AND ADR]
/// The snapshot is pure data (no OleDb types), so <see cref="ProjectPlanner"/> is tested without the Jet provider.
/// [WARNINGS AND CONSEQUENCES]
/// The value of ProjectTable 58 (project signature) never gets into the snapshot; only its length is kept.
/// </remarks>
public sealed class ProjectSnapshot
{
    /// <summary>
    /// Schema profile of the project database (family and existing tables/columns); null = full schema of the current family
    /// (a hand-built snapshot, e.g. in tests), so the planner does not apply the restrictions of families C and D.
    /// </summary>
    public ProjectSchemaProfile? Schema { get; init; }

    /// <summary>
    /// Raw font data by font number, read only for Compact (<c>tblFonts.FontHeader</c>) and legacy
    /// (<c>Fonts.FontBitmaps</c>) projects; empty otherwise.
    /// </summary>
    public IReadOnlyDictionary<int, byte[]> HmiFonts { get; init; } = new Dictionary<int, byte[]>();

    public int MaxStripId { get; init; }

    public int MaxElementId { get; init; }

    public int MaxRiseFallId { get; init; }

    public int MaxFuncId { get; init; }

    public int MaxHmiElementId { get; init; }

    public int MaxPageId { get; init; }

    public int MaxTrendId { get; init; }

    /// <summary>Highest GUID among HMI elements, screens, DLU, palettes and functions; new GUIDs follow consecutively.</summary>
    public int MaxGuid { get; init; }

    public IReadOnlyList<SnapshotFunction> Functions { get; init; } = [];

    public IReadOnlyList<SnapshotOperand> Operands { get; init; } = [];

    public IReadOnlyList<SnapshotConstant> Constants { get; init; } = [];

    public IReadOnlyList<SnapshotPage> Pages { get; init; } = [];

    /// <summary>Startup page of the project: the screen with the lowest <c>Id</c> in module 1 (null when the project has no such page).</summary>
    public SnapshotPage? StartupPage => Pages.Where(p => p.ModuleId == 1).OrderBy(p => p.Id).FirstOrDefault();

    public IReadOnlyList<SnapshotTrend> Trends { get; init; } = [];

    /// <summary>Rungs of all functions (needed only by the <c>ladder</c> section; empty by default).</summary>
    public IReadOnlyList<SnapshotStrip> Strips { get; init; } = [];

    /// <summary>Elements of all rungs (needed only by the <c>ladder</c> section; empty by default).</summary>
    public IReadOnlyList<SnapshotElement> Elements { get; init; } = [];

    /// <summary>Bindings of elements to operands (needed only by the <c>ladder</c> section; empty by default).</summary>
    public IReadOnlyList<SnapshotBinding> Bindings { get; init; } = [];

    /// <summary>Rows of the edge table (needed only by the <c>ladder</c> section; empty by default).</summary>
    public IReadOnlyList<SnapshotRiseFall> RiseFalls { get; init; } = [];

    /// <summary>Operands (type, address) already written by existing rungs (<c>OprndOutIdx &gt; 0</c>).</summary>
    public IReadOnlySet<(int Type, int Address)> WrittenOperands { get; init; } = new HashSet<(int Type, int Address)>();

    /// <summary>Elements of all HMI screens (needed only by <c>displays.operations</c>; empty by default).</summary>
    public IReadOnlyList<SnapshotHmiElement> HmiElements { get; init; } = [];

    /// <summary>Rows of <c>HMI_Operands</c> (needed only by <c>displays.operations</c>; empty by default).</summary>
    public IReadOnlyList<SnapshotHmiOperand> HmiOperands { get; init; } = [];

    /// <summary>Whether <c>DownloadDLUs</c> has a free slot (<c>TopicType</c> -1, <c>InUse</c> False) serving as the pattern for a removed HMI element.</summary>
    public bool HasFreeDluSlot { get; init; }

    /// <summary>Hardware elements of the project (<c>HW_Elements</c>); empty when the table is missing.</summary>
    public IReadOnlyList<SnapshotHwElement> HwElements { get; init; } = [];

    /// <summary>Rows of <c>HW_Elements_Operands</c> (plain I/O and Memory Linked slots); empty when the table is missing.</summary>
    public IReadOnlyList<SnapshotHwOperand> HwOperands { get; init; } = [];

    /// <summary>Inputs (type 9) and outputs (type 10) used in the ladder (<c>LdrElmsOprs</c>).</summary>
    public IReadOnlySet<(int Type, int Address)> IoUsedInLadder { get; init; } = new HashSet<(int Type, int Address)>();

    /// <summary>Inputs (type 9) and outputs (type 10) used in HMI (<c>HMI_Operands</c>, variable of an <c>HMI_Elements</c> element).</summary>
    public IReadOnlySet<(int Type, int Address)> IoUsedInHmi { get; init; } = new HashSet<(int Type, int Address)>();

    /// <summary>Length of the ProjectTable 58 value (0 = none); it depends on the signature date, correctness is judged by <see cref="ProjectSignature"/>.</summary>
    public int Pt58Length { get; init; }

    /// <summary>
    /// Data Tables rows of <c>PLC_DB_Blocks</c>; null when the table is missing or the block cannot be read
    /// (the reason is in <see cref="DataTablesProblem"/>). Default: a project without tables.
    /// </summary>
    public PlcDbImage? DataTables { get; init; } = PlcDbImage.Empty;

    /// <summary>Why <see cref="DataTables"/> is null.</summary>
    public string? DataTablesProblem { get; init; }
}
