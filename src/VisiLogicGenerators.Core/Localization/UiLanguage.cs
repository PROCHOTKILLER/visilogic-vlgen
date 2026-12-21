using System.Globalization;

namespace VisiLogicGenerators.Core.Localization;

/// <summary>
/// Selects and applies the language of user-facing text (en, de, pl).
/// </summary>
/// <remarks>
/// [INTENT AND RATIONALE]
/// Only the UI culture (resource lookup) is switched. <see cref="CultureInfo.CurrentCulture"/> stays untouched, so number,
/// date and file-format conventions of generated files do not depend on the interface language.
/// Priority of the source: explicit request (<c>--lang</c>) > environment variable <c>VLGEN_LANG</c> >
/// system UI language > English.
/// </remarks>
public static class UiLanguage
{
    /// <summary>Name of the environment variable that selects the interface language.</summary>
    public const string EnvironmentVariable = "VLGEN_LANG";

    /// <summary>Fallback language, also the language of the neutral resources.</summary>
    public const string Default = "en";

    private static readonly string[] SupportedCodes = ["en", "de", "pl"];

    /// <summary>Supported language codes (ISO 639-1), in display order.</summary>
    public static IReadOnlyList<string> Supported => SupportedCodes;

    /// <summary>Code of the language applied last by <see cref="Apply"/> (English until then).</summary>
    public static string Current { get; private set; } = Default;

    /// <summary>Checks whether <paramref name="code"/> is one of the supported codes (case-insensitive, trimmed).</summary>
    public static bool IsSupported(string? code) => Normalize(code) is not null;

    /// <summary>Returns the supported code for <paramref name="code"/> or <c>null</c> when it is not supported.</summary>
    public static string? Normalize(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var trimmed = code.Trim();
        foreach (var supported in SupportedCodes)
        {
            if (string.Equals(supported, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return supported;
            }
        }

        return null;
    }

    /// <summary>
    /// Resolves the language code: <paramref name="requested"/> > <paramref name="environmentValue"/> > system UI culture > English.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="requested"/> is set but not supported (the caller reports a usage error).</exception>
    public static string Resolve(string? requested, string? environmentValue, CultureInfo systemUiCulture)
    {
        ArgumentNullException.ThrowIfNull(systemUiCulture);

        if (requested is not null)
        {
            return Normalize(requested)
                ?? throw new ArgumentException($"Unsupported language '{requested}' (supported: {string.Join(", ", SupportedCodes)}).", nameof(requested));
        }

        // [ERROR HANDLING AND EDGE CASES]
        // A bad value in the environment must not break the tool (it may be set globally for another program), so it is ignored.
        var fromEnvironment = Normalize(environmentValue);
        if (fromEnvironment is not null)
        {
            return fromEnvironment;
        }

        return Normalize(systemUiCulture.TwoLetterISOLanguageName) ?? Default;
    }

    /// <summary>
    /// Applies the language to the current thread and to threads created later (UI culture only).
    /// Returns the code actually applied; falls back to English when the culture is unavailable on this machine.
    /// </summary>
    public static string Apply(string code)
    {
        var normalized = Normalize(code) ?? Default;
        CultureInfo culture;
        try
        {
            culture = CultureInfo.GetCultureInfo(normalized);
        }
        catch (CultureNotFoundException)
        {
            normalized = Default;
            culture = TryEnglish();
        }

        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Current = normalized;
        return normalized;
    }

    private static CultureInfo TryEnglish()
    {
        try
        {
            return CultureInfo.GetCultureInfo(Default);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }
}
