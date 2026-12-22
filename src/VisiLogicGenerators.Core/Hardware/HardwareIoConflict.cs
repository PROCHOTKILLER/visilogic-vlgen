namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Memory Linked IO assignment conflict detected by <see cref="HardwareRules.FindIoConflicts"/>.</summary>
/// <param name="ElementId">Hardware element that contains the conflict.</param>
/// <param name="Kind">Conflict kind.</param>
/// <param name="IoGeneralIndex">Channel number for <see cref="HardwareIoConflictKind.DuplicateChannel"/>; -1 for a physical point.</param>
/// <param name="Direction">Direction of the physical point; null for a duplicated channel.</param>
/// <param name="DestOperand">Physical point number (<c>DestOperand</c> from ini); -1 for a duplicated channel.</param>
/// <param name="Channels">Channels sharing the physical point, without repetitions, ascending by number; empty for a duplicated channel.</param>
/// <param name="AssignmentCount">Number of assignments of the duplicated channel; for a physical point the number of assignments on the point.</param>
/// <param name="TouchesNew">True when an assignment marked as new takes part in the conflict.</param>
public sealed record HardwareIoConflict(
    int ElementId,
    HardwareIoConflictKind Kind,
    int IoGeneralIndex,
    HardwareIoDirection? Direction,
    int DestOperand,
    IReadOnlyList<HardwareMemoryLinkedIo> Channels,
    int AssignmentCount,
    bool TouchesNew);
