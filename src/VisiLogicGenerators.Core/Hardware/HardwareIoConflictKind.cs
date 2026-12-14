namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Rodzaj konfliktu przypisań Memory Linked IO w jednym elemencie sprzętowym.</summary>
public enum HardwareIoConflictKind
{
    /// <summary>Ten sam kanał (<c>IOgeneralIndex</c>) ma więcej niż jedno przypisanie.</summary>
    DuplicateChannel,

    /// <summary>Kilka różnych kanałów używa tego samego fizycznego szybkiego wejścia lub wyjścia (ten sam <c>DestOperand</c>).</summary>
    SharedPhysicalPoint,
}
