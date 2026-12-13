using System.Text;

namespace VisiLogicGenerators.Core.Operands;

/// <summary>Specyfikacja pliku importu operandów VisiLogic (CSV).</summary>
public static class OperandsCsvFormat
{
    public const int AddressCount = 8192;
    public const int MaxDescriptionLength = 50;
    public const char Delimiter = ',';
    public const char CommaReplacement = '|';
    public const string LineEnding = "\r\n";

    // [OPTYMALIZACJA WYDAJNOŚCI (PERFORMANCE)]
    // Separatory wierszy w opisie operandu: jedna tablica zamiast alokacji przy każdym wywołaniu.
    private static readonly char[] LineBreakChars = ['\r', '\n'];

    /// <summary>Kolumny w stałej kolejności; pierwsza to numer adresu.</summary>
    public static IReadOnlyList<string> Columns { get; } =
    [
        "Address", "MB", "MI", "MF", "ML", "MDW",
        "SB", "SI", "SL", "SDW",
        "I", "O", "T", "C",
        "XB", "XI", "XL", "XDW",
    ];

    /// <summary>Kolumny systemowe: opisy fabryczne Unitronics, bez limitu długości.</summary>
    public static IReadOnlySet<string> SystemColumns { get; } = new HashSet<string>(StringComparer.Ordinal) { "SB", "SI", "SL", "SDW" };

    public static string Header => string.Join(Delimiter, Columns);

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // VisiLogic importuje CSV w Windows-1250. W .NET kodowania stron kodowych wymagają rejestracji providera.
    public static Encoding FileEncoding
    {
        get
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1250);
        }
    }

    /// <summary>Usuwa znaki nowej linii, zamienia przecinki na '|' i przycina opis użytkownika do 50 znaków.</summary>
    public static string SanitizeDescription(string? raw, bool isSystemColumn)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Parser VisiLogic nie obsługuje cudzysłowów: każdy przecinek przesuwa opisy do sąsiedniej kolumny.
        var clean = string.Join(' ', raw.Split(LineBreakChars, StringSplitOptions.RemoveEmptyEntries)).Trim()
            .Replace(Delimiter, CommaReplacement);

        if (!isSystemColumn && clean.Length > MaxDescriptionLength)
        {
            clean = clean[..MaxDescriptionLength].TrimEnd();
        }

        return clean;
    }
}
