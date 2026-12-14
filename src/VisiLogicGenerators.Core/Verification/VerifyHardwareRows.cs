namespace VisiLogicGenerators.Core.Verification;

/// <summary>Wiersz <c>HW_Elements</c>: jednostka (GeneralType 1), konfiguracja I/O (2), moduł rozszerzeń (3) albo element zintegrowany (5, 7).</summary>
public sealed record VerifyHwElementRow(int ElementId, int GeneralType, string Model, int RailIndex, int Position);

/// <summary>Wiersz <c>HW_Elements_Operands</c>: IoId = -1 oznacza proste I/O, IoId >= 0 przypisanie Memory Linked IO (kolejne wiersze to sloty operandów).</summary>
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
