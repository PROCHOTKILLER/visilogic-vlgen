using System.Globalization;

namespace VisiLogicGenerators.Core.Operands;

/// <summary>Adres operandu VisiLogic w zapisie tekstowym: typ i numer, np. <c>MB 22</c> lub <c>MB22</c>.</summary>
public readonly record struct OperandAddress(string Type, int Index)
{
    private const int MaxTypeLength = 3;
    private const int MaxDigits = 5;

    public override string ToString() => $"{Type} {Index.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Rozbiera zapis „TYP numer” (spacja opcjonalna, wielkość liter dowolna); nie sprawdza zakresu ani dozwolonych typów.</summary>
    public static bool TryParse(string? text, out OperandAddress address, out string error)
    {
        address = default;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(text))
        {
            error = "pusty adres operandu";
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
            error = $"niepoprawny adres '{text}' (oczekiwano zapisu typu 'MB 22')";
            return false;
        }

        address = new OperandAddress(
            trimmed[..typeLength].ToUpperInvariant(),
            int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture));
        return true;
    }
}
