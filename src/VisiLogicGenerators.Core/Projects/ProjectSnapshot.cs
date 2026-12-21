namespace VisiLogicGenerators.Core.Projects;

/// <summary>Funkcja (podprogram) istniejąca w projekcie; <see cref="FunctionType"/> 3 oznacza podprogram użytkownika.</summary>
public sealed record SnapshotFunction(int FuncId, string Name, int FunctionType);

/// <summary>Operand istniejący w projekcie (<c>LdrOperands</c>).</summary>
public sealed record SnapshotOperand(int Type, int Address, string Description);

/// <summary>Stała liczbowa (operand typu 37) istniejąca w projekcie.</summary>
public sealed record SnapshotConstant(int Address, decimal Value);

/// <summary>Ekran HMI istniejący w projekcie (<c>Pages</c>); <see cref="ElementCount"/> to liczba jego elementów w <c>HMI_Elements</c>.</summary>
public sealed record SnapshotPage(int Id, string Description, int Guid, int ModuleId)
{
    /// <summary>Liczba elementów HMI ekranu (0 = pusty ekran).</summary>
    public int ElementCount { get; init; }
}

/// <summary>
/// Element ekranu HMI (<c>HMI_Elements</c>) z kolumnami potrzebnymi edycji ekranów; <see cref="Binary"/> to property bag (null, gdy element go nie ma).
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

/// <summary>Powiązanie elementu HMI z operandem (<c>HMI_Operands</c>); <see cref="Purpose"/> 1 = zmienna, 2 = dotyk, 5 = widoczność.</summary>
public sealed record SnapshotHmiOperand(int ElementId, int Type, int Address, int Purpose);

/// <summary>Trend istniejący w projekcie; <see cref="CurveCount"/> to liczba krzywych (grupowanie po CurveID).</summary>
public sealed record SnapshotTrend(int TrendId, string Name, int HistoryPoints, int CurveCount);

/// <summary>Szczebel drabinki (<c>LdrStrips</c>): <see cref="Label"/> to <c>LblName</c>, <see cref="Comment"/> to komentarz szczebla.</summary>
public sealed record SnapshotStrip(int StripId, int FuncId, int SeqNum, bool IsReturn, string Comment, string Label, int Height);

/// <summary>Element szczebla (<c>LdrElements</c>), także linie 100 i 101; <see cref="Flow"/> to <c>LineFlowDirection</c>.</summary>
public sealed record SnapshotElement(int ElementId, int StripId, int Type, int Xs, int Ys, int Dx, int Dy, int Flow);

/// <summary>Powiązanie elementu z operandem (<c>LdrElmsOprs</c>); <see cref="Address"/> stałej (typ 37) to jej indeks.</summary>
public sealed record SnapshotBinding(int ElementId, int Type, int Address, int InIdx, int OutIdx);

/// <summary>Wiersz tabeli zboczy (<c>RiseFallTbl</c>) styku 202 albo 203.</summary>
public sealed record SnapshotRiseFall(int RiseFallId, int ElementId, int StripId, int Index);

/// <summary>Element sprzętowy projektu (<c>HW_Elements</c>): jednostka (GT1), konfiguracja I/O (GT2) albo moduł (GT3, szyna 1, pozycja 1..8).</summary>
public sealed record SnapshotHwElement(int ElementId, int GeneralType, string Model, int RailIndex, int Position);

/// <summary>Wiersz <c>HW_Elements_Operands</c>: proste wejście/wyjście (IOID -1) albo slot operandu kanału Memory Linked.</summary>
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
/// Odczytany z bazy projektu stan potrzebny plannerowi: maksima identyfikatorów, listy nazw i zapisywane operandy.
/// </summary>
/// <remarks>
/// [ARCHITEKTURA I ADR]
/// Snapshot jest czystymi danymi (bez typów OleDb), więc <see cref="ProjectPlanner"/> testuje się bez providera Jet.
/// [OSTRZEŻENIA I KONSEKWENCJE]
/// Wartość ProjectTable 58 (podpis projektu) nigdy nie trafia do snapshotu; przechowywana jest tylko jej długość.
/// </remarks>
public sealed class ProjectSnapshot
{
    /// <summary>
    /// Profil schematu bazy projektu (rodzina i obecne tabele/kolumny); null = pełny schemat bieżącej rodziny
    /// (snapshot zbudowany ręcznie, np. w testach), więc planer nie stosuje ograniczeń rodzin C i D.
    /// </summary>
    public ProjectSchemaProfile? Schema { get; init; }

    public int MaxStripId { get; init; }

    public int MaxElementId { get; init; }

    public int MaxRiseFallId { get; init; }

    public int MaxFuncId { get; init; }

    public int MaxHmiElementId { get; init; }

    public int MaxPageId { get; init; }

    public int MaxTrendId { get; init; }

    /// <summary>Największy GUID spośród elementów HMI, ekranów, DLU, palet i funkcji; nowe GUID-y są kolejne.</summary>
    public int MaxGuid { get; init; }

    public IReadOnlyList<SnapshotFunction> Functions { get; init; } = [];

    public IReadOnlyList<SnapshotOperand> Operands { get; init; } = [];

    public IReadOnlyList<SnapshotConstant> Constants { get; init; } = [];

    public IReadOnlyList<SnapshotPage> Pages { get; init; } = [];

    /// <summary>Strona startowa projektu: ekran o najmniejszym <c>Id</c> w module 1 (null, gdy projekt takiej strony nie ma).</summary>
    public SnapshotPage? StartupPage => Pages.Where(p => p.ModuleId == 1).OrderBy(p => p.Id).FirstOrDefault();

    public IReadOnlyList<SnapshotTrend> Trends { get; init; } = [];

    /// <summary>Szczeble wszystkich funkcji (potrzebne wyłącznie sekcji <c>ladder</c>; domyślnie puste).</summary>
    public IReadOnlyList<SnapshotStrip> Strips { get; init; } = [];

    /// <summary>Elementy wszystkich szczebli (potrzebne wyłącznie sekcji <c>ladder</c>; domyślnie puste).</summary>
    public IReadOnlyList<SnapshotElement> Elements { get; init; } = [];

    /// <summary>Powiązania elementów z operandami (potrzebne wyłącznie sekcji <c>ladder</c>; domyślnie puste).</summary>
    public IReadOnlyList<SnapshotBinding> Bindings { get; init; } = [];

    /// <summary>Wiersze tabeli zboczy (potrzebne wyłącznie sekcji <c>ladder</c>; domyślnie puste).</summary>
    public IReadOnlyList<SnapshotRiseFall> RiseFalls { get; init; } = [];

    /// <summary>Operandy (typ, adres) zapisywane już przez istniejące szczeble (<c>OprndOutIdx &gt; 0</c>).</summary>
    public IReadOnlySet<(int Type, int Address)> WrittenOperands { get; init; } = new HashSet<(int Type, int Address)>();

    /// <summary>Elementy wszystkich ekranów HMI (potrzebne wyłącznie operacjom <c>displays.operations</c>; domyślnie puste).</summary>
    public IReadOnlyList<SnapshotHmiElement> HmiElements { get; init; } = [];

    /// <summary>Wiersze <c>HMI_Operands</c> (potrzebne wyłącznie operacjom <c>displays.operations</c>; domyślnie puste).</summary>
    public IReadOnlyList<SnapshotHmiOperand> HmiOperands { get; init; } = [];

    /// <summary>Czy w <c>DownloadDLUs</c> jest wolny slot (<c>TopicType</c> -1, <c>InUse</c> False) wzorcowy dla usuwanego elementu HMI.</summary>
    public bool HasFreeDluSlot { get; init; }

    /// <summary>Elementy sprzętowe projektu (<c>HW_Elements</c>); puste, gdy tabeli brak.</summary>
    public IReadOnlyList<SnapshotHwElement> HwElements { get; init; } = [];

    /// <summary>Wiersze <c>HW_Elements_Operands</c> (proste I/O i sloty Memory Linked); puste, gdy tabeli brak.</summary>
    public IReadOnlyList<SnapshotHwOperand> HwOperands { get; init; } = [];

    /// <summary>Wejścia (typ 9) i wyjścia (typ 10) użyte w drabince (<c>LdrElmsOprs</c>).</summary>
    public IReadOnlySet<(int Type, int Address)> IoUsedInLadder { get; init; } = new HashSet<(int Type, int Address)>();

    /// <summary>Wejścia (typ 9) i wyjścia (typ 10) użyte w HMI (<c>HMI_Operands</c>, zmienna elementu <c>HMI_Elements</c>).</summary>
    public IReadOnlySet<(int Type, int Address)> IoUsedInHmi { get; init; } = new HashSet<(int Type, int Address)>();

    /// <summary>Długość wartości ProjectTable 58 (0 = brak); zależy od daty podpisu, poprawność ocenia <see cref="ProjectSignature"/>.</summary>
    public int Pt58Length { get; init; }
}
