namespace VisiLogicGenerators.Core.Subroutines;

/// <summary>Kody elementów drabinki zapisywane w <c>expimp_LdrElements.ElmntType</c>.</summary>
public enum VlxOpcode
{
    WireHorizontal = 100,
    WireVertical = 101,

    ContactNo = 200,
    ContactNc = 201,
    ContactRising = 202,
    ContactFalling = 203,

    CoilDirect = 204,
    CoilInverted = 205,
    CoilSet = 206,
    CoilReset = 207,
    CoilToggle = 212,

    CompareLt = 300,
    CompareGt = 301,
    CompareEq = 302,
    CompareLe = 303,
    CompareGe = 304,
    CompareNe = 305,

    MathSub = 400,
    MathDiv = 401,
    MathAdd = 405,
    MathMul = 406,
    MathMod = 407,

    CallSub = 601,
    Return = 602,
    Store = 900,
    Linearize = 1300,
    Inc = 1500,
    Dec = 1501,
}

/// <summary>Kody typów operandów (<c>Elmnt_Oprnd_Type</c>, <c>OprndType</c>) używane przez generator podprogramów.</summary>
public static class VlxOperandTypes
{
    public const int SubroutineCall = 31;
    public const int Constant = 37;

    /// <summary>Adres zastępczy operandu wywołania podprogramu (podprogram uzupełnia się w VisiLogic).</summary>
    public const int SubroutineCallAddress = 32000;

    private static readonly Dictionary<string, int> Codes = new(StringComparer.Ordinal)
    {
        ["MB"] = 1,
        ["SB"] = 2,
        ["MI"] = 3,
        ["SI"] = 4,
        ["ML"] = 5,
        ["SL"] = 6,
        ["MF"] = 7,
        ["I"] = 9,
        ["O"] = 10,
        ["T"] = 11,
        ["C"] = 12,
        ["MDW"] = 16,
        ["SDW"] = 36,
    };

    private static readonly HashSet<string> BitTypes = new(StringComparer.Ordinal) { "MB", "SB", "I", "O" };

    public static bool TryGetCode(string type, out int code) => Codes.TryGetValue(type, out code);

    public static IEnumerable<string> KnownTypes => Codes.Keys;

    /// <summary>Typ bitowy (MB, SB, I, O); T i C występują zarówno jako styk, jak i wartość liczbowa.</summary>
    public static bool IsBit(string type) => BitTypes.Contains(type);

    public static bool IsKnownCode(int code) => code is SubroutineCall or Constant || Codes.ContainsValue(code);
}
