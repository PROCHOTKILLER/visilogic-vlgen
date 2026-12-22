using System.Globalization;

namespace VisiLogicGenerators.Core.Localization;

/// <summary>Formatting of localized resource templates.</summary>
/// <remarks>
/// [INTENT AND RATIONALE]
/// The UI language selects only the template; arguments (numbers, operand addresses) are formatted invariantly so that
/// messages stay machine-comparable in every language.
/// </remarks>
internal static class Msg
{
    /// <summary>Formats a resource template with invariant formatting of the arguments.</summary>
    public static string Format(string template, params object?[] args) =>
        string.Format(CultureInfo.InvariantCulture, template, args);
}
