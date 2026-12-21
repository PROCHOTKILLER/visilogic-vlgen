using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Zmiana w <c>LdrOperands</c>: nowy operand (<see cref="IsNew"/>) albo aktualizacja opisu i power-up istniejącego.</summary>
/// <param name="Description">Nowy opis; null = bez zmiany opisu istniejącego operandu.</param>
/// <param name="PowerUp">Nowa wartość początkowa; null = bez zmiany.</param>
public sealed record PlannedOperandChange(
    int Type,
    int Address,
    int AddressingType,
    string? Description,
    decimal? PowerUp,
    int EnablePowerUp,
    int FormatView,
    bool IsNew);

/// <summary>Powiązanie zbocza (styk 202/203) z elementem w tabeli <c>RiseFallTbl</c>.</summary>
public sealed record PlannedRiseFall(int RiseFallId, int ElementId, int StripId, int Index);

/// <summary>Rung projektu: szczebel zwykły albo Return Strip nowej funkcji.</summary>
public sealed record PlannedProjectStrip(
    int StripId,
    int FuncId,
    int SeqNum,
    string Comment,
    bool IsReturn,
    int Height,
    IReadOnlyList<PlannedElement> Elements,
    IReadOnlyList<PlannedRiseFall> RiseFalls);

/// <summary>Funkcja projektu: nowa (<see cref="IsNew"/>, z GUID-ami DLU) albo istniejąca z dopisywanymi szczeblami.</summary>
/// <param name="RemovedStripIds">Puste szczeble szablonu (<c>StripID</c>) do usunięcia przed dopisaniem nowych; null = brak (tylko tryb <c>--template</c>).</param>
public sealed record PlannedFunction(
    int FuncId,
    string Name,
    bool IsNew,
    int Guid,
    int DataGuid,
    IReadOnlyList<PlannedProjectStrip> Strips,
    IReadOnlyList<int>? RemovedStripIds = null);

/// <summary>Krzywa trendu (<c>Curves</c>).</summary>
public sealed record PlannedCurve(int CurveId, int LinkAddress, int Min, int Max, string Name, int Color);

/// <summary>
/// Trend (<c>Trends</c>) z krzywymi; <see cref="EraseHistoryAddress"/> to bit MB kasowania historii (kolumna <c>EraseHistoryOpAddress</c>),
/// a <see cref="DescriptionOperandType"/>/<see cref="DescriptionOperandAddress"/> to operand MI opisu (3 i adres) albo 0/0.
/// </summary>
public sealed record PlannedTrend(
    int TrendId,
    string Name,
    int SamplingInterval,
    int HistoryPoints,
    int EraseHistoryAddress,
    IReadOnlyList<PlannedCurve> Curves,
    int DescriptionOperandType,
    int DescriptionOperandAddress);

/// <summary>Nowy komentarz istniejącego szczebla.</summary>
public sealed record PlannedStripComment(int StripId, string Comment);

/// <summary>Zmiana typu i/lub geometrii istniejącego elementu (<c>ElmntType</c>, <c>Xs</c>, <c>Ys</c>, <c>Dx</c>, <c>Dy</c>); pola niezmienione niosą bieżące wartości elementu.</summary>
public sealed record PlannedElementChange(int ElementId, int Type, int Xs, int Ys, int Dx, int Dy);

/// <summary>Zmiana operandu istniejącego powiązania elementu (klucz: element, <c>OprndInIdx</c>, <c>OprndOutIdx</c>).</summary>
public sealed record PlannedBindingChange(int ElementId, int InIdx, int OutIdx, int Type, int Address);

/// <summary>Nowa wartość <c>Index</c> istniejącego wiersza <c>RiseFallTbl</c>.</summary>
public sealed record PlannedRiseFallIndex(int RiseFallId, int Index);

/// <summary>Szczebel do oznaczenia jako wymagający kompilacji; <see cref="ClearCaches"/> czyści też bloby podręczne szczebla, a <see cref="Height"/> (gdy podana) trafia do <c>LdrStrips.Height</c>.</summary>
public sealed record PlannedDirtyStrip(int StripId, bool ClearCaches, int? Height = null);

/// <summary>Zmiany drabinki jednego istniejącego podprogramu (usuwanie, wstawianie, zamiana, komentarze, edycja elementów).</summary>
/// <param name="DeletedStrips">Szczeble do skasowania (z elementami, powiązaniami i zboczami).</param>
/// <param name="NewStrips">Nowe szczeble (insert) z tymczasowym SeqNum.</param>
/// <param name="ReplacedStrips">Szczeble zastępowane: istniejący <c>StripId</c>, nowe elementy.</param>
/// <param name="DeletedElements">Elementy do skasowania wraz z powiązaniami i zboczami.</param>
/// <param name="FinalOrder">Wszystkie <c>StripID</c> funkcji w docelowej kolejności, Return Strip ostatni.</param>
public sealed record PlannedLadderEdit(
    int FuncId,
    string Name,
    IReadOnlyList<int> DeletedStrips,
    IReadOnlyList<PlannedProjectStrip> NewStrips,
    IReadOnlyList<PlannedProjectStrip> ReplacedStrips,
    IReadOnlyList<PlannedStripComment> Comments,
    IReadOnlyList<int> DeletedElements,
    IReadOnlyList<PlannedElement> InsertedElements,
    IReadOnlyList<PlannedElementChange> ElementChanges,
    IReadOnlyList<PlannedBindingChange> BindingChanges,
    IReadOnlyList<PlannedRiseFall> RiseFallsAdded,
    IReadOnlyList<PlannedRiseFallIndex> RiseFallIndexes,
    IReadOnlyList<PlannedDirtyStrip> DirtyStrips,
    IReadOnlyList<int> FinalOrder);

/// <summary>Przeniesienie szczebla między podprogramami: zmiana <c>LdrStrips.FuncID</c> z <see cref="FromFuncId"/> na <see cref="ToFuncId"/>, wykonywana przed zastosowaniem kolejności w <see cref="PlannedLadderEdit.FinalOrder"/>.</summary>
public sealed record PlannedStripTransfer(int StripId, int FromFuncId, int ToFuncId);

/// <summary>Nowy wiersz <c>HW_Elements</c>; teksty PNP pochodzą z pliku ini elementu (po przycięciu).</summary>
public sealed record PlannedHwElement(int ElementId, int GeneralType, string Model, int RailIndex, int Position, string InputsPnp, string OutputsPnp);

/// <summary>Nowy wiersz <c>HW_Elements_Operands</c> (proste I/O: IOID -1; slot kanału Memory Linked: IOID kanału).</summary>
public sealed record PlannedHwOperandRow(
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

/// <summary>Usunięcie wierszy <c>HW_Elements_Operands</c>: wszystkich wierszy elementu (<see cref="IoId"/> null) albo jednego kanału (<c>IOID</c>).</summary>
public sealed record PlannedHwOperandRemoval(int ElementId, int? IoId);

/// <summary>
/// Zmiany sprzętu: kolejność zapisu to usunięcie wierszy operandów, usunięcie elementów, wstawienie elementów, wstawienie
/// wierszy operandów i usunięcie wierszy <c>LdrOperands</c> typów 9/10 spoza nowego zbioru fizycznych wejść i wyjść.
/// </summary>
/// <param name="RemovedOperandRows">Wiersze <c>HW_Elements_Operands</c> do usunięcia.</param>
/// <param name="RemovedElementIds">Elementy <c>HW_Elements</c> do usunięcia (ich wiersze operandów są w <paramref name="RemovedOperandRows"/>).</param>
/// <param name="InsertedElements">Nowe elementy w kolejności numeracji.</param>
/// <param name="InsertedOperandRows">Nowe wiersze operandów.</param>
/// <param name="RemovedLdrOperands">Operandy (typ 9 albo 10, adres) do usunięcia z <c>LdrOperands</c>.</param>
public sealed record PlannedHardware(
    IReadOnlyList<PlannedHwOperandRemoval> RemovedOperandRows,
    IReadOnlyList<int> RemovedElementIds,
    IReadOnlyList<PlannedHwElement> InsertedElements,
    IReadOnlyList<PlannedHwOperandRow> InsertedOperandRows,
    IReadOnlyList<(int Type, int Address)> RemovedLdrOperands)
{
    /// <summary>Czy plan nie zmienia żadnej tabeli sprzętu.</summary>
    public bool IsEmpty =>
        RemovedOperandRows.Count == 0 && RemovedElementIds.Count == 0 && InsertedElements.Count == 0 && InsertedOperandRows.Count == 0 && RemovedLdrOperands.Count == 0;
}

/// <summary>Zmiana wiersza <c>HMI_Operands</c> elementu o celu <paramref name="Purpose"/>: <c>Type</c> null usuwa wiersz, w przeciwnym razie wiersz zastępuje poprzedni.</summary>
public sealed record PlannedHmiOperandSet(int Purpose, int? Type, int? Address);

/// <summary>
/// Aktualizacja istniejącego elementu HMI: <paramref name="Columns"/> to wyłącznie zmienione kolumny (nazwa kolumny, wartość int, string albo byte[]);
/// writer zawsze ustawia też bit zmian elementu i oznacza jego DLU do ponownej kompilacji.
/// </summary>
public sealed record PlannedHmiElementUpdate(
    int ElementId,
    int Guid,
    int DisplayId,
    IReadOnlyDictionary<string, object?> Columns,
    IReadOnlyList<PlannedHmiOperandSet> OperandSets);

/// <summary>Usunięcie elementu HMI: jego wiersze operandów i obrazów, element oraz zwolnienie slotu DLU (<c>Guid</c> zostaje jako wolny).</summary>
public sealed record PlannedHmiRemoval(int ElementId, int Guid, int DisplayId);

/// <summary>
/// Klon elementu HMI: kopia całego wiersza <c>HMI_Elements</c> źródła z nadpisaniami <paramref name="Overrides"/>, kopia wiersza DLU źródła
/// pod nowym <paramref name="NewGuid"/> i wiersze <paramref name="Operands"/> (docelowe, już po zmianie dotyku).
/// </summary>
public sealed record PlannedHmiClone(
    int SourceId,
    int SourceGuid,
    int NewId,
    int NewGuid,
    int DisplayId,
    IReadOnlyDictionary<string, object?> Overrides,
    IReadOnlyList<PlannedHmiOperand> Operands);

/// <summary>Zmiana nazwy istniejącego ekranu: <c>Pages.Description</c> i opis operandu strony (<c>LdrOperands</c> typ 30).</summary>
public sealed record PlannedDisplayRename(int PageId, string Name);

/// <summary>Ekran oznaczany jako wymagający kompilacji (<c>Pages.DownLoadDirtyBit</c> i DLU o <c>Pages.GUID</c>).</summary>
public sealed record PlannedDirtyPage(int PageId, int PageGuid);

/// <summary>Zmiany istniejących ekranów HMI zebrane z <c>displays.operations</c>; writer wykonuje je w kolejności: usunięcia, klony, aktualizacje, nazwy, bity zmian ekranów.</summary>
public sealed record PlannedHmiEdits(
    IReadOnlyList<PlannedHmiRemoval> Removals,
    IReadOnlyList<PlannedHmiClone> Clones,
    IReadOnlyList<PlannedHmiElementUpdate> Updates,
    IReadOnlyList<PlannedDisplayRename> Renames,
    IReadOnlyList<PlannedDirtyPage> DirtyPages)
{
    /// <summary>Czy plan nie zmienia żadnego ekranu ani elementu HMI.</summary>
    public bool IsEmpty => Removals.Count == 0 && Clones.Count == 0 && Updates.Count == 0 && Renames.Count == 0 && DirtyPages.Count == 0;
}

/// <summary>Statystyki planu wypisywane w podsumowaniu polecenia.</summary>
public sealed record ProjectPlanStats(
    int OperandsAdded,
    int OperandsUpdated,
    int SubroutinesCreated,
    int SubroutinesExported,
    int RungsAppended,
    int DisplaysAdded,
    int HmiElementsAdded,
    int TrendsAdded,
    int DataTables,
    int RungsDeleted,
    int RungsMoved,
    int RungsInserted,
    int RungsReplaced,
    int ElementsEdited,
    IReadOnlyList<string> SkippedRungs,
    bool HardwareIoConfigurationChanged = false,
    int HardwareModulesAdded = 0,
    int HardwareModulesRemoved = 0,
    int HardwareAssignmentsSet = 0,
    int HardwareAssignmentsRemoved = 0,
    int HmiElementsEdited = 0,
    int HmiElementsRemoved = 0,
    int HmiElementsCloned = 0,
    int DisplaysRenamed = 0,
    int RungCommentsChanged = 0,
    int RungsTransferred = 0);

/// <summary>Kompletny, czysty (bez bazy danych) plan zmian projektu .vlp.</summary>
public sealed record ProjectPlan(
    IReadOnlyList<PlannedOperandChange> Operands,
    IReadOnlyList<PlannedFunction> Functions,
    IReadOnlyList<PlannedDisplay> Displays,
    IReadOnlyList<PlannedHmiElement> Elements,
    IReadOnlyList<PlannedHmiOperand> HmiOperands,
    IReadOnlyList<PlannedJump> Jumps,
    IReadOnlyList<PlannedTrend> Trends,
    IReadOnlyList<DataTableSpec> DataTables,
    IReadOnlyList<VlxPlan> SubroutineExports,
    IReadOnlyList<PlannedLadderEdit> LadderEdits,
    IReadOnlyList<ToolIssue> Issues,
    ProjectPlanStats Stats,
    PlannedHardware? Hardware = null,
    PlannedHmiEdits? HmiEdits = null)
{
    /// <summary>Przeniesienia szczebli między podprogramami (puste, gdy manifest nie używa <c>toSubroutine</c>).</summary>
    public IReadOnlyList<PlannedStripTransfer> LadderTransfers { get; init; } = [];

    public bool HasErrors => Issues.Any(i => i.Severity == ToolIssueSeverity.Error);

    /// <summary>Czy plan dodaje nową funkcję (wymaga podpisu PT58, gdy tryb podpisu to COM).</summary>
    public bool AddsFunction => Functions.Any(f => f.IsNew);

    /// <summary>Czy któryś ekran z manifestu przejmuje pustą stronę startową szablonu.</summary>
    public bool StartupReplaced => Displays.Any(d => d.ReplacesExisting);

    /// <summary>Łączna liczba pustych szczebli szablonu przeznaczonych do usunięcia.</summary>
    public int EmptyRungsRemoved => Functions.Sum(f => f.RemovedStripIds?.Count ?? 0);
}

/// <summary>Opcje planowania: czy w bazie można tworzyć funkcje i czy projekt bazowy jest szablonem.</summary>
/// <param name="CanCreateFunctions">Gdy false (brak podpisu COM), nowe podprogramy trafiają do plików .vlx.</param>
/// <param name="IsTemplateMode">Tryb <c>--template</c>: ekran ze startup przejmuje pustą stronę startową szablonu, a puste szczeble szablonu w funkcjach z append są usuwane.</param>
/// <param name="TrendBagTemplate">Szablon property bag trendu do walidacji kluczy w planie (null = bez walidacji).</param>
/// <param name="PanelModel">Model jednostki sterownika (HW_Elements); na jego podstawie planer porównuje rozdzielczość ekranów z panelem (null = nieznany).</param>
/// <param name="Hardware">Katalog sprzętu (<c>templates\hwcfg</c>) potrzebny sekcji <c>hardware</c> manifestu; null = brak katalogu (sekcja hardware kończy się błędem PRJ060).</param>
public sealed record ProjectPlanOptions(
    bool CanCreateFunctions,
    bool IsTemplateMode,
    byte[]? TrendBagTemplate = null,
    string? PanelModel = null,
    HardwareCatalog? Hardware = null);
