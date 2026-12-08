namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Kody typów operandów w bazie VisiLogic (<c>OprndType</c>, <c>Elmnt_Oprnd_Type</c>) i ich nazwy.</summary>
public static class OperandTypeCodes
{
    public const int Mb = 1;
    public const int Sb = 2;
    public const int Mi = 3;
    public const int Si = 4;
    public const int Ml = 5;
    public const int Sl = 6;
    public const int Mf = 7;
    public const int Input = 9;
    public const int Output = 10;
    public const int Timer = 11;
    public const int Counter = 12;
    public const int Mdw = 16;
    public const int Sdw = 36;

    /// <summary>Strona HMI (adres = Id strony).</summary>
    public const int HmiPage = 30;

    /// <summary>Wywołanie podprogramu (adres = FuncID).</summary>
    public const int SubroutineCall = 31;

    // Kolejność prezentacji typów w raporcie.
    private static readonly string[] DisplayOrder = ["MB", "MI", "ML", "MF", "MDW", "SB", "SI", "SL", "SDW", "I", "O", "T", "C"];

    /// <summary>Nazwa typu dla znanego kodu; null dla pozostałych (w tym ignorowanych).</summary>
    public static string? NameOf(int code) => code switch
    {
        Mb => "MB",
        Sb => "SB",
        Mi => "MI",
        Si => "SI",
        Ml => "ML",
        Sl => "SL",
        Mf => "MF",
        Input => "I",
        Output => "O",
        Timer => "T",
        Counter => "C",
        Mdw => "MDW",
        Sdw => "SDW",
        _ => null,
    };

    /// <summary>Kody pomijane bez ostrzeżenia: stałe bezpośrednie (15, 34, 35, 37, 38), strona HMI i wywołanie podprogramu.</summary>
    public static bool IsIgnored(int code) => code is 15 or 34 or 35 or 37 or 38 or HmiPage or SubroutineCall;

    /// <summary>Pozycja typu w kolejności prezentacji (nieznany typ na końcu).</summary>
    public static int OrderOf(string typeName)
    {
        var index = Array.IndexOf(DisplayOrder, typeName);
        return index < 0 ? DisplayOrder.Length : index;
    }
}
