namespace VisiLogicGenerators.Core.Subroutines;

/// <summary>Stałe geometrii siatki rungu drabinki (jednostki kolumn VisiLogic) oraz szerokości elementów.</summary>
public static class VlxGeometry
{
    /// <summary>Wiersz siatki, w którym leżą wszystkie elementy rungu logicznego.</summary>
    public const int RungRow = 4;

    /// <summary>Wiersz elementu Return w ostatnim rungu.</summary>
    public const int ReturnRow = 5;

    // [ARCHITEKTURA I ADR]
    // Natywna siatka VisiLogic: elementy w szeregu stykają się (bez przewodów między nimi), cewka leży w kolumnie 30
    // (zajmuje 30..36), a prawa krawędź rungu to kolumna 36, do której wyrównane są bloki wyjściowe.

    /// <summary>Kolumna cewki wyjściowej (zajmuje kolumny 30..36).</summary>
    public const int CoilColumn = 30;

    /// <summary>Prawa krawędź rungu (koniec cewki); bloki wyjściowe są wyrównane do niej.</summary>
    public const int RungEnd = 36;

    /// <summary>Kolumna szyny wyjść mieszanych (cewki razem z blokami w jednym rungu).</summary>
    public const int MixedBusColumn = 22;

    public const int ContactWidth = 6;
    public const int CoilWidth = 6;
    public const int BlockWidth = 13;

    /// <summary>Szerokość wywołania podprogramu (CALL 601).</summary>
    public const int CallWidth = 12;

    public const int LinearizeWidth = 17;

    /// <summary>Wysokość rungu zapisywana w <c>Height</c>.</summary>
    public const int StripHeight = 14;

    /// <summary>Szerokość elementu o danym opcodzie; <see langword="null"/> dla przewodów i elementów bez ustalonej szerokości.</summary>
    public static int? WidthOf(int opcode) => opcode switch
    {
        >= (int)VlxOpcode.ContactNo and <= (int)VlxOpcode.ContactFalling => ContactWidth,
        >= (int)VlxOpcode.CoilDirect and <= (int)VlxOpcode.CoilToggle => CoilWidth,
        (int)VlxOpcode.Linearize => LinearizeWidth,
        >= VlxCompareRange.FirstCompare and <= VlxCompareRange.LastCompare => BlockWidth,
        >= (int)VlxOpcode.MathSub and <= (int)VlxOpcode.MathMod => BlockWidth,
        (int)VlxOpcode.CallSub => CallWidth,
        (int)VlxOpcode.Store or (int)VlxOpcode.Inc or (int)VlxOpcode.Dec => BlockWidth,
        _ => null,
    };

    /// <summary>Wyjście cewkowe (cewki i timery, opcody 204..212): zawsze w kolumnie <see cref="CoilColumn"/>.</summary>
    public static bool IsCoilOutput(int opcode) =>
        opcode is >= (int)VlxOpcode.CoilDirect and <= (int)VlxOpcode.CoilToggle;

    /// <summary>Wyjście pudełkowe (store, inc, dec, call): blok wyrównany prawą krawędzią do <see cref="RungEnd"/>.</summary>
    public static bool IsBoxOutput(int opcode) =>
        opcode is (int)VlxOpcode.Store or (int)VlxOpcode.Inc or (int)VlxOpcode.Dec or (int)VlxOpcode.CallSub;

    /// <summary>Wyjście inline (matematyka, linearyzacja): element stoi tuż za warunkami, bez linii za nim.</summary>
    public static bool IsInlineOutput(int opcode) =>
        opcode is >= (int)VlxOpcode.MathSub and <= (int)VlxOpcode.MathMod or (int)VlxOpcode.Linearize;

    /// <summary>Kolumna X wyjścia wyrównanego do prawej krawędzi: cewka 30, blok o danej szerokości w <see cref="RungEnd"/> minus szerokość.</summary>
    public static int OutputColumnOf(int opcode, int width) =>
        IsCoilOutput(opcode) ? CoilColumn : RungEnd - width;

    /// <summary>Kierunek przepływu prądu w linii pionowej: złączenie gałęzi (prąd z dolnego rzędu w górę).</summary>
    public const int FlowJoin = 1;

    /// <summary>Kierunek przepływu prądu w linii pionowej: rozgałęzienie (prąd z górnego rzędu w dół).</summary>
    public const int FlowBranch = 2;

    /// <summary>Kierunek przepływu prądu w linii pionowej: oba kierunki (kilka rzędów zasilanych z lewej, wyjścia rozdzielone w tej samej kolumnie).</summary>
    public const int FlowBoth = 5;

    /// <summary>Przepływ zapisywany dla linii poziomej (100).</summary>
    public const int FlowHorizontal = 3;

    /// <summary>Zapas rzędów pod ostatnim elementem rungu liczony do <c>LdrStrips.Height</c>.</summary>
    public const int StripHeightMargin = 3;

    /// <summary>Wysokość (liczba rzędów siatki) zajmowana przez element o danym opcodzie.</summary>
    /// <remarks>
    /// [INTENCJA I POWÓD DZIAŁANIA]
    /// Odstęp rzędu równoległego równa się wysokości elementów rzędu wyżej (obserwacja z K9). Dla nieznanych i dużych
    /// elementów przyjmujemy 14: większy odstęp jest bezpieczny, a mniejszy powodowałby nakładanie elementów.
    /// </remarks>
    public static int HeightOf(int opcode) => opcode switch
    {
        >= (int)VlxOpcode.ContactNo and <= (int)VlxOpcode.ContactFalling => 7,
        >= (int)VlxOpcode.CoilDirect and <= (int)VlxOpcode.CoilToggle => 7,
        (int)VlxOpcode.Store or (int)VlxOpcode.Inc or (int)VlxOpcode.Dec or (int)VlxOpcode.CallSub => 7,
        >= VlxCompareRange.FirstCompare and <= VlxCompareRange.LastCompare => 10,
        _ => 14,
    };

    public static bool IsKnownOpcode(int opcode) => Enum.IsDefined(typeof(VlxOpcode), opcode);
}
