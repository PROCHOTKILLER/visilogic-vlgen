namespace VisiLogicGenerators.Core.Graph;

/// <summary>Codes of the things the dependency graph cannot determine.</summary>
public static class GraphIssueCodes
{
    /// <summary>Ladder element code with unknown semantics.</summary>
    public const string UnknownElementCode = "GRF001";

    /// <summary>Indirect (pointer or block) addressing: more operands than the pins show may be used.</summary>
    public const string IndirectAddressing = "GRF002";

    /// <summary>Writes from PCOM or SCADA are not part of the project file.</summary>
    public const string ExternalWrites = "GRF003";

    /// <summary>Data Table block: the accessed table is not known.</summary>
    public const string DataTableBlock = "GRF004";
}
