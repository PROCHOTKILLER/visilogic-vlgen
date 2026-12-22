namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Additional, more expensive database reads beyond the basic set of <c>inspect</c> sections.</summary>
public sealed record InspectionReadOptions
{
    /// <summary>HMI element details (position, colors, text, Binary blob); needed for <c>--display</c>.</summary>
    public bool DisplayDetails { get; init; }

    /// <summary>Operands from the HMI, trend and curve columns and the HMI element type; needed for <c>xref</c>.</summary>
    public bool OperandRefs { get; init; }
}
