using System.Globalization;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <summary>HMI panel resolution in pixels (width x height).</summary>
public readonly record struct HmiScreen(int Width, int Height)
{
    /// <summary>320x240 panel (V350, V560, V570, SM35, V-Color); the default when the screens file gives no resolution.</summary>
    public static HmiScreen Default { get; } = new(HmiCodes.ScreenWidth, HmiCodes.ScreenHeight);

    /// <summary>Resolutions of the supported Vision and Samba panels with a color touch screen.</summary>
    public static IReadOnlyList<HmiScreen> Known { get; } = [Default, new(480, 272), new(800, 480), new(800, 600)];

    /// <summary>Resolutions of the supported monochrome panels (Compact and legacy project families).</summary>
    public static IReadOnlyList<HmiScreen> KnownMono { get; } = [new(128, 64), new(240, 64), new(320, 240)];

    // [ARCHITECTURE AND ADR]
    // The project database holds no resolution (the HMI and ProjectImages tables are the same for all models), so
    // it is derived from the unit model (HW_Elements). The prefix is compared after removing hyphens and spaces,
    // e.g. "V350-35-R34" -> "V35035R34", "V-1040" -> "V1040", "V-Color" -> "VCOLOR".
    // Data: Unitronics datasheets (V560, V570, V1040, SM35/43/70); V430, V700, V1210 and V-Color are assumed
    // from the panel family and still have to be confirmed on a controller.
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
        ("V120", new(128, 64)),
        ("V130", new(128, 64)),
        ("V230", new(128, 64)),
        ("V260", new(240, 64)),
        ("V280", new(320, 240)),
        ("V290", new(320, 240)),
        ("V530", new(320, 240)),
    ];

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Width}x{Height}");

    /// <summary>Whether the element (x, y, width, height) fits entirely on the screen.</summary>
    public bool Contains(int x, int y, int width, int height) =>
        x >= 0 && y >= 0 && x + width <= Width && y + height <= Height;

    /// <summary>Parses the "WIDTHxHEIGHT" notation (e.g. "800x480"); accepts only resolutions from <see cref="Known"/>.</summary>
    public static bool TryParse(string? text, out HmiScreen screen) => TryParseFrom(text, Known, out screen);

    /// <summary>Parses the "WIDTHxHEIGHT" notation of a monochrome panel; accepts only resolutions from <see cref="KnownMono"/>.</summary>
    public static bool TryParseMono(string? text, out HmiScreen screen) => TryParseFrom(text, KnownMono, out screen);

    private static bool TryParseFrom(string? text, IReadOnlyList<HmiScreen> allowed, out HmiScreen screen)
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
        if (!allowed.Contains(candidate))
        {
            return false;
        }

        screen = candidate;
        return true;
    }

    /// <summary>List of resolutions for messages, e.g. "320x240, 480x272, 800x480, 800x600".</summary>
    public static string KnownText => string.Join(", ", Known);

    /// <summary>List of monochrome resolutions for messages, e.g. "128x64, 240x64, 320x240".</summary>
    public static string KnownMonoText => string.Join(", ", KnownMono);

    /// <summary>Panel resolution for the unit model, or null when the model has no known graphic screen.</summary>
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
