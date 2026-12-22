using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Operand on an element pin in canonical form (see <see cref="RungFingerprint.OperandText"/>).</summary>
/// <param name="InIdx">Input pin index (<c>OprndInIdx</c>), 0 for an output pin.</param>
/// <param name="OutIdx">Output pin index (<c>OprndOutIdx</c>), 0 for an input pin.</param>
/// <param name="Operand">Operand text from <see cref="RungFingerprint.OperandText"/>.</param>
public sealed record FingerprintPin(int InIdx, int OutIdx, string Operand);

/// <summary>A rung element in neutral form: geometry, flow and operands on pins (without database identifiers).</summary>
public sealed record FingerprintElement(int Type, int Xs, int Ys, int Dx, int Dy, int Flow, IReadOnlyList<FingerprintPin> Pins);

/// <summary>
/// Ladder rung fingerprint: a stable hash of the logical content, independent of database identifiers, comment and label.
/// </summary>
/// <remarks>
/// [INTENT AND RATIONALE]
/// The rung number and the guard comment do not detect a change of the rung content (e.g. an operand replaced by a person in VisiLogic).
/// The fingerprint lets an agent record in the manifest the rung state it saw in inspect, and lets the planner reject the plan when the project has changed.
/// [ALGORITHM AND MATH]
/// Canonical text: one line per element, lines sorted by (Ys, Xs, type) and line text, separated by LF.
/// Line: <c>E|type|xs|ys|dx|dy|flow|pins</c>, where pins are <c>i{in}o{out}={operand}</c> sorted by (in, out) and separated by commas
/// (empty text when the element has no operands). Operand: <c>{type}:{address}</c>, constant <c>k:{value}</c>, call <c>f:{name}</c>,
/// HMI page <c>p:{id}</c>. The fingerprint is <c>fp1:</c> followed by the first 16 hex characters (lower case) of the SHA-256 of the text in pure ASCII
/// (non-ASCII characters as <c>\uXXXX</c>); numbers in InvariantCulture. ElmntID, StripID, comment, label and blobs are not part of the hash.
/// </remarks>
public static class RungFingerprint
{
    /// <summary>Version prefix of the fingerprint algorithm.</summary>
    public const string Prefix = "fp1:";

    private const int HexLength = 16;
    private const int ConstantOperandType = 37;
    private const int SubroutineCallType = 31;
    private const int HmiPageType = 30;
    private const string DecimalFormat = "0.############################";

    /// <summary>Canonical rung text (without the hash); useful in diagnostics and tests.</summary>
    public static string Canonical(IEnumerable<FingerprintElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        var lines = elements
            .Select(e => (Element: e, Line: BuildLine(e)))
            .OrderBy(x => x.Element.Ys)
            .ThenBy(x => x.Element.Xs)
            .ThenBy(x => x.Element.Type)
            .ThenBy(x => x.Line, StringComparer.Ordinal)
            .Select(x => x.Line);
        return string.Join('\n', lines);
    }

    /// <summary>Rung fingerprint in the form <c>fp1:</c> + 16 hex characters.</summary>
    public static string Compute(IEnumerable<FingerprintElement> elements)
    {
        var bytes = Encoding.ASCII.GetBytes(Canonical(elements));
        var hash = SHA256.HashData(bytes);
        return Prefix + Convert.ToHexString(hash)[..HexLength].ToLowerInvariant();
    }

    /// <summary>Whether the text has the fingerprint form: <c>fp1:</c> and exactly 16 hex characters (lower case).</summary>
    public static bool IsValid(string? fingerprint)
    {
        if (fingerprint is null || fingerprint.Length != Prefix.Length + HexLength || !fingerprint.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        return fingerprint.Skip(Prefix.Length).All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
    }

    /// <summary>
    /// Canonical text of a pin operand.
    /// </summary>
    /// <param name="typeCode">Operand type code (<c>Elmnt_Oprnd_Type</c>).</param>
    /// <param name="address">Address; for a constant the index in the constants table, for a call the FuncID, for an HMI page the page Id.</param>
    /// <param name="constantValue">Constant value (already normalized) for the index, null when unknown.</param>
    /// <param name="functionName">Function name for the FuncID, null when unknown.</param>
    public static string OperandText(int typeCode, int address, Func<int, string?> constantValue, Func<int, string?> functionName)
    {
        ArgumentNullException.ThrowIfNull(constantValue);
        ArgumentNullException.ThrowIfNull(functionName);
        return typeCode switch
        {
            ConstantOperandType => constantValue(address) is { } value
                ? "k:" + value
                : string.Create(CultureInfo.InvariantCulture, $"k?{address}"),
            SubroutineCallType => functionName(address) is { Length: > 0 } name
                ? "f:" + name
                : string.Create(CultureInfo.InvariantCulture, $"f#{address}"),
            HmiPageType => string.Create(CultureInfo.InvariantCulture, $"p:{address}"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{typeCode}:{address}"),
        };
    }

    /// <summary>Normalizes a planner constant value (decimal number) to the fingerprint text form.</summary>
    public static string NormalizeConstant(decimal value) => value.ToString(DecimalFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// Normalizes a constant value from power-up text: a number gives the same form as <see cref="NormalizeConstant(decimal)"/>,
    /// text that is not a number stays unchanged after trimming; null and empty text give null.
    /// </summary>
    public static string? NormalizeConstant(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        return decimal.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? NormalizeConstant(number)
            : trimmed;
    }

    /// <summary>Function name without the characters after NUL and without leading or trailing spaces.</summary>
    public static string NormalizeName(string? name)
    {
        if (name is null)
        {
            return string.Empty;
        }

        var nul = name.IndexOf('\0', StringComparison.Ordinal);
        return (nul >= 0 ? name[..nul] : name).Trim();
    }

    private static string BuildLine(FingerprintElement element)
    {
        var pins = element.Pins
            .OrderBy(p => p.InIdx)
            .ThenBy(p => p.OutIdx)
            .ThenBy(p => p.Operand, StringComparer.Ordinal)
            .Select(p => string.Create(CultureInfo.InvariantCulture, $"i{p.InIdx}o{p.OutIdx}={AsciiEscape(p.Operand)}"));
        return string.Create(
            CultureInfo.InvariantCulture,
            $"E|{element.Type}|{element.Xs}|{element.Ys}|{element.Dx}|{element.Dy}|{element.Flow}|{string.Join(',', pins)}");
    }

    private static string AsciiEscape(string text)
    {
        if (text.All(c => c is >= ' ' and <= '~'))
        {
            return text;
        }

        var builder = new StringBuilder(text.Length + 8);
        foreach (var c in text)
        {
            if (c is >= ' ' and <= '~')
            {
                builder.Append(c);
            }
            else
            {
                builder.Append(string.Create(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}"));
            }
        }

        return builder.ToString();
    }
}
