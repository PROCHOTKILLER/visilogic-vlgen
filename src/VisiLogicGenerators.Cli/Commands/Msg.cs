using System.Globalization;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>Formatting of localized message templates from <c>CliText</c>.</summary>
/// <remarks>
/// [INTENT AND RATIONALE]
/// Templates use positional placeholders ({0}, {1}) with the same indices in every language. Formatting is always
/// culture-invariant, so numbers look the same in every interface language (the language changes words, not number formats).
/// </remarks>
internal static class Msg
{
    public static string Format(string template, params object?[] args) =>
        string.Format(CultureInfo.InvariantCulture, template, args);
}
