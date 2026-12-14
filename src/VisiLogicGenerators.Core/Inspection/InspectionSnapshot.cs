namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Tabela bazy z liczbą wierszy.</summary>
public sealed record DatabaseTableInfo(string Name, int Rows);

/// <summary>Element sprzętu; <see cref="ElementId"/>, <see cref="InputsPnp"/> i <see cref="OutputsPnp"/> są null przy odczycie podstawowym (starsze schematy).</summary>
public sealed record HwElementRow(int GeneralType, string Model, int RailIndex, int ElementPosition)
{
    public int? ElementId { get; init; }

    public string? InputsPnp { get; init; }

    public string? OutputsPnp { get; init; }
}

/// <summary>
/// Operand sprzętu. Pola dodatkowe są null przy odczycie podstawowym; wtedy wiersz nie buduje list elementu, ale liczy się w przypisaniach I/O.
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

public sealed record PageRow(int Id, string? Description);

public sealed record HmiElementRow(int Id, int DisplayId);

public sealed record HmiOperandRow(int ElementId, int TypeCode, int Address, int Purpose);

public sealed record HmiJumpRow(int PageNum);

public sealed record TrendRow(int Id, string? Name, int SamplingInterval, int HistoryPoints);

public sealed record CurveRow(int Id);

/// <summary>Funkcja z typem (<c>FunctionType</c>: 1 = _Start, 2 = 00_MAIN, 3 = podprogram użytkownika), potrzebna sekcji <c>ladder</c>.</summary>
public sealed record LadderFunctionRow(int Id, string Name, int FunctionType);

/// <summary>Szczebel z numerem (<c>SeqNum</c>), komentarzem, etykietą i wysokością.</summary>
public sealed record LadderStripRow(int StripId, int FuncId, int SeqNum, bool IsReturnStrip, string? Comment, string? Label, int Height);

/// <summary>Element drabinki z geometrią (<c>Xs</c>, <c>Ys</c>, <c>Dx</c>, <c>Dy</c>) i kierunkiem przepływu linii.</summary>
public sealed record LadderElementRow(int ElementId, int StripId, int Type, int Xs, int Ys, int Dx, int Dy, int Flow);

/// <summary>Powiązanie operandu z elementem; pin wejściowy = <c>InIdx</c> (OutIdx 0), pin wyjściowy = <c>OutIdx</c> (InIdx 0).</summary>
public sealed record LadderBindingRow(int ElementId, int TypeCode, int Address, int InIdx, int OutIdx);

/// <summary>
/// Surowe wiersze odczytane z bazy, niezależne od OleDb (testowalne bez Jet).
/// </summary>
/// <remarks>
/// [ARCHITEKTURA I ADR]
/// Brakująca tabela daje pustą listę i wpis w <see cref="MissingTables"/>; błąd odczytu sekcji trafia do <see cref="ReadErrors"/>.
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

    /// <summary>Dane sekcji <c>ladder</c>; wypełniane tylko, gdy czytnik poproszono o drabinkę.</summary>
    public IReadOnlyList<LadderFunctionRow> LadderFunctions { get; init; } = [];

    public IReadOnlyList<LadderStripRow> LadderStrips { get; init; } = [];

    public IReadOnlyList<LadderElementRow> LadderElements { get; init; } = [];

    public IReadOnlyList<LadderBindingRow> LadderBindings { get; init; } = [];

    public IReadOnlyList<string> MissingTables { get; init; } = [];

    public IReadOnlyList<string> ReadErrors { get; init; } = [];
}
