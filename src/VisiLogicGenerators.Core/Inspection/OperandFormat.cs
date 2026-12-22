using System.Globalization;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Common operand notation (<c>MI 21</c>) and detection of "no operand" in the HMI table columns.</summary>
internal static class OperandFormat
{
    private const int SfCode = 8;

    /// <summary>Operand type name: MB, MI, ..., SF, SDW; an HMI page is <c>page</c>, an unknown code is <c>type&lt;n&gt;</c>.</summary>
    public static string TypeName(int code) =>
        OperandTypeCodes.NameOf(code)
        ?? (code == SfCode
            ? "SF"
            : code == OperandTypeCodes.HmiPage
                ? "page"
                : string.Create(CultureInfo.InvariantCulture, $"type{code}"));

    /// <summary>Notation <c>MB 257</c>.</summary>
    public static string Format(int typeCode, int address) =>
        string.Create(CultureInfo.InvariantCulture, $"{TypeName(typeCode)} {address}");

    /// <summary>The value -1, and with type 0 also address 0, means no operand.</summary>
    public static bool IsNone(int typeCode, int address) => address == -1 || (typeCode == 0 && address == 0);
}
