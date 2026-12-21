using System.Globalization;

namespace VisiLogicGenerators.Core.Diff;

/// <summary>Sekcje porównania wybierane opcją <c>--section</c> polecenia <c>diff</c>.</summary>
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

/// <summary>Parsowanie listy sekcji <c>diff</c> z wiersza poleceń.</summary>
public static class DiffSectionsParser
{
    private const string Allowed = "operands, ladder, displays, hardware, all";

    /// <summary>Pusta wartość lub <c>all</c> daje wszystkie sekcje; nieznana nazwa to <see cref="ArgumentException"/> z listą dozwolonych.</summary>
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
                    string.Create(CultureInfo.InvariantCulture, $"Nieznana sekcja '{part}'. Dozwolone: {Allowed}."),
                    nameof(value)),
            };
        }

        return result == DiffSections.None
            ? throw new ArgumentException($"Nie podano żadnej sekcji. Dozwolone: {Allowed}.", nameof(value))
            : result;
    }
}
