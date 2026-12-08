namespace VisiLogicGenerators.Core.Inspection;

/// <summary>
/// Wynik <c>vlgen inspect</c> serializowany do JSON (camelCase). Sekcje pominięte filtrem mają wartość null i nie trafiają do JSON.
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
    IReadOnlyList<LadderSubroutineInfo>? Ladder = null);

/// <summary>Drabinka jednej funkcji (sekcja <c>ladder</c>): szczeble numerowane od 1 w kolejności wykonania.</summary>
public sealed record LadderSubroutineInfo(string Name, int FuncId, int FunctionType, IReadOnlyList<LadderRungInfo> Rungs);

public sealed record LadderRungInfo(int Number, string? Comment, string? Label, bool IsReturn, int Height, IReadOnlyList<LadderElementInfo> Elements);

/// <summary>Element szczebla; <see cref="Dx"/>, <see cref="Dy"/> i <see cref="Flow"/> są pomijane w JSON, gdy wynoszą 0.</summary>
public sealed record LadderElementInfo(int X, int Y, string Type, int? Dx, int? Dy, int? Flow, IReadOnlyList<LadderOperandInfo> Operands);

/// <summary>Operand na pinie elementu w postaci tekstowej: <c>MB 257</c>, <c>#100</c> albo <c>call:nazwa</c>.</summary>
public sealed record LadderOperandInfo(string Pin, string Operand);

public sealed record HardwareInfo(string? PlcModel, IReadOnlyList<HardwareElementInfo> Elements, int IoAssignments);

public sealed record HardwareElementInfo(int GeneralType, string Model, int Rail, int Position);

public sealed record SubroutineInfo(int Id, string Name, int Rungs, int Elements, bool HasReturnStrip);

public sealed record OperandTypeInfo(string Type, int Count, string Ranges, IReadOnlyList<OperandInfo> Items);

public sealed record OperandInfo(int Address, string? Description, string? PowerUp, int LadderRefs, int HmiRefs, bool HardwareIo);

public sealed record DisplayInfo(int Id, string? Name, int Elements, int Jumps);

public sealed record TrendInfo(int Id, string? Name, int SamplingInterval, int HistoryPoints, int Curves);
