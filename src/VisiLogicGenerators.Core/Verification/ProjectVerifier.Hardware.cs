using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Verification;

// [ARCHITECTURE AND ADR]
// The hardware checks (PRJ127-PRJ132) work on the snapshot and an optional ini catalog. Rules shared with the planner
// (model compatibility, operand types, physical point conflicts) come from HardwareRules, so planning and verification do not diverge.
// Checks that need no catalog (element layout, I/O used without hardware, shared operand) always run; the rest require the catalog
// and without it are reported explicitly as PRJ132, so that a result with no errors does not suggest that the channels were checked.
public static partial class ProjectVerifier
{
    private const int HwUnitType = 1;
    private const int HwIoConfigurationType = 2;
    private const int HwModuleType = 3;
    private const int HwModuleRail = 1;
    private const int HwMainRail = -1;
    private const int HwMinPosition = 1;
    private const int HwMaxPosition = 8;
    private const int HwSimpleIoId = -1;
    private const int HwInputOperandType = 9;
    private const int HwOutputOperandType = 10;

    private static void CheckHardware(ProjectVerifySnapshot snapshot, ProjectVerifyOptions options, VerificationReport report)
    {
        if (!snapshot.HasHardware)
        {
            return;
        }

        // [ERROR HANDLING AND EDGE CASES]
        // A catalog with error HWC001 (catalog missing) knows no model, so it is treated like a missing catalog.
        var catalog = options.Hardware is { } loaded && !loaded.Problems.Any(p => p.Code == HardwareIssueCodes.CatalogMissing) ? loaded : null;
        var elementsById = new Dictionary<int, VerifyHwElementRow>();
        foreach (var hwElement in snapshot.HwElements)
        {
            elementsById.TryAdd(hwElement.ElementId, hwElement);
        }

        HardwareElement? CatalogFor(int elementId) =>
            catalog is not null && elementsById.TryGetValue(elementId, out var row) ? catalog.Find(row.Model) : null;

        CheckHardwareLayout(snapshot, elementsById, catalog, CatalogFor, report);

        IReadOnlyList<HardwareIoConflict> conflicts = [];
        if (catalog is not null)
        {
            conflicts = CheckHardwareConflicts(snapshot, elementsById, CatalogFor, report);
            CheckHardwareChannels(snapshot, elementsById, CatalogFor, report);
        }

        CheckHardwareOperandShared(snapshot, conflicts, report);
        CheckIoWithoutHardware(snapshot, report);
        ReportHardwareUnchecked(snapshot, options.Hardware, catalog, elementsById, report);
    }

    // [ALGORITHM AND MATH]
    // Layout: exactly one unit (GT1), at most one I/O configuration (GT2), modules (GT3) on rail 1 in positions 1..8,
    // each position occupied at most once, and operand rows point to existing elements. Integrated units and UMI
    // (GT5, GT7) and rails other than 1 are not subject to the position check.
    private static void CheckHardwareLayout(
        ProjectVerifySnapshot snapshot,
        Dictionary<int, VerifyHwElementRow> elementsById,
        HardwareCatalog? catalog,
        Func<int, HardwareElement?> catalogFor,
        VerificationReport report)
    {
        var elements = snapshot.HwElements;
        if (elements.Count > 0)
        {
            // [WARNINGS AND CONSEQUENCES]
            // Remote I/O adapters (EX-RC1, EXF-RC15) also have GeneralType 1, and the way they are stored in a project is not yet
            // confirmed by a REF file; therefore the unit and I/O configuration counters include only main rows (RailIndex -1, ElementPosition -1).
            var units = elements.Where(e => e.GeneralType == HwUnitType && IsMainRow(e)).ToList();
            var configurations = elements.Where(e => e.GeneralType == HwIoConfigurationType && IsMainRow(e)).ToList();
            var modules = elements.Where(e => e.GeneralType == HwModuleType).ToList();

            if (units.Count != 1)
            {
                report.Error(
                    ProjectIssueCodes.VerifyHardwareLayout,
                    Msg.Format(CoreText.Verification_HwUnitCount, units.Count),
                    "HW_Elements");
            }

            if (configurations.Count > 1)
            {
                report.Error(
                    ProjectIssueCodes.VerifyHardwareLayout,
                    Msg.Format(CoreText.Verification_HwConfigurationCount, configurations.Count),
                    "HW_Elements");
            }

            var onRail = modules.Where(m => m.RailIndex == HwModuleRail).ToList();
            Report(
                report,
                ProjectIssueCodes.VerifyHardwareLayout,
                CoreText.Verification_HwModulePositionRange,
                onRail.Where(m => m.Position < HwMinPosition || m.Position > HwMaxPosition).Select(m => m.ElementId).ToList());
            Report(
                report,
                ProjectIssueCodes.VerifyHardwareLayout,
                CoreText.Verification_HwModuleSamePosition,
                onRail.GroupBy(m => m.Position).Where(g => g.Count() > 1).SelectMany(g => g.Select(m => m.ElementId)).ToList());

            if (catalog is not null)
            {
                CheckHardwareCatalogLayout(catalog, units, configurations, modules, catalogFor, report);
            }
        }

        Report(
            report,
            ProjectIssueCodes.VerifyHardwareLayout,
            CoreText.Verification_HwOperandsUnknownElement,
            snapshot.HwOperands.Select(o => o.ElementId).Distinct().Where(id => !elementsById.ContainsKey(id)).OrderBy(id => id).ToList());
    }

    private static void CheckHardwareCatalogLayout(
        HardwareCatalog catalog,
        List<VerifyHwElementRow> units,
        List<VerifyHwElementRow> configurations,
        List<VerifyHwElementRow> modules,
        Func<int, HardwareElement?> catalogFor,
        VerificationReport report)
    {
        // [WARNINGS AND CONSEQUENCES]
        // A module with InternalAdapter = 1 is a built-in adapter and cannot coexist with other expansion modules.
        // Compatibility with the unit is a catalog heuristic (panel family, expansion port), so a mismatch is only a warning.
        if (modules.Count > 1)
        {
            Report(
                report,
                ProjectIssueCodes.VerifyHardwareLayout,
                CoreText.Verification_HwInternalAdapter,
                modules.Where(m => catalogFor(m.ElementId) is { InternalAdapter: 1 }).Select(m => m.ElementId).ToList());
        }

        if (units.Count != 1 || catalogFor(units[0].ElementId) is not { } unit)
        {
            return;
        }

        var incompatible = new List<int>();
        foreach (var row in configurations.Concat(modules))
        {
            if (catalogFor(row.ElementId) is { } target && !HardwareRules.IsCompatible(catalog, unit, target))
            {
                incompatible.Add(row.ElementId);
            }
        }

        if (incompatible.Count > 0)
        {
            report.Warning(
                ProjectIssueCodes.VerifyHardwareLayout,
                Msg.Format(CoreText.Verification_HwIncompatible, unit.ElementModel, FormatIdList(incompatible)));
        }
    }

    private static List<HardwareIoConflict> CheckHardwareConflicts(
        ProjectVerifySnapshot snapshot,
        Dictionary<int, VerifyHwElementRow> elementsById,
        Func<int, HardwareElement?> catalogFor,
        VerificationReport report)
    {
        var assignments = snapshot.HwOperands
            .Where(o => o.IoId > HwSimpleIoId)
            .Select(o => new HardwareAssignment(o.ElementId, o.IoId, o.IoGeneralIndex, false));
        var conflicts = HardwareRules.FindIoConflicts(assignments, catalogFor).ToList();
        foreach (var conflict in conflicts)
        {
            var model = elementsById.TryGetValue(conflict.ElementId, out var row) ? row.Model : string.Empty;
            var owner = Msg.Format(CoreText.Hardware_OwnerElement, model, conflict.ElementId);
            var location = string.Create(CultureInfo.InvariantCulture, $"HW_Elements_Operands ElementID {conflict.ElementId}");
            if (conflict.Kind == HardwareIoConflictKind.DuplicateChannel)
            {
                report.Error(
                    ProjectIssueCodes.VerifyHardwareIoConflict,
                    Msg.Format(CoreText.Verification_HwDuplicateChannel, conflict.IoGeneralIndex, owner, conflict.AssignmentCount),
                    location);
                continue;
            }

            var channels = conflict.Channels.Select(c => Msg.Format(CoreText.Hardware_ChannelWithKind, c.IoGeneralIndex, c.Kind));
            report.Error(
                ProjectIssueCodes.VerifyHardwareIoConflict,
                Msg.Format(
                    CoreText.Hardware_HighSpeedConflict,
                    HardwareRules.DirectionName(conflict.Direction!.Value),
                    conflict.DestOperand,
                    owner,
                    string.Join(", ", channels)),
                location);
        }

        return conflicts;
    }

    // [ALGORITHM AND MATH]
    // One finding per assignment (ElementID, IOID); order of checks: channel exists in the ini, mode (IOType) among the channel options,
    // number of rows equals OperandsCount, type of operand k among the slot EnableTypes or equal to the slot OperandType.
    private static void CheckHardwareChannels(
        ProjectVerifySnapshot snapshot,
        Dictionary<int, VerifyHwElementRow> elementsById,
        Func<int, HardwareElement?> catalogFor,
        VerificationReport report)
    {
        var groups = snapshot.HwOperands
            .Where(o => o.IoId > HwSimpleIoId)
            .GroupBy(o => (o.ElementId, o.IoId))
            .OrderBy(g => g.Key.ElementId)
            .ThenBy(g => g.Key.IoId);
        foreach (var group in groups)
        {
            if (catalogFor(group.Key.ElementId) is not { } element)
            {
                continue;
            }

            var problem = DescribeChannelProblem(element, group.ToList());
            if (problem is null)
            {
                continue;
            }

            var model = elementsById.TryGetValue(group.Key.ElementId, out var row) ? row.Model : element.ElementModel;
            report.Error(
                ProjectIssueCodes.VerifyHardwareChannelInvalid,
                Msg.Format(CoreText.Verification_HwAssignmentProblem, group.Key.IoId, model, group.Key.ElementId, problem),
                string.Create(CultureInfo.InvariantCulture, $"HW_Elements_Operands ElementID {group.Key.ElementId}, IOID {group.Key.IoId}"));
        }
    }

    private static string? DescribeChannelProblem(HardwareElement element, List<VerifyHwOperandRow> rows)
    {
        var first = rows[0];
        var channel = element.MemoryLinkedIos.FirstOrDefault(m => m.IoGeneralIndex == first.IoGeneralIndex);
        if (channel is null)
        {
            return Msg.Format(CoreText.Verification_HwChannelNotInIni, first.IoGeneralIndex, element.SourceFile);
        }

        if (channel.AvailableOptions.Count > 0 && !channel.AvailableOptions.Contains(first.IoType))
        {
            return Msg.Format(
                CoreText.Verification_HwModeNotAllowed,
                first.IoType,
                channel.IoGeneralIndex,
                string.Join(", ", channel.AvailableOptions));
        }

        if (rows.Count != channel.OperandsCount)
        {
            return Msg.Format(CoreText.Verification_HwOperandCount, channel.IoGeneralIndex, channel.OperandsCount, rows.Count);
        }

        foreach (var row in rows.OrderBy(r => r.OperandIndex))
        {
            var slot = channel.Operands.FirstOrDefault(o => o.Index == row.OperandIndex);
            var slotType = slot?.OperandType ?? HardwareRules.DefaultOperandType;
            var allowed = HardwareRules.EnableTypes(channel, row.OperandIndex);
            if (!allowed.Contains(row.OprndType) && row.OprndType != slotType)
            {
                return Msg.Format(
                    CoreText.Verification_HwOperandTypeNotAllowed,
                    row.OperandIndex,
                    row.OprndType,
                    channel.IoGeneralIndex,
                    string.Join(", ", allowed));
            }
        }

        return null;
    }

    // [ERROR HANDLING AND EDGE CASES]
    // A pair of assignments already described by PRJ127 (same element and same physical point or same channel) is not reported a second time.
    private static void CheckHardwareOperandShared(ProjectVerifySnapshot snapshot, IReadOnlyList<HardwareIoConflict> conflicts, VerificationReport report)
    {
        var channelOf = new Dictionary<(int ElementId, int IoId), int>();
        foreach (var row in snapshot.HwOperands.Where(o => o.IoId > HwSimpleIoId))
        {
            channelOf.TryAdd((row.ElementId, row.IoId), row.IoGeneralIndex);
        }

        var shared = new List<(int Type, int Address)>();
        foreach (var group in snapshot.HwOperands.Where(o => o.IoId > HwSimpleIoId).GroupBy(o => (Type: o.OprndType, Address: o.OprndAddr)))
        {
            var owners = group.Select(o => (o.ElementId, o.IoId)).Distinct().ToList();
            if (HasUnexplainedPair(owners, channelOf, conflicts))
            {
                shared.Add(group.Key);
            }
        }

        if (shared.Count == 0)
        {
            return;
        }

        var sample = string.Join(", ", shared.OrderBy(s => s.Type).ThenBy(s => s.Address).Take(MaxListedIds).Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Type}:{s.Address}")));
        report.Warning(
            ProjectIssueCodes.VerifyHardwareOperandShared,
            Msg.Format(CoreText.Verification_HwOperandShared, shared.Count, sample));
    }

    private static bool HasUnexplainedPair(
        List<(int ElementId, int IoId)> owners,
        Dictionary<(int ElementId, int IoId), int> channelOf,
        IReadOnlyList<HardwareIoConflict> conflicts)
    {
        for (var i = 0; i < owners.Count; i++)
        {
            for (var j = i + 1; j < owners.Count; j++)
            {
                var a = owners[i];
                var b = owners[j];
                if (a.ElementId != b.ElementId || !ExplainedByConflict(conflicts, a.ElementId, channelOf[a], channelOf[b]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool ExplainedByConflict(IReadOnlyList<HardwareIoConflict> conflicts, int elementId, int firstChannel, int secondChannel) =>
        conflicts.Any(c => c.ElementId == elementId && ConflictCovers(c, firstChannel) && ConflictCovers(c, secondChannel));

    private static bool ConflictCovers(HardwareIoConflict conflict, int ioGeneralIndex) =>
        conflict.Kind == HardwareIoConflictKind.DuplicateChannel
            ? conflict.IoGeneralIndex == ioGeneralIndex
            : conflict.Channels.Any(c => c.IoGeneralIndex == ioGeneralIndex);

    private static void CheckIoWithoutHardware(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var defined = new HashSet<(int Type, int Address)>(
            snapshot.HwOperands
                .Where(o => o.IoId == HwSimpleIoId && IsPhysicalIoType(o.OprndType))
                .Select(o => (Type: o.OprndType, Address: o.OprndAddr)));

        var used = new HashSet<(int Type, int Address)>();
        foreach (var binding in snapshot.Bindings.Where(b => IsPhysicalIoType(b.Type)))
        {
            used.Add((binding.Type, binding.Address));
        }

        foreach (var operand in snapshot.HmiOperands.Concat(snapshot.HmiElementVariables).Where(o => IsPhysicalIoType(o.Type)))
        {
            used.Add((operand.Type, operand.Address));
        }

        var missing = used.Where(u => !defined.Contains(u)).OrderBy(u => u.Type).ThenBy(u => u.Address).ToList();
        if (missing.Count == 0)
        {
            return;
        }

        var sample = string.Join(
            ", ",
            missing.Take(MaxListedIds).Select(m => string.Create(CultureInfo.InvariantCulture, $"{(m.Type == HwInputOperandType ? 'I' : 'O')} {m.Address}")));
        var suffix = missing.Count > MaxListedIds ? Msg.Format(CoreText.Verification_MoreSuffix, missing.Count - MaxListedIds) : string.Empty;
        report.Warning(
            ProjectIssueCodes.VerifyIoWithoutHardware,
            Msg.Format(CoreText.Verification_IoWithoutHardware, missing.Count, sample, suffix));
    }

    private static bool IsPhysicalIoType(int type) => type is HwInputOperandType or HwOutputOperandType;

    private static bool IsMainRow(VerifyHwElementRow row) => row.RailIndex == HwMainRail && row.Position == HwMainRail;

    // [INTENT AND RATIONALE]
    // One finding per cause, so that the report reader knows which checks were not performed and why.
    private static void ReportHardwareUnchecked(
        ProjectVerifySnapshot snapshot,
        HardwareCatalog? requested,
        HardwareCatalog? usable,
        Dictionary<int, VerifyHwElementRow> elementsById,
        VerificationReport report)
    {
        if (snapshot.HwElements.Count == 0 && snapshot.HwOperands.Count == 0)
        {
            return;
        }

        if (requested is null)
        {
            report.Info(ProjectIssueCodes.VerifyHardwareUnchecked, CoreText.Verification_HwSkippedNoCatalog);
            return;
        }

        if (usable is null)
        {
            report.Info(ProjectIssueCodes.VerifyHardwareUnchecked, Msg.Format(CoreText.Verification_HwSkippedCatalogNotLoaded, HardwareIssueCodes.CatalogMissing));
            return;
        }

        var unknown = elementsById.Values
            .Select(e => e.Model)
            .Where(m => usable.Find(m) is null)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (unknown.Count == 0)
        {
            return;
        }

        var sample = string.Join(", ", unknown.Take(MaxListedIds).Select(m => $"'{m}'"));
        var suffix = unknown.Count > MaxListedIds ? Msg.Format(CoreText.Verification_MoreSuffix, unknown.Count - MaxListedIds) : string.Empty;
        report.Info(
            ProjectIssueCodes.VerifyHardwareUnchecked,
            Msg.Format(CoreText.Verification_HwSkippedUnknownModels, unknown.Count, sample, suffix));
    }

    private static string FormatIdList(List<int> ids)
    {
        var sample = string.Join(", ", ids.Take(MaxListedIds).Select(i => i.ToString(CultureInfo.InvariantCulture)));
        var suffix = ids.Count > MaxListedIds ? Msg.Format(CoreText.Verification_MoreSuffix, ids.Count - MaxListedIds) : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"{ids.Count} (ID: {sample}{suffix})");
    }

    private static List<VerifyHwElementRow> ReadHwElements(OleDbConnection connection) =>
        ProjectDb.Query(
            connection,
            "SELECT ElementID, GeneralType, ElementModel, RailIndex, ElementPosition FROM HW_Elements ORDER BY ElementID",
            r => new VerifyHwElementRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToText(r[2]), ProjectDb.ToInt(r[3]), ProjectDb.ToInt(r[4])));

    private static List<VerifyHwOperandRow> ReadHwOperands(OleDbConnection connection) =>
        ProjectDb.Query(
            connection,
            "SELECT ElementID, IOID, IOGeneralType, IOType, IOgeneralIndex, OperandIndex, HW_Elmnt_Oprnd_Type, HW_Elmnt_Oprnd_Adrs, FilterType, Units " +
            "FROM HW_Elements_Operands ORDER BY ElementID, IOID, OperandIndex",
            r => new VerifyHwOperandRow(
                ProjectDb.ToInt(r[0]),
                ProjectDb.ToInt(r[1]),
                ProjectDb.ToInt(r[2]),
                ProjectDb.ToInt(r[3]),
                ProjectDb.ToInt(r[4]),
                ProjectDb.ToInt(r[5]),
                ProjectDb.ToInt(r[6]),
                ProjectDb.ToInt(r[7]),
                ProjectDb.ToInt(r[8]),
                ProjectDb.ToInt(r[9])));

    // [INTENT AND RATIONALE]
    // The variable of an HMI element (e.g. a lamp bound to an input) is stored in HMI_Elements.VarOprndType/VarOprndAddr, not in HMI_Operands;
    // without it PRJ128 would miss part of the I/O usage. The columns are optional in older schemas.
    private static List<VerifyHmiOperandRow> ReadHmiElementVariables(OleDbConnection connection, ProjectSchemaProfile profile)
    {
        if (!profile.HasColumn("HMI_Elements", "ID") || !profile.HasColumn("HMI_Elements", "VarOprndType") || !profile.HasColumn("HMI_Elements", "VarOprndAddr"))
        {
            return [];
        }

        return ProjectDb.Query(
            connection,
            "SELECT ID, VarOprndType, VarOprndAddr FROM HMI_Elements WHERE VarOprndType IN (9, 10)",
            r => new VerifyHmiOperandRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToInt(r[2])));
    }
}
