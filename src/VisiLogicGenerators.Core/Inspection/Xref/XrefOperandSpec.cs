using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace VisiLogicGenerators.Core.Inspection.Xref;

/// <summary>Zapytanie xref: typ operandu i zakres adresów (obustronnie włącznie; jeden adres to <c>From == To</c>).</summary>
/// <param name="Text">Postać kanoniczna zapytania, np. <c>MB 257</c> albo <c>MI 10-14</c>.</param>
/// <param name="TypeCode">Kod typu operandu w bazie (<c>Elmnt_Oprnd_Type</c>).</param>
/// <param name="TypeName">Nazwa typu wielkimi literami (MB, MI, ...).</param>
public sealed record XrefOperandSpec(string Text, int TypeCode, string TypeName, int From, int To)
{
    /// <summary>Największa dozwolona liczba adresów w jednym zapytaniu (ochrona przed zapytaniem o cały zakres pamięci).</summary>
    public const int MaxRange = 8192;

    private const int MaxAddress = 65535;

    private static readonly Dictionary<string, int> TypeCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MB"] = OperandTypeCodes.Mb,
        ["SB"] = OperandTypeCodes.Sb,
        ["MI"] = OperandTypeCodes.Mi,
        ["SI"] = OperandTypeCodes.Si,
        ["ML"] = OperandTypeCodes.Ml,
        ["SL"] = OperandTypeCodes.Sl,
        ["MF"] = OperandTypeCodes.Mf,
        ["SF"] = 8,
        ["I"] = OperandTypeCodes.Input,
        ["O"] = OperandTypeCodes.Output,
        ["T"] = OperandTypeCodes.Timer,
        ["C"] = OperandTypeCodes.Counter,
        ["MDW"] = OperandTypeCodes.Mdw,
        ["SDW"] = OperandTypeCodes.Sdw,
    };

    /// <summary>Liczba adresów w zapytaniu.</summary>
    public int Count => To - From + 1;

    /// <summary>
    /// Parsuje <c>&lt;typ&gt; &lt;adres&gt;[-&lt;adres&gt;]</c>, np. <c>MB 257</c>, <c>mi 10-14</c>, <c>MB257</c>.
    /// </summary>
    /// <remarks>
    /// [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    /// Typ spoza listy (np. stała 37, strona HMI 30), adres ujemny, odwrócony zakres i zakres większy niż <see cref="MaxRange"/> są odrzucane
    /// z komunikatem; metoda nie rzuca wyjątków dla złego tekstu.
    /// </remarks>
    public static bool TryParse(string? text, [NotNullWhen(true)] out XrefOperandSpec? spec, [NotNullWhen(false)] out string? error)
    {
        spec = null;
        error = null;
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            error = "pusty operand (oczekiwano np. 'MB 257' albo 'MI 10-14')";
            return false;
        }

        var split = 0;
        while (split < trimmed.Length && char.IsAsciiLetter(trimmed[split]))
        {
            split++;
        }

        var typeText = trimmed[..split];
        if (typeText.Length == 0 || !TypeCodes.TryGetValue(typeText, out var typeCode))
        {
            error = $"nieznany typ operandu w '{trimmed}' (dozwolone: {string.Join(", ", TypeCodes.Keys)})";
            return false;
        }

        var rest = string.Concat(trimmed[split..].Where(c => !char.IsWhiteSpace(c)));
        if (rest.Length == 0)
        {
            error = $"brak adresu w '{trimmed}' (oczekiwano np. 'MB 257' albo 'MB 257-260')";
            return false;
        }

        var parts = rest.Split('-');
        var last = 0;
        if (parts.Length > 2 || !TryParseAddress(parts[0], out var first) || (parts.Length == 2 && !TryParseAddress(parts[1], out last)))
        {
            error = $"zły adres w '{trimmed}' (oczekiwano liczby 0..{MaxAddress.ToString(CultureInfo.InvariantCulture)} albo zakresu od-do)";
            return false;
        }

        if (parts.Length == 1)
        {
            last = first;
        }

        if (last < first)
        {
            error = $"zakres w '{trimmed}' jest odwrócony (pierwszy adres większy od drugiego)";
            return false;
        }

        if (last - first + 1 > MaxRange)
        {
            error = $"zakres w '{trimmed}' obejmuje więcej niż {MaxRange.ToString(CultureInfo.InvariantCulture)} adresów";
            return false;
        }

        var name = typeText.ToUpperInvariant();
        var canonical = first == last
            ? string.Create(CultureInfo.InvariantCulture, $"{name} {first}")
            : string.Create(CultureInfo.InvariantCulture, $"{name} {first}-{last}");
        spec = new XrefOperandSpec(canonical, typeCode, name, first, last);
        return true;
    }

    private static bool TryParseAddress(string text, out int address) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out address) && address <= MaxAddress;
}
