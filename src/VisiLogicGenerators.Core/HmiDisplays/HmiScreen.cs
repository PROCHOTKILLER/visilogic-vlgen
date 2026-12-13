using System.Globalization;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <summary>Rozdzielczość panelu HMI w pikselach (szerokość x wysokość).</summary>
public readonly record struct HmiScreen(int Width, int Height)
{
    /// <summary>Panel 320x240 (V350, V560, V570, SM35, V-Color); domyślny, gdy plik ekranów nie podaje rozdzielczości.</summary>
    public static HmiScreen Default { get; } = new(HmiCodes.ScreenWidth, HmiCodes.ScreenHeight);

    /// <summary>Rozdzielczości obsługiwanych paneli Vision i Samba z kolorowym ekranem dotykowym.</summary>
    public static IReadOnlyList<HmiScreen> Known { get; } = [Default, new(480, 272), new(800, 480), new(800, 600)];

    // [ARCHITEKTURA I ADR]
    // Rozdzielczości nie ma w bazie projektu (tabele HMI i ProjectImages są takie same dla wszystkich modeli), więc
    // ustala się ją z modelu jednostki (HW_Elements). Prefiks porównywany po usunięciu myślników i spacji,
    // np. "V350-35-R34" -> "V35035R34", "V-1040" -> "V1040", "V-Color" -> "VCOLOR".
    // Dane: karty katalogowe Unitronics (V560, V570, V1040, SM35/43/70); V430, V700, V1210 i V-Color przyjęte
    // według rodziny paneli i do potwierdzenia na sterowniku.
    private static readonly (string Prefix, HmiScreen Screen)[] ModelScreens =
    [
        ("V1040", new(800, 600)),
        ("V1210", new(800, 600)),
        ("V700", new(800, 480)),
        ("SM70", new(800, 480)),
        ("V430", new(480, 272)),
        ("SM43", new(480, 272)),
        ("V350", Default),
        ("V560", Default),
        ("V570", Default),
        ("SM35", Default),
        ("VCOLOR", Default),
    ];

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Width}x{Height}");

    /// <summary>Czy element (x, y, szerokość, wysokość) mieści się w całości na ekranie.</summary>
    public bool Contains(int x, int y, int width, int height) =>
        x >= 0 && y >= 0 && x + width <= Width && y + height <= Height;

    /// <summary>Parsuje zapis "SZERxWYS" (np. "800x480"); akceptuje tylko rozdzielczości z <see cref="Known"/>.</summary>
    public static bool TryParse(string? text, out HmiScreen screen)
    {
        screen = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Trim().ToLowerInvariant().Split('x');
        if (parts.Length != 2
            || !int.TryParse(parts[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var width)
            || !int.TryParse(parts[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var height))
        {
            return false;
        }

        var candidate = new HmiScreen(width, height);
        if (!Known.Contains(candidate))
        {
            return false;
        }

        screen = candidate;
        return true;
    }

    /// <summary>Lista rozdzielczości do komunikatów, np. "320x240, 480x272, 800x480, 800x600".</summary>
    public static string KnownText => string.Join(", ", Known);

    /// <summary>Rozdzielczość panelu dla modelu jednostki albo null, gdy model nie ma znanego ekranu graficznego.</summary>
    public static HmiScreen? ForModel(string? model)
    {
        if (string.IsNullOrWhiteSpace(model))
        {
            return null;
        }

        var key = new string(model.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        foreach (var (prefix, screen) in ModelScreens)
        {
            if (key.StartsWith(prefix, StringComparison.Ordinal))
            {
                return screen;
            }
        }

        return null;
    }
}
