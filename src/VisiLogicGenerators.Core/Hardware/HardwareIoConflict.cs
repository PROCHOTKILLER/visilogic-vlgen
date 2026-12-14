namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Konflikt przypisań Memory Linked IO wykryty przez <see cref="HardwareRules.FindIoConflicts"/>.</summary>
/// <param name="ElementId">Element sprzętowy, w którym leży konflikt.</param>
/// <param name="Kind">Rodzaj konfliktu.</param>
/// <param name="IoGeneralIndex">Numer kanału dla <see cref="HardwareIoConflictKind.DuplicateChannel"/>; dla punktu fizycznego -1.</param>
/// <param name="Direction">Kierunek punktu fizycznego; null dla zdublowanego kanału.</param>
/// <param name="DestOperand">Numer punktu fizycznego (<c>DestOperand</c> z ini); dla zdublowanego kanału -1.</param>
/// <param name="Channels">Kanały dzielące punkt fizyczny, bez powtórzeń, rosnąco po numerze; pusta dla zdublowanego kanału.</param>
/// <param name="AssignmentCount">Liczba przypisań zdublowanego kanału; dla punktu fizycznego liczba przypisań na punkcie.</param>
/// <param name="TouchesNew">Prawda, gdy w konflikcie bierze udział przypisanie oznaczone jako nowe.</param>
public sealed record HardwareIoConflict(
    int ElementId,
    HardwareIoConflictKind Kind,
    int IoGeneralIndex,
    HardwareIoDirection? Direction,
    int DestOperand,
    IReadOnlyList<HardwareMemoryLinkedIo> Channels,
    int AssignmentCount,
    bool TouchesNew);
