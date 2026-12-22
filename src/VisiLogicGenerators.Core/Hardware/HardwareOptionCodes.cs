namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Names of Memory Linked IO option codes (<c>IOType</c> in <c>HW_Elements_Operands</c>) and of the analog filter.</summary>
/// <remarks>
/// [WARNINGS AND CONSEQUENCES]
/// VisiLogic data contain no option names: only the pairs established on the REF_HW files are known. Other codes return null
/// and the raw code stays in the report, so a missing name is not an error.
/// [ARCHITECTURE AND ADR]
/// The name -> code mapping (<see cref="TryParseMode"/>, <see cref="TryParseFilter"/>) uses the same table as the
/// code -> name mapping, so the two directions cannot diverge. The mode name depends on the channel <c>IOGeneralType</c>.
/// </remarks>
public static class HardwareOptionCodes
{
    /// <summary>Code of the "medium" filter (<c>FilterType</c>).</summary>
    public const int FilterMedium = 2;

    private static readonly (int IoGeneralType, int IoType, string Name)[] KnownModes =
    [
        (3, 12, "0-10V"),
        (3, 14, "4-20mA"),
        (4, 42, "0-10V"),
        (4, 17, "4-20mA"),
        (3, 39, "PT100"),
        (3, 32, "TC-J"),
        (5, 5, "Counter"),
        (5, 9, "Frequency"),
    ];

    /// <summary>Mode name for the pair (<c>IOGeneralType</c>, <c>IOType</c>); null for a pair outside the table.</summary>
    public static string? ModeName(int ioGeneralType, int ioType)
    {
        foreach (var (generalType, type, name) in KnownModes)
        {
            if (generalType == ioGeneralType && type == ioType)
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>Mode code for a name (letter case ignored) within <c>IOGeneralType</c>; false for a name outside the table.</summary>
    public static bool TryParseMode(int ioGeneralType, string? name, out int code)
    {
        code = 0;
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var trimmed = name.Trim();
        foreach (var (generalType, type, known) in KnownModes)
        {
            if (generalType == ioGeneralType && string.Equals(known, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                code = type;
                return true;
            }
        }

        return false;
    }

    /// <summary>Analog input filter name (<c>FilterType</c>): 2 = medium; other codes have no name.</summary>
    public static string? FilterName(int filterType) => filterType == FilterMedium ? "medium" : null;

    /// <summary>Filter code for the name "medium" (letter case ignored); false for other names.</summary>
    public static bool TryParseFilter(string? name, out int code)
    {
        code = 0;
        if (!string.Equals(name?.Trim(), "medium", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        code = FilterMedium;
        return true;
    }
}
