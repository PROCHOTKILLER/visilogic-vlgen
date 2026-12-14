namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Czyste reguły sprzętowe współdzielone przez planer projektu i weryfikator: zgodność modeli, typy operandów, konflikty punktów fizycznych.</summary>
/// <remarks>
/// [ARCHITEKTURA I ADR]
/// Planer (zapis) i weryfikator (odczyt gotowego pliku) muszą orzekać o sprzęcie tak samo, więc reguły leżą w jednym miejscu
/// i nie zależą ani od bazy, ani od planera. Funkcje przyjmują dane jako argumenty, dzięki czemu testuje się je bez Jet.
/// </remarks>
public static class HardwareRules
{
    /// <summary>Typ operandu MI, domyślny dla slotu bez sekcji w pliku ini.</summary>
    public const int DefaultOperandType = 3;

    /// <summary>Typy dozwolone dla slotu bez sekcji w pliku ini: MI (3), ML (5) i MDW (16).</summary>
    /// <remarks>
    /// [OSTRZEŻENIA I KONSEKWENCJE]
    /// Slot operandu bez sekcji w pliku ini (np. AO w RA22 przy OperandsCount = 1) dostaje typ MI i dozwolone MI, ML i MDW.
    /// </remarks>
    public static IReadOnlyList<int> DefaultEnableTypes { get; } = [3, 5, 16];

    /// <summary>Prawda, gdy model docelowy figuruje wśród elementów zgodnych z jednostką (bez rozróżniania wielkości liter).</summary>
    public static bool IsCompatible(HardwareCatalog catalog, HardwareElement unit, HardwareElement target) =>
        catalog.CompatibleWith(unit).Any(e => string.Equals(e.ElementModel, target.ElementModel, StringComparison.OrdinalIgnoreCase));

    /// <summary>Kierunek fizycznego punktu kanału; null dla kanałów bez konfliktującego punktu fizycznego (analogowe, temperatura, tensometr).</summary>
    public static HardwareIoDirection? PhysicalDirection(HardwareIoKind kind) => kind switch
    {
        HardwareIoKind.HighSpeedInput or HardwareIoKind.CounterReload => HardwareIoDirection.Input,
        HardwareIoKind.Pwm or HardwareIoKind.FastOutput => HardwareIoDirection.Output,
        _ => null,
    };

    /// <summary>Polska nazwa kierunku do komunikatów: „wejście” albo „wyjście”.</summary>
    public static string DirectionName(HardwareIoDirection direction) =>
        direction == HardwareIoDirection.Input ? "wejście" : "wyjście";

    /// <summary>Typy operandów dozwolone w slocie <paramref name="k"/> (numeracja od 1) kanału; slot spoza ini dostaje <see cref="DefaultEnableTypes"/>.</summary>
    public static IReadOnlyList<int> EnableTypes(HardwareMemoryLinkedIo channel, int k) =>
        channel.Operands.FirstOrDefault(o => o.Index == k)?.EnableTypes ?? DefaultEnableTypes;

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Build All w VisiLogic odrzuca dwa kanały Memory Linked na jednym fizycznym szybkim wejściu lub wyjściu
    // ("duplicate definition for high speed input"). Fizyczny punkt wskazuje DestOperand kanału (>= 0) w pliku ini;
    // w katalogu VisiLogic 9.09 tylko kanały GeneralType 5 i 7 (wejścia) oraz 8 i 11 (wyjścia) mają DestOperand >= 0.
    // Elementy, dla których katalog nie zna modelu (zwraca null), są pomijane w całości: bez ini nie ma czym ocenić kanałów.
    /// <summary>Wyszukuje zdublowane kanały i kanały dzielące punkt fizyczny; kolejność wyniku: element, potem duplikaty kanałów, potem punkty fizyczne.</summary>
    /// <param name="assignments">Przypisania Memory Linked (IoId nieujemne) wszystkich elementów; powtórzenia identycznych rekordów są ignorowane.</param>
    /// <param name="catalogForElement">Zwraca opis katalogowy elementu o danym <c>ElementID</c> albo null, gdy model jest nieznany.</param>
    public static IReadOnlyList<HardwareIoConflict> FindIoConflicts(
        IEnumerable<HardwareAssignment> assignments,
        Func<int, HardwareElement?> catalogForElement)
    {
        ArgumentNullException.ThrowIfNull(assignments);
        ArgumentNullException.ThrowIfNull(catalogForElement);

        var conflicts = new List<HardwareIoConflict>();
        foreach (var element in assignments.Distinct().GroupBy(a => a.ElementId))
        {
            if (catalogForElement(element.Key) is not { } catalog)
            {
                continue;
            }

            foreach (var channel in element.GroupBy(a => a.IoGeneralIndex).Where(g => g.Count() > 1))
            {
                conflicts.Add(new HardwareIoConflict(
                    element.Key,
                    HardwareIoConflictKind.DuplicateChannel,
                    channel.Key,
                    null,
                    -1,
                    [],
                    channel.Count(),
                    channel.Any(a => a.IsNew)));
            }

            var physical = element
                .Select(a => (Assignment: a, Channel: catalog.MemoryLinkedIos.FirstOrDefault(m => m.IoGeneralIndex == a.IoGeneralIndex)))
                .Where(x => x.Channel is { DestOperand: >= 0 } && PhysicalDirection(x.Channel.Kind) is not null)
                .GroupBy(x => (Direction: PhysicalDirection(x.Channel!.Kind)!.Value, DestOperand: x.Channel!.DestOperand))
                .Where(g => g.Select(x => x.Assignment.IoGeneralIndex).Distinct().Count() > 1);

            foreach (var point in physical)
            {
                var channels = point
                    .Select(x => x.Channel!)
                    .DistinctBy(c => c.IoGeneralIndex)
                    .OrderBy(c => c.IoGeneralIndex)
                    .ToList();
                conflicts.Add(new HardwareIoConflict(
                    element.Key,
                    HardwareIoConflictKind.SharedPhysicalPoint,
                    -1,
                    point.Key.Direction,
                    point.Key.DestOperand,
                    channels,
                    point.Count(),
                    point.Any(x => x.Assignment.IsNew)));
            }
        }

        return conflicts;
    }
}
