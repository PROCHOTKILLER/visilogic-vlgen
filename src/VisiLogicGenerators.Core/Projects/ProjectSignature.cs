using System.Globalization;
using System.Text.RegularExpressions;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>State of the project signature (ProjectTable 58) relative to the timestamp (ProjectTable 121) and the CRC of the function table.</summary>
public enum ProjectSignatureState
{
    /// <summary>ProjectTable 58 is empty or missing.</summary>
    Missing = 0,

    /// <summary>ProjectTable 121 does not have the form DD_MM_YY_HH_NN_SS.</summary>
    BadTimestamp,

    /// <summary>The signature cannot be decomposed according to the formula (day prefix, 10-digit middle part, fixed tail).</summary>
    Malformed,

    /// <summary>The structure matches the formula; the CRC of the function table was not computed (no COM).</summary>
    Consistent,

    /// <summary>The signature is reproduced completely from the formula and the CRC of the function table.</summary>
    Verified,

    /// <summary>The structure matches, but the CRC stored in the signature differs from the CRC of the function table.</summary>
    CrcMismatch,
}

/// <summary>The formula of the VisiLogic project signature (ProjectTable 58) computed from the timestamp (ProjectTable 121) and the CRC of <c>LdrFunctions</c>.</summary>
public static partial class ProjectSignature
{
    private const long MonthWeight = 100_000_000L;
    private const long YearWeight = 1_000_000L;
    private const int MonthOffset = 84;
    private const string Separator = "16";
    private const long TimeOffset = 282_606L;
    private const int MiddleDigits = 10;
    private const long MiddleLimit = 10_000_000_000L;

    // [ALGORITHM AND MATH]
    // PT121 = DD_MM_YY_HH_NN_SS; HMS is the number formed from HHNNSS. Signature (numbers in decimal):
    //   DD | MM*1e8 + YY*1e6 + HMS + CRC (always 10 digits, with leading zeros) | DD-1 | MM+84 | "16" | HMS+282606
    // The CRC from COM is a signed 32-bit number: in projects of the V family (V120, V230, V260, V280, V290, V530) VisiLogic
    // saved CRC -935757848 and the middle part "0290415654" (13.12.2026, 6 projects); without padding to 10 digits the formula rejected them.
    // The signature length depends only on the number of digits of the day (22 characters for days 1-9, 24 for days 10-31), so the signature
    // must not be cut at fixed positions. The formula was confirmed on 65 projects; day 1 (DD-1 = 0) and a middle sum
    // outside the range 0..9 999 999 999 are unconfirmed (TryBuild refuses, the signer picks a salt).
    private readonly record struct Timestamp(int Day, int Month, int Year, long Hms)
    {
        public long Base => (Month * MonthWeight) + (Year * YearWeight) + Hms;

        public string Prefix => Day.ToString(CultureInfo.InvariantCulture);

        public string Suffix => string.Create(CultureInfo.InvariantCulture, $"{Day - 1}{Month + MonthOffset}{Separator}{Hms + TimeOffset}");
    }

    [GeneratedRegex("^[0-9]{2}_[0-9]{2}_[0-9]{2}_[0-9]{2}_[0-9]{2}_[0-9]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex TimestampPattern();

    /// <summary>Builds the signature from the timestamp and the CRC; <c>false</c> when the timestamp has a wrong form or the sum does not fit in 10 digits.</summary>
    public static bool TryBuild(string? pt121, long crc, out string signature)
    {
        signature = string.Empty;
        if (!TryParseTimestamp(pt121, out var timestamp))
        {
            return false;
        }

        var middle = timestamp.Base + crc;
        if (middle is < 0 or >= MiddleLimit)
        {
            return false;
        }

        signature = string.Concat(timestamp.Prefix, middle.ToString("D10", CultureInfo.InvariantCulture), timestamp.Suffix);
        return true;
    }

    /// <summary>Reads the CRC stored in the signature; <c>false</c> when the signature does not match the formula for the given timestamp.</summary>
    public static bool TryExtractCrc(string? pt121, string? pt58, out long crc)
    {
        crc = 0;
        if (string.IsNullOrEmpty(pt58) || !TryParseTimestamp(pt121, out var timestamp))
        {
            return false;
        }

        var prefix = timestamp.Prefix;
        var suffix = timestamp.Suffix;
        if (pt58.Length != prefix.Length + MiddleDigits + suffix.Length
            || !pt58.StartsWith(prefix, StringComparison.Ordinal)
            || !pt58.EndsWith(suffix, StringComparison.Ordinal))
        {
            return false;
        }

        var middle = pt58.AsSpan(prefix.Length, MiddleDigits);
        if (!long.TryParse(middle, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        crc = value - timestamp.Base;
        return true;
    }

    /// <summary>Evaluates the signature; <paramref name="actualCrc"/> (CRC of the function table from COM) allows it to be confirmed completely.</summary>
    public static ProjectSignatureState Check(string? pt121, string? pt58, long? actualCrc)
    {
        if (string.IsNullOrEmpty(pt58))
        {
            return ProjectSignatureState.Missing;
        }

        if (!TryParseTimestamp(pt121, out _))
        {
            return ProjectSignatureState.BadTimestamp;
        }

        if (!TryExtractCrc(pt121, pt58, out var embedded))
        {
            return ProjectSignatureState.Malformed;
        }

        if (actualCrc is long crc)
        {
            return embedded == crc ? ProjectSignatureState.Verified : ProjectSignatureState.CrcMismatch;
        }

        return ProjectSignatureState.Consistent;
    }

    private static bool TryParseTimestamp(string? pt121, out Timestamp timestamp)
    {
        timestamp = default;
        if (pt121 is null || !TimestampPattern().IsMatch(pt121))
        {
            return false;
        }

        var parts = pt121.Split('_');
        timestamp = new Timestamp(
            int.Parse(parts[0], CultureInfo.InvariantCulture),
            int.Parse(parts[1], CultureInfo.InvariantCulture),
            int.Parse(parts[2], CultureInfo.InvariantCulture),
            long.Parse(string.Concat(parts[3], parts[4], parts[5]), CultureInfo.InvariantCulture));
        return true;
    }
}
