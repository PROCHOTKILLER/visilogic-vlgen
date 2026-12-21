using System.Globalization;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Wspólny zapis operandu (<c>MI 21</c>) i rozpoznawanie „braku operandu” w kolumnach tabel HMI.</summary>
internal static class OperandFormat
{
    private const int SfCode = 8;

    /// <summary>Nazwa typu operandu: MB, MI, ..., SF, SDW; strona HMI to <c>page</c>, nieznany kod to <c>type&lt;n&gt;</c>.</summary>
    public static string TypeName(int code) =>
        OperandTypeCodes.NameOf(code)
        ?? (code == SfCode
            ? "SF"
            : code == OperandTypeCodes.HmiPage
                ? "page"
                : string.Create(CultureInfo.InvariantCulture, $"type{code}"));

    /// <summary>Zapis <c>MB 257</c>.</summary>
    public static string Format(int typeCode, int address) =>
        string.Create(CultureInfo.InvariantCulture, $"{TypeName(typeCode)} {address}");

    /// <summary>Wartość −1, a przy typie 0 także adres 0, oznacza brak operandu.</summary>
    public static bool IsNone(int typeCode, int address) => address == -1 || (typeCode == 0 && address == 0);
}
