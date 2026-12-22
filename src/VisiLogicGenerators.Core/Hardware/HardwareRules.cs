namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Pure hardware rules shared by the project planner and the verifier: model compatibility, operand types, physical point conflicts.</summary>
/// <remarks>
/// [ARCHITECTURE AND ADR]
/// The planner (write) and the verifier (reading a finished file) must judge the hardware identically, so the rules live in one place
/// and depend neither on the database nor on the planner. The functions take data as arguments, so they are tested without Jet.
/// </remarks>
public static class HardwareRules
{
    /// <summary>Operand type MI, the default for a slot without a section in the ini file.</summary>
    public const int DefaultOperandType = 3;

    /// <summary>Types allowed for a slot without a section in the ini file: MI (3), ML (5) and MDW (16).</summary>
    /// <remarks>
    /// [WARNINGS AND CONSEQUENCES]
    /// An operand slot without a section in the ini file (e.g. AO in RA22 with OperandsCount = 1) gets type MI and allows MI, ML and MDW.
    /// </remarks>
    public static IReadOnlyList<int> DefaultEnableTypes { get; } = [3, 5, 16];

    /// <summary>True when the target model is among the elements compatible with the unit (letter case ignored).</summary>
    public static bool IsCompatible(HardwareCatalog catalog, HardwareElement unit, HardwareElement target) =>
        catalog.CompatibleWith(unit).Any(e => string.Equals(e.ElementModel, target.ElementModel, StringComparison.OrdinalIgnoreCase));

    /// <summary>Direction of the channel physical point; null for channels without a conflicting physical point (analog, temperature, load cell).</summary>
    public static HardwareIoDirection? PhysicalDirection(HardwareIoKind kind) => kind switch
    {
        HardwareIoKind.HighSpeedInput or HardwareIoKind.CounterReload => HardwareIoDirection.Input,
        HardwareIoKind.Pwm or HardwareIoKind.FastOutput => HardwareIoDirection.Output,
        _ => null,
    };

    // [TODO]
    // The returned Polish words are embedded in planner and verifier messages that are not localized yet;
    // move them to CoreText together with those messages.
    /// <summary>Polish direction name for messages (input or output).</summary>
    public static string DirectionName(HardwareIoDirection direction) =>
        direction == HardwareIoDirection.Input ? "wejście" : "wyjście";

    /// <summary>Operand types allowed in channel slot <paramref name="k"/> (numbered from 1); a slot absent from ini gets <see cref="DefaultEnableTypes"/>.</summary>
    public static IReadOnlyList<int> EnableTypes(HardwareMemoryLinkedIo channel, int k) =>
        channel.Operands.FirstOrDefault(o => o.Index == k)?.EnableTypes ?? DefaultEnableTypes;

    // [ERROR HANDLING AND EDGE CASES]
    // VisiLogic Build All rejects two Memory Linked channels on one physical high speed input or output
    // ("duplicate definition for high speed input"). The physical point is given by the channel DestOperand (>= 0) in the ini file;
    // in the VisiLogic 9.09 catalog only channels of GeneralType 5 and 7 (inputs) and 8 and 11 (outputs) have DestOperand >= 0.
    // Elements whose model the catalog does not know (returns null) are skipped entirely: without ini the channels cannot be judged.
    /// <summary>Finds duplicated channels and channels sharing a physical point; result order: element, then duplicated channels, then physical points.</summary>
    /// <param name="assignments">Memory Linked assignments (non-negative IoId) of all elements; repeated identical records are ignored.</param>
    /// <param name="catalogForElement">Returns the catalog description of the element with the given <c>ElementID</c>, or null when the model is unknown.</param>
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
