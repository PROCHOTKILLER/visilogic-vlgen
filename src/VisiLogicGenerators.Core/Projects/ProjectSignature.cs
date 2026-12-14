using System.Globalization;
using System.Text.RegularExpressions;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Stan podpisu projektu (ProjectTable 58) względem znacznika czasu (ProjectTable 121) i CRC tabeli funkcji.</summary>
public enum ProjectSignatureState
{
    /// <summary>ProjectTable 58 jest pusta albo jej brak.</summary>
    Missing = 0,

    /// <summary>ProjectTable 121 nie ma postaci DD_MM_YY_HH_NN_SS.</summary>
    BadTimestamp,

    /// <summary>Podpis nie daje się rozłożyć według wzoru (prefiks dnia, 10-cyfrowa część środkowa, stały ogon).</summary>
    Malformed,

    /// <summary>Struktura zgodna ze wzorem; CRC tabeli funkcji nie zostało policzone (brak COM).</summary>
    Consistent,

    /// <summary>Podpis odtworzony w całości ze wzoru i CRC tabeli funkcji.</summary>
    Verified,

    /// <summary>Struktura zgodna, ale CRC zapisane w podpisie różni się od CRC tabeli funkcji.</summary>
    CrcMismatch,
}

/// <summary>Wzór podpisu projektu VisiLogic (ProjectTable 58) liczony ze znacznika czasu (ProjectTable 121) i CRC <c>LdrFunctions</c>.</summary>
public static partial class ProjectSignature
{
    private const long MonthWeight = 100_000_000L;
    private const long YearWeight = 1_000_000L;
    private const int MonthOffset = 84;
    private const string Separator = "16";
    private const long TimeOffset = 282_606L;
    private const int MiddleDigits = 10;
    private const long MiddleLimit = 10_000_000_000L;

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // PT121 = DD_MM_YY_HH_NN_SS; HMS to liczba z HHNNSS. Podpis (liczby dziesiętnie):
    //   DD | MM*1e8 + YY*1e6 + HMS + CRC (zawsze 10 cyfr, z zerami wiodącymi) | DD-1 | MM+84 | "16" | HMS+282606
    // CRC z COM jest liczbą 32-bitową ze znakiem: w projektach rodziny V (V120, V230, V260, V280, V290, V530) VisiLogic
    // zapisał CRC -935757848 i środek "0290415654" (13.12.2026, 6 projektów); bez dopełnienia do 10 cyfr wzór je odrzucał.
    // Długość podpisu zależy tylko od liczby cyfr dnia (22 znaki dla dni 1-9, 24 dla dni 10-31), więc podpisu nie wolno
    // ciąć po stałych pozycjach. Wzór potwierdzono na 65 projektach; niepotwierdzone są dzień 1 (DD-1 = 0) i suma środka
    // poza zakresem 0..9 999 999 999 (TryBuild odmawia, podpisujący dobiera sól).
    private readonly record struct Timestamp(int Day, int Month, int Year, long Hms)
    {
        public long Base => (Month * MonthWeight) + (Year * YearWeight) + Hms;

        public string Prefix => Day.ToString(CultureInfo.InvariantCulture);

        public string Suffix => string.Create(CultureInfo.InvariantCulture, $"{Day - 1}{Month + MonthOffset}{Separator}{Hms + TimeOffset}");
    }

    [GeneratedRegex("^[0-9]{2}_[0-9]{2}_[0-9]{2}_[0-9]{2}_[0-9]{2}_[0-9]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex TimestampPattern();

    /// <summary>Buduje podpis ze znacznika czasu i CRC; <c>false</c>, gdy znacznik ma złą postać albo suma nie mieści się w 10 cyfrach.</summary>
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

    /// <summary>Odczytuje CRC zapisane w podpisie; <c>false</c>, gdy podpis nie pasuje do wzoru dla danego znacznika czasu.</summary>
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

    /// <summary>Ocenia podpis; <paramref name="actualCrc"/> (CRC tabeli funkcji z COM) pozwala potwierdzić go w całości.</summary>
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
