using VisiLogicGenerators.Core.DataTables;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>A database table with its row count.</summary>
public sealed record DatabaseTableInfo(string Name, int Rows);

/// <summary>A hardware element; <see cref="ElementId"/>, <see cref="InputsPnp"/> and <see cref="OutputsPnp"/> are null in the basic read (older schemas).</summary>
public sealed record HwElementRow(int GeneralType, string Model, int RailIndex, int ElementPosition)
{
    public int? ElementId { get; init; }

    public string? InputsPnp { get; init; }

    public string? OutputsPnp { get; init; }
}

/// <summary>
/// A hardware operand. The additional fields are null in the basic read; the row then does not build the element lists but counts in the I/O assignments.
/// </summary>
public sealed record HwOperandRow(int TypeCode, int Address)
{
    public int? ElementId { get; init; }

    public int? IoId { get; init; }

    public int? IoGeneralType { get; init; }

    public int? IoType { get; init; }

    public int? IoGeneralIndex { get; init; }

    public int? OperandIndex { get; init; }

    public int? NetworkId { get; init; }

    public int? FilterType { get; init; }

    public int? Units { get; init; }
}

public sealed record FunctionRow(int Id, string Name);

public sealed record StripRow(int StripId, int FuncId, bool IsReturnStrip);

public sealed record ElementRow(int ElementId, int StripId);

public sealed record ElementOperandRow(int ElementId, int TypeCode, int Address);

public sealed record OperandRow(int TypeCode, int Address, string? Description, string? PowerUp, bool PowerUpEnabled);

/// <summary>An HMI screen; <see cref="Guid"/> is null when the schema has no GUID column or the read did not include details.</summary>
public sealed record PageRow(int Id, string? Description)
{
    public int? Guid { get; init; }
}

/// <summary>
/// An HMI screen element. The additional fields are null in the basic read or when the database schema does not have the column
/// (family D lacks, among others, OrderIndex, Flat3D, GUID, VisibleOpAddr). <see cref="Binary"/> is read only for <c>--display</c>.
/// </summary>
public sealed record HmiElementRow(int Id, int DisplayId)
{
    public int? Type { get; init; }

    public int? VarType { get; init; }

    public int? Xs { get; init; }

    public int? Ys { get; init; }

    public int? Dx { get; init; }

    public int? Dy { get; init; }

    public int? OrderIndex { get; init; }

    public int? Flat3D { get; init; }

    public int? Guid { get; init; }

    public int? FontNumber { get; init; }

    public int? ColorFore { get; init; }

    public int? ColorBack { get; init; }

    public int? ColorForeTouch { get; init; }

    public int? ColorBackTouch { get; init; }

    public string? Text { get; init; }

    public byte[]? Binary { get; init; }

    public int? VarOprndType { get; init; }

    public int? VarOprndAddr { get; init; }

    public int? VarKeyPadEntry { get; init; }

    public int? TouchOprndAddr { get; init; }

    public int? VisibleOpAddr { get; init; }
}

/// <summary>
/// An operand used in HMI, trend and curve table columns that <c>HMI_Operands</c> does not reflect (a source for <c>xref</c>).
/// </summary>
/// <param name="Source">Source table: HMI_Elements, Pages, HMIJumps, Trends or Curves.</param>
/// <param name="Role">Column role, e.g. enabled, highlight, keypadSuccess, isDisplayed, jump, eraseHistory.</param>
/// <param name="OwnerId">Id of the element, screen, trend or curve (the screen number for jumps).</param>
/// <param name="PageId">Screen the use belongs to (null for trends and curves).</param>
/// <param name="TypeCode">Operand type code (for columns without a separate type column, a constant from the column definition).</param>
/// <param name="Address">Operand address.</param>
/// <param name="Access">read, write or unknown.</param>
public sealed record OperandRefRow(string Source, string Role, int OwnerId, int? PageId, int TypeCode, int Address, string Access);

public sealed record HmiOperandRow(int ElementId, int TypeCode, int Address, int Purpose);

public sealed record HmiJumpRow(int PageNum);

public sealed record TrendRow(int Id, string? Name, int SamplingInterval, int HistoryPoints);

public sealed record CurveRow(int Id);

/// <summary>A function with its type (<c>FunctionType</c>: 1 = _Start, 2 = 00_MAIN, 3 = user subroutine), needed by the <c>ladder</c> section.</summary>
public sealed record LadderFunctionRow(int Id, string Name, int FunctionType);

/// <summary>A rung with its number (<c>SeqNum</c>), comment, label and height.</summary>
public sealed record LadderStripRow(int StripId, int FuncId, int SeqNum, bool IsReturnStrip, string? Comment, string? Label, int Height);

/// <summary>A ladder element with its geometry (<c>Xs</c>, <c>Ys</c>, <c>Dx</c>, <c>Dy</c>) and line flow direction.</summary>
public sealed record LadderElementRow(int ElementId, int StripId, int Type, int Xs, int Ys, int Dx, int Dy, int Flow);

/// <summary>Binding of an operand to an element; input pin = <c>InIdx</c> (OutIdx 0), output pin = <c>OutIdx</c> (InIdx 0).</summary>
public sealed record LadderBindingRow(int ElementId, int TypeCode, int Address, int InIdx, int OutIdx);

/// <summary>
/// Raw rows read from the database, independent of OleDb (testable without Jet).
/// </summary>
/// <remarks>
/// [ARCHITECTURE AND ADR]
/// A missing table gives an empty list and an entry in <see cref="MissingTables"/>; a section read error goes to <see cref="ReadErrors"/>.
/// </remarks>
public sealed record InspectionSnapshot
{
    public IReadOnlyList<DatabaseTableInfo> Tables { get; init; } = [];

    public IReadOnlyList<HwElementRow> HwElements { get; init; } = [];

    public IReadOnlyList<HwOperandRow> HwOperands { get; init; } = [];

    public IReadOnlyList<FunctionRow> Functions { get; init; } = [];

    public IReadOnlyList<StripRow> Strips { get; init; } = [];

    public IReadOnlyList<ElementRow> Elements { get; init; } = [];

    public IReadOnlyList<ElementOperandRow> ElementOperands { get; init; } = [];

    public IReadOnlyList<OperandRow> Operands { get; init; } = [];

    public IReadOnlyList<PageRow> Pages { get; init; } = [];

    public IReadOnlyList<HmiElementRow> HmiElements { get; init; } = [];

    public IReadOnlyList<HmiOperandRow> HmiOperands { get; init; } = [];

    public IReadOnlyList<HmiJumpRow> HmiJumps { get; init; } = [];

    public IReadOnlyList<TrendRow> Trends { get; init; } = [];

    public IReadOnlyList<CurveRow> Curves { get; init; } = [];

    /// <summary>Data of the <c>ladder</c> section; filled only when the reader was asked for the ladder.</summary>
    public IReadOnlyList<LadderFunctionRow> LadderFunctions { get; init; } = [];

    public IReadOnlyList<LadderStripRow> LadderStrips { get; init; } = [];

    public IReadOnlyList<LadderElementRow> LadderElements { get; init; } = [];

    public IReadOnlyList<LadderBindingRow> LadderBindings { get; init; } = [];

    /// <summary>Operands from HMI, trend and curve columns outside <c>HMI_Operands</c>; filled only for <c>xref</c>.</summary>
    public IReadOnlyList<OperandRefRow> OperandRefs { get; init; } = [];

    /// <summary>Data Tables decoded from <c>PLC_DB_Blocks</c>; null when the table is absent or unreadable (then see <see cref="ReadErrors"/>).</summary>
    public IReadOnlyList<PlcDbTable>? DataTables { get; init; }

    public IReadOnlyList<string> MissingTables { get; init; } = [];

    public IReadOnlyList<string> ReadErrors { get; init; } = [];
}
