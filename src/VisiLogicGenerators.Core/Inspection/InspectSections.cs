using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Sections of the <c>inspect</c> report selected with the <c>--section</c> option.</summary>
[Flags]
public enum InspectSections
{
    None = 0,
    Hardware = 1,
    Subroutines = 2,
    Operands = 4,
    Displays = 8,
    Trends = 16,
    Tables = 32,
    All = 63,

    /// <summary>Detailed ladder (rungs, elements, operands); outside <see cref="All"/> because the report is large.</summary>
    Ladder = 64,
}

/// <summary>Parsing of the section list from the command line.</summary>
public static class InspectSectionsParser
{
    private const string Allowed = "hardware, subroutines, operands, displays, trends, tables, ladder, all";

    /// <summary>An empty value or <c>all</c> gives all sections; an unknown name is an <see cref="ArgumentException"/> with the list of allowed ones.</summary>
    public static InspectSections Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return InspectSections.All;
        }

        var result = InspectSections.None;
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            result |= part.ToLowerInvariant() switch
            {
                "all" => InspectSections.All,
                "hardware" => InspectSections.Hardware,
                "subroutines" => InspectSections.Subroutines,
                "operands" => InspectSections.Operands,
                "displays" => InspectSections.Displays,
                "trends" => InspectSections.Trends,
                "tables" => InspectSections.Tables,
                "ladder" => InspectSections.Ladder,
                _ => throw new ArgumentException(
                    Msg.Format(CoreText.Common_UnknownSection, part, Allowed),
                    nameof(value)),
            };
        }

        return result == InspectSections.None
            ? throw new ArgumentException(Msg.Format(CoreText.Common_NoSectionGiven, Allowed), nameof(value))
            : result;
    }
}
