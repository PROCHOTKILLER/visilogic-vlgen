using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Core.Inspection.Xref;

/// <summary>Użycie operandu w drabince: gdzie (podprogram, szczebel, element, pin) i jak (odczyt, zapis, odczyt i zapis, wywołanie).</summary>
/// <param name="Subroutine">Nazwa podprogramu (funkcji).</param>
/// <param name="FuncId">Id funkcji.</param>
/// <param name="Rung">Numer szczebla w podprogramie (od 1, jak w <c>inspect --section ladder</c>).</param>
/// <param name="StripId">Id szczebla w bazie.</param>
/// <param name="Element">Nazwa typu elementu (np. <c>contact-no</c>, <c>coil-direct</c>).</param>
/// <param name="X">Kolumna elementu w siatce.</param>
/// <param name="Y">Wiersz elementu w siatce.</param>
/// <param name="Pin">Pin operandu (<c>in1</c>, <c>in2</c>, <c>out1</c>).</param>
/// <param name="Access">read, write, read-write, call albo unknown.</param>
/// <param name="Inferred">True, gdy kierunek wywnioskowano z pinu dla nieznanego kodu elementu.</param>
public sealed record XrefLadderUse(
    string Subroutine,
    int FuncId,
    int Rung,
    int StripId,
    string Element,
    int X,
    int Y,
    string Pin,
    string Access,
    bool? Inferred);

/// <summary>Użycie operandu w HMI (element ekranu), trendach albo krzywych.</summary>
/// <param name="Source">Tabela źródłowa (HMI_Operands, HMI_Elements, Pages, HMIJumps, Trends, Curves).</param>
/// <param name="Purpose">Cel użycia: variable, touch, limits, visibility albo rola kolumny (enabled, isDisplayed, ...).</param>
/// <param name="Access">read, write, read-write albo unknown.</param>
/// <param name="Screen">Numer ekranu (null dla trendów i krzywych).</param>
/// <param name="ScreenName">Nazwa ekranu.</param>
/// <param name="ElementId">Id elementu ekranu (tylko gdy użycie należy do elementu).</param>
/// <param name="ElementType">Nazwa typu elementu ekranu.</param>
/// <param name="OwnerId">Id właściciela dla źródeł innych niż element (trend, krzywa, ekran).</param>
public sealed record XrefHmiUse(
    string Source,
    string Purpose,
    string Access,
    int? Screen,
    string? ScreenName,
    int? ElementId,
    string? ElementType,
    int? OwnerId);

/// <summary>Podsumowanie użyć operandu: liczba odczytów i zapisów w drabince oraz liczba użyć w HMI.</summary>
public sealed record XrefUsageSummary(int Reads, int Writes, int HmiUses);

/// <summary>Wynik dla jednego adresu: opis, power-up, przypisanie sprzętowe i wszystkie użycia.</summary>
public sealed record XrefItem(
    string Operand,
    int Address,
    string? Description,
    string? PowerUp,
    bool HardwareIo,
    XrefUsageSummary Summary,
    IReadOnlyList<XrefLadderUse> Ladder,
    IReadOnlyList<XrefHmiUse> Hmi);

/// <summary>Wynik jednego zapytania <c>--operand</c> (jeden adres albo zakres).</summary>
public sealed record XrefQueryResult(
    string Query,
    string Type,
    int From,
    int To,
    XrefUsageSummary Summary,
    IReadOnlyList<XrefItem> Items);

/// <summary>Raport <c>xref</c>: plik, rodzaj kontenera i wyniki zapytań.</summary>
public sealed record XrefReport(string File, string Kind, IReadOnlyList<XrefQueryResult> Queries);

/// <summary>Raport razem z ustaleniami XRF001–XRF005 oraz ostrzeżeniami odczytu.</summary>
public sealed record XrefResult(XrefReport Report, IReadOnlyList<ToolIssue> Issues);
