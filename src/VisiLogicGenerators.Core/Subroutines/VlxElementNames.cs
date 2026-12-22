namespace VisiLogicGenerators.Core.Subroutines;

/// <summary>Ladder element family: changing the variant (<c>set-kind</c>) is allowed only within one family.</summary>
public enum VlxElementFamily
{
    None,
    Contact,
    Coil,
    Compare,
    Math,
}

/// <summary>Shared map of ladder element type names (<c>inspect</c> report and manifest <c>expect.type</c> expectations).</summary>
public static class VlxElementNames
{
    // [ARCHITECTURE AND ADR]
    // One code <-> name map for ladder inspection and editing, so that the name shown in the report is exactly the one
    // an agent uses in 'expect.type'. An unknown code (e.g. a function block) gets the fallback name 'fb-<code>' and is recognized back.
    private const string FallbackPrefix = "fb-";

    private static readonly (int Code, string Name)[] Known =
    [
        (100, "wire-h"),
        (101, "wire-v"),
        (200, "contact-no"),
        (201, "contact-nc"),
        (202, "contact-rising"),
        (203, "contact-falling"),
        (204, "coil-direct"),
        (205, "coil-inverted"),
        (206, "coil-set"),
        (207, "coil-reset"),
        (212, "coil-toggle"),
        ((int)VlxOpcode.CompareGt, "compare-gt"),
        ((int)VlxOpcode.CompareGe, "compare-ge"),
        ((int)VlxOpcode.CompareEq, "compare-eq"),
        ((int)VlxOpcode.CompareNe, "compare-ne"),
        ((int)VlxOpcode.CompareLe, "compare-le"),
        ((int)VlxOpcode.CompareLt, "compare-lt"),
        (400, "math-sub"),
        (401, "math-div"),
        (405, "math-add"),
        (406, "math-mul"),
        (407, "math-mod"),
        (601, "call"),
        (602, "return"),
        (603, "load-hmi"),
        (900, "store"),
        (1300, "linearize"),
        (1500, "inc"),
        (1501, "dec"),
    ];

    private static readonly Dictionary<int, string> NamesByCode = Known.ToDictionary(k => k.Code, k => k.Name);

    private static readonly Dictionary<string, int> CodesByName = Known.ToDictionary(k => k.Name, k => k.Code, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, VlxOpcode> Kinds = new(StringComparer.Ordinal)
    {
        ["no"] = VlxOpcode.ContactNo,
        ["nc"] = VlxOpcode.ContactNc,
        ["rising"] = VlxOpcode.ContactRising,
        ["falling"] = VlxOpcode.ContactFalling,
        ["direct"] = VlxOpcode.CoilDirect,
        ["inverted"] = VlxOpcode.CoilInverted,
        ["set"] = VlxOpcode.CoilSet,
        ["reset"] = VlxOpcode.CoilReset,
        ["toggle"] = VlxOpcode.CoilToggle,
        ["lt"] = VlxOpcode.CompareLt,
        ["gt"] = VlxOpcode.CompareGt,
        ["eq"] = VlxOpcode.CompareEq,
        ["le"] = VlxOpcode.CompareLe,
        ["ge"] = VlxOpcode.CompareGe,
        ["ne"] = VlxOpcode.CompareNe,
        ["add"] = VlxOpcode.MathAdd,
        ["sub"] = VlxOpcode.MathSub,
        ["mul"] = VlxOpcode.MathMul,
        ["div"] = VlxOpcode.MathDiv,
        ["mod"] = VlxOpcode.MathMod,
    };

    /// <summary>Allowed values of the <c>kind</c> field (all families).</summary>
    public static IEnumerable<string> KindNames => Kinds.Keys;

    /// <summary>Element type name; an unknown code gives <c>fb-&lt;code&gt;</c>.</summary>
    public static string NameOf(int code) =>
        NamesByCode.TryGetValue(code, out var name) ? name : $"{FallbackPrefix}{code}";

    /// <summary>Type code from a name (letter case ignored); also handles the fallback names <c>fb-&lt;code&gt;</c>.</summary>
    public static bool TryGetCode(string? name, out int code)
    {
        code = 0;
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var trimmed = name.Trim();
        if (CodesByName.TryGetValue(trimmed, out code))
        {
            return true;
        }

        return trimmed.StartsWith(FallbackPrefix, StringComparison.OrdinalIgnoreCase)
            && int.TryParse(trimmed[FallbackPrefix.Length..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out code);
    }

    /// <summary>Opcode from a variant name (<c>no</c>, <c>nc</c>, <c>rising</c>, <c>toggle</c>, <c>lt</c>, <c>add</c> etc.).</summary>
    public static bool TryGetKind(string? kind, out VlxOpcode opcode)
    {
        opcode = default;
        return !string.IsNullOrWhiteSpace(kind) && Kinds.TryGetValue(kind.Trim().ToLowerInvariant(), out opcode);
    }

    public static VlxElementFamily FamilyOf(int code) => code switch
    {
        >= (int)VlxOpcode.ContactNo and <= (int)VlxOpcode.ContactFalling => VlxElementFamily.Contact,
        (int)VlxOpcode.CoilDirect or (int)VlxOpcode.CoilInverted or (int)VlxOpcode.CoilSet or (int)VlxOpcode.CoilReset or (int)VlxOpcode.CoilToggle => VlxElementFamily.Coil,
        >= VlxCompareRange.FirstCompare and <= VlxCompareRange.LastCompare => VlxElementFamily.Compare,
        (int)VlxOpcode.MathSub or (int)VlxOpcode.MathDiv or (int)VlxOpcode.MathAdd or (int)VlxOpcode.MathMul or (int)VlxOpcode.MathMod => VlxElementFamily.Math,
        _ => VlxElementFamily.None,
    };

    /// <summary>Horizontal (100) or vertical (101) wire.</summary>
    public static bool IsWire(int code) => code is (int)VlxOpcode.WireHorizontal or (int)VlxOpcode.WireVertical;

    /// <summary>Edge contact (202, 203): requires a row in <c>RiseFallTbl</c>.</summary>
    public static bool IsEdgeContact(int code) => code is (int)VlxOpcode.ContactRising or (int)VlxOpcode.ContactFalling;

    /// <summary>Element height in grid rows: compare 10, other single-row elements 7.</summary>
    public static int HeightOf(int code) => FamilyOf(code) == VlxElementFamily.Compare ? 10 : 7;
}
