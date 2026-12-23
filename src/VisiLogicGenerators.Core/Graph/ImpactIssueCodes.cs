namespace VisiLogicGenerators.Core.Graph;

/// <summary>Codes of the impact findings.</summary>
public static class ImpactIssueCodes
{
    /// <summary>A changed rung writes a physical output.</summary>
    public const string OutputWrittenByChange = "IMP001";

    /// <summary>A physical output is reached indirectly from a changed value.</summary>
    public const string OutputReachedIndirectly = "IMP002";

    /// <summary>New conflict of direct coils.</summary>
    public const string CoilConflict = "IMP003";

    /// <summary>An output is written by a rung that wrote no output before.</summary>
    public const string NewOutputWriter = "IMP004";

    /// <summary>An operand lost all producers but is still consumed.</summary>
    public const string ProducerLost = "IMP005";

    /// <summary>A written operand lost all consumers.</summary>
    public const string ConsumerLost = "IMP006";

    /// <summary>Newly used I/O without a hardware assignment.</summary>
    public const string UnassignedIo = "IMP007";

    /// <summary>Operand newly written both by the ladder and by the HMI.</summary>
    public const string LadderAndHmiWrite = "IMP008";

    /// <summary>Operand may be touched by indirect addressing.</summary>
    public const string IndirectReach = "IMP009";
}
