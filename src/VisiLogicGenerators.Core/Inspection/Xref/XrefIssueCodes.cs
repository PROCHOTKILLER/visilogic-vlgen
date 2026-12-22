namespace VisiLogicGenerators.Core.Inspection.Xref;

/// <summary>Finding codes of the <c>xref</c> command (XRF prefix); all have Info severity because they describe the project state, not a usage error.</summary>
public static class XrefIssueCodes
{
    /// <summary>Info: unknown ladder element code; the access direction (read or write) was inferred from the pin (one finding per code).</summary>
    public const string UnknownElementCode = "XRF001";

    /// <summary>Info: the operand is read but nothing writes it (ladder, HMI, hardware).</summary>
    public const string NoWriter = "XRF002";

    /// <summary>Info: the operand is written but nothing reads it.</summary>
    public const string NoReader = "XRF003";

    /// <summary>Info: the operand is written by both the ladder and the HMI.</summary>
    public const string WrittenByLadderAndHmi = "XRF004";

    /// <summary>Info: several direct coils (coil-direct) drive the same bit; the last one executed wins.</summary>
    public const string MultipleDirectCoils = "XRF005";
}
