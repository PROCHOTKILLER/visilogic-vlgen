using VisiLogicGenerators.Core.DataTables;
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

/// <summary>Trend (<c>Trends</c>) z krzywymi; <see cref="RunAddress"/> to bit MB kasowania historii.</summary>
public sealed record PlannedTrend(
    int TrendId,
    string Name,
    int SamplingInterval,
    int HistoryPoints,
    int RunAddress,
    IReadOnlyList<PlannedCurve> Curves);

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
    IReadOnlyList<string> SkippedRungs);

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
    ProjectPlanStats Stats)
{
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
public sealed record ProjectPlanOptions(bool CanCreateFunctions, bool IsTemplateMode, byte[]? TrendBagTemplate = null, string? PanelModel = null);
