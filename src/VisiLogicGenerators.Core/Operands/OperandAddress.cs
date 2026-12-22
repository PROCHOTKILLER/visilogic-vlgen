using System.Globalization;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Operands;

/// <summary>A VisiLogic operand address in text form: type and number, e.g. <c>MB 22</c> or <c>MB22</c>.</summary>
public readonly record struct OperandAddress(string Type, int Index)
{
    private const int MaxTypeLength = 3;
    private const int MaxDigits = 5;

    public override string ToString() => $"{Type} {Index.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Parses the "TYPE number" notation (optional space, any letter case); does not check the range or the allowed types.</summary>
    public static bool TryParse(string? text, out OperandAddress address, out string error)
    {
        address = default;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(text))
        {
            error = CoreText.Operands_AddressEmpty;
            return false;
        }

        var trimmed = text.Trim();
        var typeLength = 0;
        while (typeLength < trimmed.Length && char.IsAsciiLetter(trimmed[typeLength]))
        {
            typeLength++;
        }

        var digits = trimmed[typeLength..].TrimStart();
        if (typeLength is 0 or > MaxTypeLength
            || digits.Length is 0 or > MaxDigits
            || !digits.All(char.IsAsciiDigit))
        {
            error = Msg.Format(CoreText.Operands_AddressInvalid, text);
            return false;
        }

        address = new OperandAddress(
            trimmed[..typeLength].ToUpperInvariant(),
            int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture));
        return true;
    }
}
