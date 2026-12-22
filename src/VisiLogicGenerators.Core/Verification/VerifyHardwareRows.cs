namespace VisiLogicGenerators.Core.Verification;

/// <summary>A <c>HW_Elements</c> row: unit (GeneralType 1), I/O configuration (2), expansion module (3) or integrated element (5, 7).</summary>
public sealed record VerifyHwElementRow(int ElementId, int GeneralType, string Model, int RailIndex, int Position);

/// <summary>A <c>HW_Elements_Operands</c> row: IoId = -1 means simple I/O, IoId >= 0 a Memory Linked IO assignment (successive rows are operand slots).</summary>
public sealed record VerifyHwOperandRow(
    int ElementId,
    int IoId,
    int IoGeneralType,
    int IoType,
    int IoGeneralIndex,
    int OperandIndex,
    int OprndType,
    int OprndAddr,
    int FilterType,
    int Units);
