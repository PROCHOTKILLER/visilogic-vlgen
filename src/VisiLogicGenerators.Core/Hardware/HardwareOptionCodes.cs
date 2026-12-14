namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Nazwy kodów opcji Memory Linked IO (<c>IOType</c> w <c>HW_Elements_Operands</c>) i filtra analogowego.</summary>
/// <remarks>
/// [OSTRZEŻENIA I KONSEKWENCJE]
/// Dane VisiLogic nie zawierają nazw opcji: znane są tylko pary ustalone na plikach REF_HW. Pozostałe kody zwracają null,
/// a surowy kod zostaje w raporcie, więc brak nazwy nie jest błędem.
/// [ARCHITEKTURA I ADR]
/// Odwzorowanie nazwa -> kod (<see cref="TryParseMode"/>, <see cref="TryParseFilter"/>) korzysta z tej samej tabeli co
/// odwzorowanie kod -> nazwa, więc oba kierunki nie mogą się rozjechać. Nazwa trybu jest zależna od <c>IOGeneralType</c> kanału.
/// </remarks>
public static class HardwareOptionCodes
{
    /// <summary>Kod filtra „medium” (<c>FilterType</c>).</summary>
    public const int FilterMedium = 2;

    private static readonly (int IoGeneralType, int IoType, string Name)[] KnownModes =
    [
        (3, 12, "0-10V"),
        (3, 14, "4-20mA"),
        (4, 42, "0-10V"),
        (4, 17, "4-20mA"),
        (3, 39, "PT100"),
        (3, 32, "TC-J"),
        (5, 5, "Counter"),
        (5, 9, "Frequency"),
    ];

    /// <summary>Nazwa trybu dla pary (<c>IOGeneralType</c>, <c>IOType</c>); null dla pary spoza tabeli.</summary>
    public static string? ModeName(int ioGeneralType, int ioType)
    {
        foreach (var (generalType, type, name) in KnownModes)
        {
            if (generalType == ioGeneralType && type == ioType)
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>Kod trybu dla nazwy (bez rozróżniania wielkości liter) w obrębie <c>IOGeneralType</c>; false dla nazwy spoza tabeli.</summary>
    public static bool TryParseMode(int ioGeneralType, string? name, out int code)
    {
        code = 0;
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var trimmed = name.Trim();
        foreach (var (generalType, type, known) in KnownModes)
        {
            if (generalType == ioGeneralType && string.Equals(known, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                code = type;
                return true;
            }
        }

        return false;
    }

    /// <summary>Nazwa filtra wejścia analogowego (<c>FilterType</c>): 2 = medium; pozostałe kody bez nazwy.</summary>
    public static string? FilterName(int filterType) => filterType == FilterMedium ? "medium" : null;

    /// <summary>Kod filtra dla nazwy „medium” (bez rozróżniania wielkości liter); false dla innych nazw.</summary>
    public static bool TryParseFilter(string? name, out int code)
    {
        code = 0;
        if (!string.Equals(name?.Trim(), "medium", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        code = FilterMedium;
        return true;
    }
}
