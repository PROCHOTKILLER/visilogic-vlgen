namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Przypisanie Memory Linked IO: kanał elementu sprzętowego związany z operandami (jeden <c>IOID</c> wiersza <c>HW_Elements_Operands</c>).</summary>
/// <param name="ElementId">Identyfikator elementu (<c>HW_Elements.ElementID</c>).</param>
/// <param name="IoId">Identyfikator przypisania (<c>IOID</c>, wartość nieujemna).</param>
/// <param name="IoGeneralIndex">Numer kanału w pliku ini (<c>IOgeneralIndex</c>).</param>
/// <param name="IsNew">Prawda, gdy przypisanie pochodzi z planowanej zmiany, a nie z pliku bazowego.</param>
public sealed record HardwareAssignment(int ElementId, int IoId, int IoGeneralIndex, bool IsNew);
