using System.Globalization;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Sekcje raportu <c>inspect</c> wybierane opcją <c>--section</c>.</summary>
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

    /// <summary>Szczegółowa drabinka (szczeble, elementy, operandy); poza <see cref="All"/>, bo raport jest duży.</summary>
    Ladder = 64,
}

/// <summary>Parsowanie listy sekcji z wiersza poleceń.</summary>
public static class InspectSectionsParser
{
    private const string Allowed = "hardware, subroutines, operands, displays, trends, tables, ladder, all";

    /// <summary>Pusta wartość lub <c>all</c> daje wszystkie sekcje; nieznana nazwa to <see cref="ArgumentException"/> z listą dozwolonych.</summary>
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
                    string.Create(CultureInfo.InvariantCulture, $"Nieznana sekcja '{part}'. Dozwolone: {Allowed}."),
                    nameof(value)),
            };
        }

        return result == InspectSections.None
            ? throw new ArgumentException($"Nie podano żadnej sekcji. Dozwolone: {Allowed}.", nameof(value))
            : result;
    }
}
