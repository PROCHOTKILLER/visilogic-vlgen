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

    /// <summary>Podpis nie daje się rozłożyć według wzoru (prefiks dnia, część środkowa, stały ogon).</summary>
    Malformed,

    /// <summary>Struktura zgodna, ale CRC wynikające z podpisu jest niedodatnie (przypadek niepotwierdzony na projektach VisiLogic).</summary>
    UnsupportedCrc,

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

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // PT121 = DD_MM_YY_HH_NN_SS; HMS to liczba z HHNNSS. Podpis (liczby dziesiętnie, bez zer wiodących):
    //   DD | MM*1e8 + YY*1e6 + HMS + CRC | DD-1 | MM+84 | "16" | HMS+282606
    // Długość nie jest stała: zależy od liczby cyfr dnia i miesiąca (np. 22 znaki dla dni 1-9 w grudniu, 24 dla dni 10-31),
    // więc podpisu nigdy nie wolno ciąć po stałych pozycjach. Wzór potwierdzono na 47 projektach; niepotwierdzone są
    // dzień 1 (DD-1 = 0) oraz część środkowa dłuższa niż 10 cyfr.
    private readonly record struct Timestamp(int Day, int Month, int Year, long Hms)
    {
        public long Base => (Month * MonthWeight) + (Year * YearWeight) + Hms;

        public string Prefix => Day.ToString(CultureInfo.InvariantCulture);

        public string Suffix => string.Create(CultureInfo.InvariantCulture, $"{Day - 1}{Month + MonthOffset}{Separator}{Hms + TimeOffset}");
    }

    [GeneratedRegex("^[0-9]{2}_[0-9]{2}_[0-9]{2}_[0-9]{2}_[0-9]{2}_[0-9]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex TimestampPattern();

    /// <summary>Buduje podpis ze znacznika czasu i CRC; <c>false</c>, gdy znacznik ma złą postać.</summary>
    public static bool TryBuild(string? pt121, long crc, out string signature)
    {
        signature = string.Empty;
        if (!TryParseTimestamp(pt121, out var timestamp))
        {
            return false;
        }

        signature = string.Concat(timestamp.Prefix, (timestamp.Base + crc).ToString(CultureInfo.InvariantCulture), timestamp.Suffix);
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
        if (pt58.Length <= prefix.Length + suffix.Length
            || !pt58.StartsWith(prefix, StringComparison.Ordinal)
            || !pt58.EndsWith(suffix, StringComparison.Ordinal))
        {
            return false;
        }

        var middle = pt58.AsSpan(prefix.Length, pt58.Length - prefix.Length - suffix.Length);
        if (middle[0] == '0' || !long.TryParse(middle, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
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

        return embedded > 0 ? ProjectSignatureState.Consistent : ProjectSignatureState.UnsupportedCrc;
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
