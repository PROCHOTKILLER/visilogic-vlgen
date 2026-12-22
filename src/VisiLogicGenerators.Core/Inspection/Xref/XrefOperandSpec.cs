using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Inspection.Xref;

/// <summary>An xref query: operand type and address range (inclusive at both ends; a single address is <c>From == To</c>).</summary>
/// <param name="Text">Canonical form of the query, e.g. <c>MB 257</c> or <c>MI 10-14</c>.</param>
/// <param name="TypeCode">Operand type code in the database (<c>Elmnt_Oprnd_Type</c>).</param>
/// <param name="TypeName">Type name in upper case (MB, MI, ...).</param>
public sealed record XrefOperandSpec(string Text, int TypeCode, string TypeName, int From, int To)
{
    /// <summary>Largest allowed number of addresses in one query (protection against querying the whole memory range).</summary>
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

    /// <summary>Number of addresses in the query.</summary>
    public int Count => To - From + 1;

    /// <summary>
    /// Parses <c>&lt;type&gt; &lt;address&gt;[-&lt;address&gt;]</c>, e.g. <c>MB 257</c>, <c>mi 10-14</c>, <c>MB257</c>.
    /// </summary>
    /// <remarks>
    /// [ERROR HANDLING AND EDGE CASES]
    /// A type outside the list (e.g. constant 37, HMI page 30), a negative address, a reversed range and a range larger than <see cref="MaxRange"/>
    /// are rejected with a message; the method does not throw for bad text.
    /// </remarks>
    public static bool TryParse(string? text, [NotNullWhen(true)] out XrefOperandSpec? spec, [NotNullWhen(false)] out string? error)
    {
        spec = null;
        error = null;
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            error = CoreText.Xref_EmptyOperand;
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
            error = Msg.Format(CoreText.Xref_UnknownOperandType, trimmed, string.Join(", ", TypeCodes.Keys));
            return false;
        }

        var rest = string.Concat(trimmed[split..].Where(c => !char.IsWhiteSpace(c)));
        if (rest.Length == 0)
        {
            error = Msg.Format(CoreText.Xref_MissingAddress, trimmed);
            return false;
        }

        var parts = rest.Split('-');
        var last = 0;
        if (parts.Length > 2 || !TryParseAddress(parts[0], out var first) || (parts.Length == 2 && !TryParseAddress(parts[1], out last)))
        {
            error = Msg.Format(CoreText.Xref_BadAddress, trimmed, MaxAddress.ToString(CultureInfo.InvariantCulture));
            return false;
        }

        if (parts.Length == 1)
        {
            last = first;
        }

        if (last < first)
        {
            error = Msg.Format(CoreText.Xref_ReversedRange, trimmed);
            return false;
        }

        if (last - first + 1 > MaxRange)
        {
            error = Msg.Format(CoreText.Xref_RangeTooLarge, trimmed, MaxRange.ToString(CultureInfo.InvariantCulture));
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
