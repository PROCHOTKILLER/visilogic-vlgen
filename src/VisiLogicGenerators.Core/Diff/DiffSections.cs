using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Diff;

/// <summary>Comparison sections selected with the <c>--section</c> option of the <c>diff</c> command.</summary>
[Flags]
public enum DiffSections
{
    None = 0,
    Operands = 1,
    Ladder = 2,
    Displays = 4,
    Hardware = 8,
    All = 15,
}

/// <summary>Parsing of the <c>diff</c> section list from the command line.</summary>
public static class DiffSectionsParser
{
    private const string Allowed = "operands, ladder, displays, hardware, all";

    /// <summary>An empty value or <c>all</c> gives all sections; an unknown name is an <see cref="ArgumentException"/> with the list of allowed ones.</summary>
    public static DiffSections Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return DiffSections.All;
        }

        var result = DiffSections.None;
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            result |= part.ToLowerInvariant() switch
            {
                "all" => DiffSections.All,
                "operands" => DiffSections.Operands,
                "ladder" => DiffSections.Ladder,
                "displays" => DiffSections.Displays,
                "hardware" => DiffSections.Hardware,
                _ => throw new ArgumentException(
                    Msg.Format(CoreText.Common_UnknownSection, part, Allowed),
                    nameof(value)),
            };
        }

        return result == DiffSections.None
            ? throw new ArgumentException(Msg.Format(CoreText.Common_NoSectionGiven, Allowed), nameof(value))
            : result;
    }
}
