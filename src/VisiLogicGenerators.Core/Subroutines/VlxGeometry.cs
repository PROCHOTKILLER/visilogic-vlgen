namespace VisiLogicGenerators.Core.Subroutines;

/// <summary>Stałe geometrii siatki rungu drabinki (jednostki kolumn VisiLogic) oraz szerokości elementów.</summary>
public static class VlxGeometry
{
    /// <summary>Wiersz siatki, w którym leżą wszystkie elementy rungu logicznego.</summary>
    public const int RungRow = 4;

    /// <summary>Wiersz elementu Return w ostatnim rungu.</summary>
    public const int ReturnRow = 5;

    /// <summary>Kolumna cewki wyjściowej (zajmuje kolumny 74..80).</summary>
    public const int CoilColumn = 74;

    /// <summary>Długość przewodu łączącego sąsiednie elementy.</summary>
    public const int WireGap = 4;

    public const int ContactWidth = 6;
    public const int CoilWidth = 6;
    public const int BlockWidth = 13;
    public const int LinearizeWidth = 17;

    /// <summary>Wysokość rungu zapisywana w <c>Height</c>.</summary>
    public const int StripHeight = 14;

    /// <summary>Szerokość elementu o danym opcodzie; <see langword="null"/> dla przewodów i elementów bez ustalonej szerokości.</summary>
    public static int? WidthOf(int opcode) => opcode switch
    {
        >= (int)VlxOpcode.ContactNo and <= (int)VlxOpcode.ContactFalling => ContactWidth,
        >= (int)VlxOpcode.CoilDirect and <= (int)VlxOpcode.CoilToggle => CoilWidth,
        (int)VlxOpcode.Linearize => LinearizeWidth,
        >= (int)VlxOpcode.CompareLt and <= (int)VlxOpcode.CompareNe => BlockWidth,
        >= (int)VlxOpcode.MathSub and <= (int)VlxOpcode.MathMod => BlockWidth,
        (int)VlxOpcode.CallSub or (int)VlxOpcode.Store or (int)VlxOpcode.Inc or (int)VlxOpcode.Dec => BlockWidth,
        _ => null,
    };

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
        (int)VlxOpcode.Store or (int)VlxOpcode.Inc or (int)VlxOpcode.Dec => 7,
        >= (int)VlxOpcode.CompareLt and <= (int)VlxOpcode.CompareNe => 10,
        _ => 14,
    };

    public static bool IsKnownOpcode(int opcode) => Enum.IsDefined(typeof(VlxOpcode), opcode);
}
