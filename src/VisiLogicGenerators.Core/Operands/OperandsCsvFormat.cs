using System.Text;

namespace VisiLogicGenerators.Core.Operands;

/// <summary>Specification of the VisiLogic operand import file (CSV).</summary>
public static class OperandsCsvFormat
{
    public const int AddressCount = 8192;
    public const int MaxDescriptionLength = 50;
    public const char Delimiter = ',';
    public const char CommaReplacement = '|';
    public const string LineEnding = "\r\n";

    // [PERFORMANCE]
    // Line separators inside an operand description: one array instead of an allocation on every call.
    private static readonly char[] LineBreakChars = ['\r', '\n'];

    /// <summary>Columns in a fixed order; the first one is the address number.</summary>
    public static IReadOnlyList<string> Columns { get; } =
    [
        "Address", "MB", "MI", "MF", "ML", "MDW",
        "SB", "SI", "SL", "SDW",
        "I", "O", "T", "C",
        "XB", "XI", "XL", "XDW",
    ];

    /// <summary>System columns: Unitronics factory descriptions, without a length limit.</summary>
    public static IReadOnlySet<string> SystemColumns { get; } = new HashSet<string>(StringComparer.Ordinal) { "SB", "SI", "SL", "SDW" };

    public static string Header => string.Join(Delimiter, Columns);

    // [ERROR HANDLING AND EDGE CASES]
    // VisiLogic imports the CSV as Windows-1250. In .NET, code page encodings require provider registration.
    public static Encoding FileEncoding
    {
        get
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1250);
        }
    }

    /// <summary>Removes line breaks, replaces commas with '|' and truncates a user description to 50 characters.</summary>
    public static string SanitizeDescription(string? raw, bool isSystemColumn)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        // [INTENT AND RATIONALE]
        // The VisiLogic parser does not support quotes: every comma shifts descriptions into the next column.
        var clean = string.Join(' ', raw.Split(LineBreakChars, StringSplitOptions.RemoveEmptyEntries)).Trim()
            .Replace(Delimiter, CommaReplacement);

        if (!isSystemColumn && clean.Length > MaxDescriptionLength)
        {
            clean = clean[..MaxDescriptionLength].TrimEnd();
        }

        return clean;
    }
}
