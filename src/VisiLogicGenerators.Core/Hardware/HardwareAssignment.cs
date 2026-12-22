namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Memory Linked IO assignment: a hardware element channel bound to operands (one <c>IOID</c> of <c>HW_Elements_Operands</c> rows).</summary>
/// <param name="ElementId">Element identifier (<c>HW_Elements.ElementID</c>).</param>
/// <param name="IoId">Assignment identifier (<c>IOID</c>, non-negative value).</param>
/// <param name="IoGeneralIndex">Channel number in the ini file (<c>IOgeneralIndex</c>).</param>
/// <param name="IsNew">True when the assignment comes from a planned change and not from the base file.</param>
public sealed record HardwareAssignment(int ElementId, int IoId, int IoGeneralIndex, bool IsNew);
