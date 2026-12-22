namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Operand type codes in the VisiLogic database (<c>OprndType</c>, <c>Elmnt_Oprnd_Type</c>) and their names.</summary>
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

    /// <summary>HMI page (address = page Id).</summary>
    public const int HmiPage = 30;

    /// <summary>Subroutine call (address = FuncID).</summary>
    public const int SubroutineCall = 31;

    // Presentation order of the types in the report.
    private static readonly string[] DisplayOrder = ["MB", "MI", "ML", "MF", "MDW", "SB", "SI", "SL", "SDW", "I", "O", "T", "C"];

    /// <summary>Type name for a known code; null for the others (including ignored ones).</summary>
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

    /// <summary>Codes skipped without a warning: immediate constants (15, 34, 35, 37, 38), HMI page and subroutine call.</summary>
    public static bool IsIgnored(int code) => code is 15 or 34 or 35 or 37 or 38 or HmiPage or SubroutineCall;

    /// <summary>Position of the type in the presentation order (an unknown type goes last).</summary>
    public static int OrderOf(string typeName)
    {
        var index = Array.IndexOf(DisplayOrder, typeName);
        return index < 0 ? DisplayOrder.Length : index;
    }
}
