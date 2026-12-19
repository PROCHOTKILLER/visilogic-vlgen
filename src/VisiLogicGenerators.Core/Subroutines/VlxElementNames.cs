namespace VisiLogicGenerators.Core.Subroutines;

/// <summary>Rodzina elementu drabinki: zmiana odmiany (<c>set-kind</c>) jest dozwolona tylko w obrębie jednej rodziny.</summary>
public enum VlxElementFamily
{
    None,
    Contact,
    Coil,
    Compare,
    Math,
}

/// <summary>Wspólna mapa nazw typów elementów drabinki (raport <c>inspect</c> i oczekiwania <c>expect.type</c> manifestu).</summary>
public static class VlxElementNames
{
    // [ARCHITEKTURA I ADR]
    // Jedna mapa kod <-> nazwa dla inspekcji i edycji drabinki, żeby nazwa widoczna w raporcie była dokładnie tą, której
    // agent użyje w 'expect.type'. Nieznany kod (np. blok funkcyjny) ma nazwę zastępczą 'fb-<kod>' i jest rozpoznawany z powrotem.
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

    /// <summary>Dozwolone wartości pola <c>kind</c> (wszystkie rodziny).</summary>
    public static IEnumerable<string> KindNames => Kinds.Keys;

    /// <summary>Nazwa typu elementu; nieznany kod daje <c>fb-&lt;kod&gt;</c>.</summary>
    public static string NameOf(int code) =>
        NamesByCode.TryGetValue(code, out var name) ? name : $"{FallbackPrefix}{code}";

    /// <summary>Kod typu z nazwy (wielkość liter bez znaczenia); obsługuje także nazwy zastępcze <c>fb-&lt;kod&gt;</c>.</summary>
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

    /// <summary>Opcode z nazwy odmiany (<c>no</c>, <c>nc</c>, <c>rising</c>, <c>toggle</c>, <c>lt</c>, <c>add</c> itd.).</summary>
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

    /// <summary>Linia pozioma (100) albo pionowa (101).</summary>
    public static bool IsWire(int code) => code is (int)VlxOpcode.WireHorizontal or (int)VlxOpcode.WireVertical;

    /// <summary>Styk zboczowy (202, 203): wymaga wiersza w <c>RiseFallTbl</c>.</summary>
    public static bool IsEdgeContact(int code) => code is (int)VlxOpcode.ContactRising or (int)VlxOpcode.ContactFalling;

    /// <summary>Wysokość elementu w wierszach siatki: porównanie 10, pozostałe elementy jednowierszowe 7.</summary>
    public static int HeightOf(int code) => FamilyOf(code) == VlxElementFamily.Compare ? 10 : 7;
}
