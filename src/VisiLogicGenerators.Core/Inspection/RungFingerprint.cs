using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Operand na pinie elementu w postaci kanonicznej (patrz <see cref="RungFingerprint.OperandText"/>).</summary>
/// <param name="InIdx">Indeks pinu wejściowego (<c>OprndInIdx</c>), 0 dla pinu wyjściowego.</param>
/// <param name="OutIdx">Indeks pinu wyjściowego (<c>OprndOutIdx</c>), 0 dla pinu wejściowego.</param>
/// <param name="Operand">Tekst operandu z <see cref="RungFingerprint.OperandText"/>.</param>
public sealed record FingerprintPin(int InIdx, int OutIdx, string Operand);

/// <summary>Element szczebla w postaci neutralnej: geometria, przepływ i operandy na pinach (bez identyfikatorów bazy).</summary>
public sealed record FingerprintElement(int Type, int Xs, int Ys, int Dx, int Dy, int Flow, IReadOnlyList<FingerprintPin> Pins);

/// <summary>
/// Odcisk szczebla drabinki: stabilny skrót treści logicznej, niezależny od identyfikatorów bazy, komentarza i etykiety.
/// </summary>
/// <remarks>
/// [INTENCJA I POWÓD DZIAŁANIA]
/// Numer szczebla i komentarz-strażnik nie wykrywają zmiany treści szczebla (np. podmiany operandu przez człowieka w VisiLogic).
/// Odcisk pozwala agentowi zapisać w manifeście stan szczebla, który widział w inspect, a planerowi odrzucić plan, gdy projekt się zmienił.
/// [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
/// Tekst kanoniczny: jedna linia na element, linie posortowane po (Ys, Xs, typ) i tekście linii, rozdzielone znakiem LF.
/// Linia: <c>E|typ|xs|ys|dx|dy|flow|piny</c>, gdzie piny to <c>i{in}o{out}={operand}</c> posortowane po (in, out) i rozdzielone przecinkiem
/// (pusty tekst, gdy element nie ma operandów). Operand: <c>{typ}:{adres}</c>, stała <c>k:{wartość}</c>, wywołanie <c>f:{nazwa}</c>,
/// strona HMI <c>p:{id}</c>. Odcisk to <c>fp1:</c> i pierwsze 16 znaków hex (małe litery) SHA-256 z tekstu w czystym ASCII
/// (znaki spoza ASCII jako <c>\uXXXX</c>); liczby w InvariantCulture. Do skrótu nie wchodzą ElmntID, StripID, komentarz, etykieta ani bloby.
/// </remarks>
public static class RungFingerprint
{
    /// <summary>Prefiks wersji algorytmu odcisku.</summary>
    public const string Prefix = "fp1:";

    private const int HexLength = 16;
    private const int ConstantOperandType = 37;
    private const int SubroutineCallType = 31;
    private const int HmiPageType = 30;
    private const string DecimalFormat = "0.############################";

    /// <summary>Tekst kanoniczny szczebla (bez skrótu); przydatny w diagnostyce i testach.</summary>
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

    /// <summary>Odcisk szczebla w postaci <c>fp1:</c> + 16 znaków hex.</summary>
    public static string Compute(IEnumerable<FingerprintElement> elements)
    {
        var bytes = Encoding.ASCII.GetBytes(Canonical(elements));
        var hash = SHA256.HashData(bytes);
        return Prefix + Convert.ToHexString(hash)[..HexLength].ToLowerInvariant();
    }

    /// <summary>Czy tekst ma postać odcisku: <c>fp1:</c> i dokładnie 16 znaków hex (małe litery).</summary>
    public static bool IsValid(string? fingerprint)
    {
        if (fingerprint is null || fingerprint.Length != Prefix.Length + HexLength || !fingerprint.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        return fingerprint.Skip(Prefix.Length).All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
    }

    /// <summary>
    /// Kanoniczny tekst operandu pinu.
    /// </summary>
    /// <param name="typeCode">Kod typu operandu (<c>Elmnt_Oprnd_Type</c>).</param>
    /// <param name="address">Adres; dla stałej indeks w tabeli stałych, dla wywołania FuncID, dla strony HMI Id strony.</param>
    /// <param name="constantValue">Wartość stałej (już znormalizowana) dla indeksu, null gdy nieznana.</param>
    /// <param name="functionName">Nazwa funkcji dla FuncID, null gdy nieznana.</param>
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

    /// <summary>Normalizacja wartości stałej z planera (liczba dziesiętna) do postaci tekstowej odcisku.</summary>
    public static string NormalizeConstant(decimal value) => value.ToString(DecimalFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// Normalizacja wartości stałej z tekstu power-up: liczba daje tę samą postać co <see cref="NormalizeConstant(decimal)"/>,
    /// tekst niebędący liczbą zostaje bez zmian po obcięciu spacji; null i pusty tekst dają null.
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

    /// <summary>Nazwa funkcji bez znaków po NUL i spacji brzegowych.</summary>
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
