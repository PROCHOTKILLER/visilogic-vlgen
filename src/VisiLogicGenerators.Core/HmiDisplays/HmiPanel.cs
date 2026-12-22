namespace VisiLogicGenerators.Core.HmiDisplays;

/// <summary>HMI flavor of a project: color touch panels, Compact (V130) or legacy monochrome panels.</summary>
public enum HmiFlavor
{
    Color,
    Compact,
    Legacy,
}

/// <summary>Description of a monochrome panel together with the fonts of the project.</summary>
/// <remarks>
/// [ARCHITECTURE AND ADR]
/// The catalog is matched by the model key prefix (letters and digits, upper case), the same way as
/// <see cref="HmiScreen.ForModel"/>. Font metrics come from the project, so a panel exists only for a concrete project.
/// </remarks>
public sealed record HmiPanel(
    HmiFlavor Flavor,
    string Model,
    HmiScreen Screen,
    bool HasTouch,
    int LabelBackColor,
    int DefaultFont,
    IReadOnlyDictionary<int, HmiFontMetrics> Fonts)
{
    private const int CompactDefaultFont = 335357123;
    private const int LegacyDefaultFont = 1;
    private const string LegacyColorPrefix = "V29019C";

    private static readonly (string Prefix, HmiFlavor Flavor, HmiScreen Screen, bool HasTouch, int BackColor)[] Catalog =
    [
        ("V120", HmiFlavor.Legacy, new(128, 64), false, 3271679),
        ("V130", HmiFlavor.Compact, new(128, 64), false, 16777215),
        ("V230", HmiFlavor.Legacy, new(128, 64), false, 16754250),
        ("V260", HmiFlavor.Legacy, new(240, 64), false, 16754250),
        ("V280", HmiFlavor.Legacy, new(320, 240), true, 16777215),
        ("V290", HmiFlavor.Legacy, new(320, 240), true, 16777215),
        ("V530", HmiFlavor.Legacy, new(320, 240), true, 16777215),
    ];

    /// <summary>
    /// The panel of the model, or null when the model is unknown for the flavor, is the color V290 (V290-19-C) or the
    /// project has no readable font.
    /// </summary>
    public static HmiPanel? TryCreate(HmiFlavor flavor, string? model, IReadOnlyDictionary<int, HmiFontMetrics> fonts)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        if (string.IsNullOrWhiteSpace(model) || fonts.Count == 0)
        {
            return null;
        }

        var key = new string(model.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        if (key.StartsWith(LegacyColorPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        foreach (var entry in Catalog)
        {
            if (entry.Flavor == flavor && key.StartsWith(entry.Prefix, StringComparison.Ordinal))
            {
                var preferred = flavor == HmiFlavor.Compact ? CompactDefaultFont : LegacyDefaultFont;

                // [ERROR HANDLING AND EDGE CASES] Without the preferred font the smallest number (legacy) or the first
                // font of the table (Compact) is used.
                var defaultFont = fonts.ContainsKey(preferred)
                    ? preferred
                    : flavor == HmiFlavor.Legacy ? fonts.Keys.Min() : fonts.Keys.First();
                return new HmiPanel(flavor, model, entry.Screen, entry.HasTouch, entry.BackColor, defaultFont, fonts);
            }
        }

        return null;
    }
}
