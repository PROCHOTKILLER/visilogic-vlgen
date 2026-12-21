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

/// <summary>
/// Szczebel drabinki. <see cref="StripId"/> to identyfikator w bazie, a <see cref="Fingerprint"/> to odcisk treści (<c>fp1:</c>...);
/// oba można wpisać w <c>rungExpect</c> manifestu <c>ladder</c>.
/// </summary>
public sealed record LadderRungInfo(int Number, string? Comment, string? Label, bool IsReturn, int Height, IReadOnlyList<LadderElementInfo> Elements)
{
    public int? StripId { get; init; }

    public string? Fingerprint { get; init; }
}

/// <summary>Element szczebla; <see cref="Dx"/>, <see cref="Dy"/> i <see cref="Flow"/> są pomijane w JSON, gdy wynoszą 0.</summary>
public sealed record LadderElementInfo(int X, int Y, string Type, int? Dx, int? Dy, int? Flow, IReadOnlyList<LadderOperandInfo> Operands);

/// <summary>Operand na pinie elementu w postaci tekstowej: <c>MB 257</c>, <c>#100</c> albo <c>call:nazwa</c>.</summary>
public sealed record LadderOperandInfo(string Pin, string Operand);

public sealed record HardwareInfo(string? PlcModel, IReadOnlyList<HardwareElementInfo> Elements, int IoAssignments);

/// <summary>
/// Element sprzętu. Pola dodatkowe są pomijane w JSON, gdy brak danych (odczyt podstawowy starszych schematów).
/// <see cref="InputsPnp"/> i <see cref="OutputsPnp"/> to surowy tekst <c>liczbaXtyp</c>, grupy po przecinku.
/// </summary>
public sealed record HardwareElementInfo(int GeneralType, string Model, int Rail, int Position)
{
    public int? ElementId { get; init; }

    public string? InputsPnp { get; init; }

    public string? OutputsPnp { get; init; }

    /// <summary>Adresy wejść prostych (typ I) zwinięte w zakresy.</summary>
    public IReadOnlyList<HardwareAddressRange>? Inputs { get; init; }

    /// <summary>Adresy wyjść prostych (typ O) zwinięte w zakresy.</summary>
    public IReadOnlyList<HardwareAddressRange>? Outputs { get; init; }

    /// <summary>Wejścia i wyjścia powiązane z pamięcią (AI, AO, HSC, reload, PWM itd.).</summary>
    public IReadOnlyList<HardwareMemoryLinkedInfo>? MemoryLinked { get; init; }
}

/// <summary>Zakres kolejnych adresów I/O, obustronnie włącznie.</summary>
public sealed record HardwareAddressRange(int From, int To);

/// <summary>
/// Pojedyncze Memory Linked IO elementu. <see cref="Fast"/> i <see cref="Filter"/> dotyczą tylko wejść analogowych (IOGeneralType 3).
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

/// <summary>Operand przypisany do Memory Linked IO; <see cref="NetworkId"/> tylko gdy różny od 0.</summary>
public sealed record HardwareOperandBinding(int OperandIndex, string Type, int Address)
{
    public int? NetworkId { get; init; }
}

public sealed record SubroutineInfo(int Id, string Name, int Rungs, int Elements, bool HasReturnStrip);

public sealed record OperandTypeInfo(string Type, int Count, string Ranges, IReadOnlyList<OperandInfo> Items);

public sealed record OperandInfo(int Address, string? Description, string? PowerUp, int LadderRefs, int HmiRefs, bool HardwareIo);

/// <summary>
/// Ekran HMI. <see cref="Guid"/> jest pomijany, gdy schemat nie ma kolumny GUID; <see cref="Details"/> (elementy z polami) tylko dla <c>--display</c>.
/// </summary>
public sealed record DisplayInfo(int Id, string? Name, int Elements, int Jumps)
{
    public int? Guid { get; init; }

    public IReadOnlyList<DisplayElementInfo>? Details { get; init; }
}

/// <summary>Operand elementu ekranu z <c>HMI_Operands</c>: cel (variable, touch, limits, visibility, unknown) i operand jako tekst.</summary>
public sealed record DisplayElementOperandInfo(string Purpose, string Operand);

/// <summary>
/// Szczegóły elementu ekranu (<c>inspect --section displays --display</c>). Pola bez danych (kolumna nie istnieje w schemacie,
/// brak właściwości w bagu) są null i znikają z JSON.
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
