namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Kind of a Memory Linked IO assignment conflict within one hardware element.</summary>
public enum HardwareIoConflictKind
{
    /// <summary>The same channel (<c>IOgeneralIndex</c>) has more than one assignment.</summary>
    DuplicateChannel,

    /// <summary>Several different channels use the same physical high speed input or output (same <c>DestOperand</c>).</summary>
    SharedPhysicalPoint,
}
