using System.Globalization;
using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Projects;

// [ARCHITECTURE AND ADR]
// Planning of the hardware section: I/O configuration (GT2) -> expansion modules (GT3) -> Memory Linked IO assignments.
// The planner works on a working model (current configuration and modules) and describes the result as lists of removals and insertions
// (PlannedHardware) that ProjectWriter executes in one transaction. The hardware catalog comes from ProjectPlanOptions.Hardware.
public static partial class ProjectPlanner
{
    private const int HardwareUnitType = 1;
    private const int HardwareIoConfigurationType = 2;
    private const int HardwareModuleType = 3;
    private const int HardwareMaxPosition = 8;
    private const int HardwareModuleAddressStep = 16;
    private const int HardwareModuleRail = 1;
    private const int HardwareConfigurationRail = -1;
    private const int HardwareConfigurationPosition = -1;
    private const int HardwareSimpleIoId = -1;
    private const int HardwareSimpleInputKind = 1;
    private const int HardwareSimpleOutputKind = 2;
    private const int HardwareInputOperandType = 9;
    private const int HardwareOutputOperandType = 10;
    private const int HardwareFilterGeneralType = 3;
    private const int HardwareDefaultOperandType = HardwareRules.DefaultOperandType;

    private sealed record HwSlot(int ElementId, string Model, int Position, HardwareElement? Catalog, bool IsNew);

    private sealed partial class Builder
    {
        private readonly Dictionary<int, HwSlot> _hwModules = [];
        private readonly List<PlannedHwOperandRemoval> _hwRemovedRows = [];
        private readonly List<int> _hwRemovedElements = [];
        private readonly List<PlannedHwElement> _hwInsertedElements = [];
        private readonly List<PlannedHwOperandRow> _hwInsertedRows = [];

        private HwSlot? _hwConfig;
        private PlannedHardware? _hwPlan;
        private bool _hwActive;
        private bool _hwIoConfigurationChanged;
        private int _hwNextElement;
        private int _hwNextIoId;
        private int _hwModulesAdded;
        private int _hwModulesRemoved;
        private int _hwAssignmentsSet;
        private int _hwAssignmentsRemoved;

        private void PlanHardware()
        {
            var section = _manifest.Hardware;
            if (section is null)
            {
                return;
            }

            if (_options.Hardware is not { } catalog)
            {
                Error(ProjectIssueCodes.HardwareModelUnknown, ProjectText.Hardware_CatalogNotLoaded, "hardware");
                return;
            }

            var unitRow = _snapshot.HwElements.FirstOrDefault(e => e.GeneralType == HardwareUnitType);
            var configRow = _snapshot.HwElements.FirstOrDefault(e => e.GeneralType == HardwareIoConfigurationType);
            if (unitRow is null)
            {
                Error(
                    ProjectIssueCodes.HardwareBaseMissing,
                    ProjectText.Hardware_NoUnit,
                    "hardware");
                return;
            }

            var unit = catalog.Find(unitRow.Model);
            if (unit is null)
            {
                Error(ProjectIssueCodes.HardwareModelUnknown, Msg.Format(ProjectText.Hardware_UnitNotInCatalog, unitRow.Model), "hardware");
                return;
            }

            _hwActive = true;
            _hwNextElement = _snapshot.HwElements.Max(e => e.ElementId) + 1;

            // [ALGORITHM AND MATH]
            // IOID is a counter shared by the project: a new channel gets MAX(IOID)+1, and a project without rows starts from 0.
            // Simple I/O have IOID -1, so the maximum over all rows gives 0 also with simple I/O only.
            _hwNextIoId = (_snapshot.HwOperands.Count == 0 ? HardwareSimpleIoId : _snapshot.HwOperands.Max(r => r.IoId)) + 1;

            // [ERROR HANDLING AND EDGE CASES]
            // A project without a snap-in (e.g. V-570) has no GeneralType 2 row: _hwConfig stays null, and the I/O configuration
            // is added by PlanIoConfiguration through the same insertion path as a replacement (REF: row Rail/Position -1, 2 bytes of BinaryData).
            _hwConfig = configRow is null
                ? null
                : new HwSlot(configRow.ElementId, configRow.Model, HardwareConfigurationPosition, catalog.Find(configRow.Model), false);
            foreach (var row in _snapshot.HwElements.Where(e => e.GeneralType == HardwareModuleType))
            {
                _hwModules.TryAdd(row.Position, new HwSlot(row.ElementId, row.Model, row.Position, catalog.Find(row.Model), false));
            }

            PlanIoConfiguration(catalog, unit, section.IoConfiguration);
            PlanModules(catalog, unit, section.Modules);
            PlanMemoryLinked(section.MemoryLinked);
        }

        private void PlanIoConfiguration(HardwareCatalog catalog, HardwareElement unit, string? model)
        {
            if (model is null)
            {
                return;
            }

            const string location = "hardware.ioConfiguration";
            var target = catalog.Find(model);
            if (target is null)
            {
                Error(ProjectIssueCodes.HardwareModelUnknown, Msg.Format(ProjectText.Hardware_ModelNotInCatalog, model), location);
                return;
            }

            if (target.Kind != HardwareElementKind.IoConfiguration)
            {
                Error(ProjectIssueCodes.HardwareModelUnknown, Msg.Format(ProjectText.Hardware_NotIoConfiguration, target.ElementModel, target.GeneralType), location);
                return;
            }

            if (!HardwareRules.IsCompatible(catalog, unit, target))
            {
                Error(ProjectIssueCodes.HardwareIncompatible, Msg.Format(ProjectText.Hardware_ConfigurationIncompatible, target.ElementModel, unit.ElementModel), location);
                return;
            }

            var current = _hwConfig;
            if (current is null)
            {
                _hwConfig = InsertHwElement(target, HardwareConfigurationRail, HardwareConfigurationPosition, 0, location);
                _hwIoConfigurationChanged = true;
                Info(ProjectIssueCodes.HardwareInfo, Msg.Format(ProjectText.Hardware_ConfigurationAdded, target.ElementModel), location);
                return;
            }

            if (string.Equals(current.Model, target.ElementModel, StringComparison.OrdinalIgnoreCase))
            {
                Info(ProjectIssueCodes.HardwareInfo, Msg.Format(ProjectText.Hardware_ConfigurationUnchanged, target.ElementModel), location);
                return;
            }

            RemoveHwElement(current, ProjectText.Hardware_ChangedConfiguration, location);
            _hwConfig = InsertHwElement(target, HardwareConfigurationRail, HardwareConfigurationPosition, 0, location);
            _hwIoConfigurationChanged = true;
        }

        private void PlanModules(HardwareCatalog catalog, HardwareElement unit, IReadOnlyList<ResolvedHardwareModule> modules)
        {
            var seen = new HashSet<int>();
            var accepted = new List<(string Location, ResolvedHardwareModule Module)>();
            for (var i = 0; i < modules.Count; i++)
            {
                var location = Msg.Format(ProjectText.Hardware_PlaceModule, i + 1);
                var module = modules[i];
                if (module.Position is < 1 or > HardwareMaxPosition)
                {
                    Error(ProjectIssueCodes.HardwarePositionInvalid, Msg.Format(ProjectText.Hardware_ModulePositionOutOfRange, module.Position, HardwareMaxPosition), location);
                }
                else if (!seen.Add(module.Position))
                {
                    Error(ProjectIssueCodes.HardwarePositionInvalid, Msg.Format(ProjectText.Hardware_PositionRepeated, module.Position), location);
                }
                else
                {
                    accepted.Add((location, module));
                }
            }

            // [INTENT AND RATIONALE]
            // Removals first, then additions and replacements: the ElementID numbering order is then predictable
            // and does not depend on the order of the manifest entries.
            foreach (var (location, module) in accepted.Where(a => a.Module.Model is null))
            {
                if (!_hwModules.Remove(module.Position, out var slot))
                {
                    Error(ProjectIssueCodes.HardwarePositionInvalid, Msg.Format(ProjectText.Hardware_PositionEmpty, module.Position), location);
                    continue;
                }

                RemoveHwElement(slot, Msg.Format(CoreText.Hardware_OwnerModule, slot.Model, module.Position), location);
                _hwModulesRemoved++;
            }

            foreach (var (location, module) in accepted.Where(a => a.Module.Model is not null))
            {
                PlanModuleInsert(catalog, unit, module, location);
            }

            var adapter = _hwModules.Values.FirstOrDefault(s => s.Catalog?.InternalAdapter == 1);
            if (accepted.Count > 0 && adapter is not null && _hwModules.Count > 1)
            {
                Error(
                    ProjectIssueCodes.HardwarePositionInvalid,
                    Msg.Format(ProjectText.Hardware_InternalAdapter, adapter.Model, adapter.Position),
                    "hardware.modules");
            }
        }

        private void PlanModuleInsert(HardwareCatalog catalog, HardwareElement unit, ResolvedHardwareModule module, string location)
        {
            var target = catalog.Find(module.Model!);
            if (target is null)
            {
                Error(ProjectIssueCodes.HardwareModelUnknown, Msg.Format(ProjectText.Hardware_ModelNotInCatalog, module.Model), location);
                return;
            }

            if (target.Kind != HardwareElementKind.ExpansionModule)
            {
                Error(ProjectIssueCodes.HardwareModelUnknown, Msg.Format(ProjectText.Hardware_NotExpansionModule, target.ElementModel, target.GeneralType), location);
                return;
            }

            if (!HardwareRules.IsCompatible(catalog, unit, target))
            {
                Error(ProjectIssueCodes.HardwareIncompatible, Msg.Format(ProjectText.Hardware_ModuleIncompatible, target.ElementModel, unit.ElementModel), location);
                return;
            }

            if (_hwModules.TryGetValue(module.Position, out var existing))
            {
                if (string.Equals(existing.Model, target.ElementModel, StringComparison.OrdinalIgnoreCase))
                {
                    Info(ProjectIssueCodes.HardwareInfo, Msg.Format(ProjectText.Hardware_ModuleUnchanged, target.ElementModel, module.Position), location);
                    return;
                }

                RemoveHwElement(existing, Msg.Format(ProjectText.Hardware_OwnerModuleReplaced, existing.Model, module.Position), location);
            }

            _hwModules[module.Position] = InsertHwElement(
                target,
                HardwareModuleRail,
                module.Position,
                HardwareModuleAddressStep * (module.Position + 1),
                location);
            _hwModulesAdded++;
        }

        // [ALGORITHM AND MATH]
        // Base address of simple I/O: the I/O configuration starts at 0, a module at position p at 16 * (p + 1); points are numbered consecutively
        // from the base (the number of inputs and outputs comes from the ini file, not from the PNP text). Each point also gets an LdrOperands row of type 9 or 10.
        private HwSlot InsertHwElement(HardwareElement model, int rail, int position, int baseAddress, string location)
        {
            var elementId = _hwNextElement++;
            _hwInsertedElements.Add(new PlannedHwElement(
                elementId,
                model.GeneralType,
                model.ElementModel,
                rail,
                position,
                model.DigitalInputsPnpStatus.Trim(),
                model.DigitalOutputsPnpStatus.Trim()));

            AddSimpleIo(elementId, model.DigitalInputsCount, HardwareSimpleInputKind, HardwareInputOperandType, baseAddress, location);
            AddSimpleIo(elementId, model.DigitalOutputsCount, HardwareSimpleOutputKind, HardwareOutputOperandType, baseAddress, location);
            return new HwSlot(elementId, model.ElementModel, position, model, true);
        }

        private void AddSimpleIo(int elementId, int count, int generalType, int operandType, int baseAddress, string location)
        {
            for (var i = 0; i < count; i++)
            {
                var address = baseAddress + i;
                CheckAddress(address, $"{OperandTypeCodes.NameOf(operandType)} {address}", location);
                _hwInsertedRows.Add(new PlannedHwOperandRow(elementId, HardwareSimpleIoId, generalType, 0, -1, -1, operandType, address, 0, 0, -1));
                Touch(operandType, address, null, null, addressingType: 1, formatView: 0, location: location);
            }
        }

        // [ERROR HANDLING AND EDGE CASES]
        // Removing or replacing an element deletes its Memory Linked assignments (VisiLogic does not move them automatically);
        // the channel list goes into the warning so that the manifest can recreate them right away in the memoryLinked section.
        private void RemoveHwElement(HwSlot slot, string what, string location)
        {
            _hwRemovedRows.Add(new PlannedHwOperandRemoval(slot.ElementId, null));
            _hwRemovedElements.Add(slot.ElementId);

            var channels = DescribeChannels(slot.ElementId);
            if (channels.Count > 0)
            {
                _hwAssignmentsRemoved += channels.Count;
                Warning(
                    ProjectIssueCodes.HardwareAssignmentsRemoved,
                    Msg.Format(ProjectText.Hardware_AssignmentsRemoved, what, channels.Count, string.Join("; ", channels)),
                    location);
            }
        }

        private List<string> DescribeChannels(int elementId)
        {
            var result = new List<string>();
            foreach (var group in _snapshot.HwOperands.Where(r => r.ElementId == elementId && r.IoId >= 0).GroupBy(r => r.IoId).OrderBy(g => g.Key))
            {
                var first = group.First();
                var mode = HardwareOptionCodes.ModeName(first.IoGeneralType, first.IoType) ?? first.IoType.ToString(CultureInfo.InvariantCulture);
                var operands = string.Join(", ", group.OrderBy(r => r.OperandIndex).Select(r => FormatHwOperand(r.OperandType, r.Address)));
                result.Add(Msg.Format(ProjectText.Hardware_ChannelDescription, first.IoGeneralIndex, mode, operands));
            }

            return result;
        }

        private static string FormatHwOperand(int type, int address) =>
            string.Create(CultureInfo.InvariantCulture, $"{OperandTypeCodes.NameOf(type) ?? type.ToString(CultureInfo.InvariantCulture)} {address}");

        private void PlanMemoryLinked(IReadOnlyList<ResolvedHardwareMemoryLinked> entries)
        {
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var location = Msg.Format(ProjectText.Hardware_PlaceMemoryLinked, i + 1);
                if (entry.Position is < 0 or > HardwareMaxPosition)
                {
                    Error(ProjectIssueCodes.HardwarePositionInvalid, Msg.Format(ProjectText.Hardware_PositionOutOfRange, entry.Position, HardwareMaxPosition), location);
                    continue;
                }

                var slot = entry.Position == 0 ? _hwConfig : _hwModules.GetValueOrDefault(entry.Position);
                if (slot is null && entry.Position == 0)
                {
                    Error(ProjectIssueCodes.HardwareChannelUnknown, ProjectText.Hardware_NoIoConfiguration, location);
                    continue;
                }

                if (slot is null)
                {
                    Error(ProjectIssueCodes.HardwareChannelUnknown, Msg.Format(ProjectText.Hardware_NoElementAtPosition, entry.Position), location);
                    continue;
                }

                if (slot.Catalog is null)
                {
                    Error(ProjectIssueCodes.HardwareModelUnknown, Msg.Format(ProjectText.Hardware_ElementChannelsUnknown, slot.Model, entry.Position), location);
                    continue;
                }

                var channel = slot.Catalog.MemoryLinkedIos.FirstOrDefault(m => m.IoGeneralIndex == entry.IoGeneralIndex);
                if (channel is null)
                {
                    Error(ProjectIssueCodes.HardwareChannelUnknown, Msg.Format(ProjectText.Hardware_NoMemoryLinkedChannel, slot.Model, entry.IoGeneralIndex), location);
                    continue;
                }

                var existing = _snapshot.HwOperands
                    .Where(r => r.ElementId == slot.ElementId && r.IoId >= 0 && r.IoGeneralIndex == channel.IoGeneralIndex)
                    .Select(r => r.IoId)
                    .Distinct()
                    .ToList();

                if (entry.Remove)
                {
                    PlanChannelRemoval(slot, channel, existing, location);
                }
                else
                {
                    PlanChannelAssignment(slot, slot.Catalog, channel, entry, existing, location);
                }
            }
        }

        private void PlanChannelRemoval(HwSlot slot, HardwareMemoryLinkedIo channel, List<int> existing, string location)
        {
            if (existing.Count == 0)
            {
                Info(ProjectIssueCodes.HardwareInfo, Msg.Format(ProjectText.Hardware_NoAssignmentToRemove, channel.IoGeneralIndex, slot.Model), location);
                return;
            }

            foreach (var ioId in existing)
            {
                _hwRemovedRows.Add(new PlannedHwOperandRemoval(slot.ElementId, ioId));
                _hwAssignmentsRemoved++;
            }
        }

        private void PlanChannelAssignment(
            HwSlot slot,
            HardwareElement element,
            HardwareMemoryLinkedIo channel,
            ResolvedHardwareMemoryLinked entry,
            List<int> existing,
            string location)
        {
            var before = _issues.Count(i => i.Severity == ToolIssueSeverity.Error);

            var mode = ResolveMode(channel, entry.Mode!, location);
            ValidateOperands(channel, entry, location);

            if (entry.Filter is not null && !(element.NeedsFilter && channel.GeneralType == HardwareFilterGeneralType))
            {
                Error(
                    ProjectIssueCodes.HardwareOperandsInvalid,
                    Msg.Format(ProjectText.Hardware_FilterUnsupported, channel.IoGeneralIndex, slot.Model),
                    location);
            }

            if (entry.Units is not null && !element.NeedsUnits)
            {
                Error(ProjectIssueCodes.HardwareOperandsInvalid, Msg.Format(ProjectText.Hardware_UnitsUnsupported, slot.Model), location);
            }

            if (_issues.Count(i => i.Severity == ToolIssueSeverity.Error) > before || mode is null)
            {
                return;
            }

            foreach (var oldIoId in existing)
            {
                _hwRemovedRows.Add(new PlannedHwOperandRemoval(slot.ElementId, oldIoId));
            }

            var ioId = _hwNextIoId++;
            _hwAssignmentsSet++;
            for (var k = 1; k <= entry.Operands.Count; k++)
            {
                var operand = entry.Operands[k - 1];
                var slotInfo = channel.Operands.FirstOrDefault(o => o.Index == k) ?? new HardwareOperandSlot(k, HardwareDefaultOperandType, HardwareRules.DefaultEnableTypes, 0);
                _hwInsertedRows.Add(new PlannedHwOperandRow(
                    slot.ElementId,
                    ioId,
                    channel.GeneralType,
                    mode.Value,
                    channel.IoGeneralIndex,
                    k,
                    operand.TypeCode,
                    operand.Address,
                    0,
                    entry.Filter ?? 0,
                    entry.Units ?? 0));

                // [INTENT AND RATIONALE]
                // An existing operand keeps its description (null = unchanged); a missing one gets a description derived from the slot kind.
                // Exception: the placeholder description "\0" (slot without a caption) gives way to the slot caption, as in VisiLogic (REF hw04: MI 30 shared
                // by HSC and reload gets "Counter Value"). A description entered by the user is never overwritten.
                var key = (operand.TypeCode, operand.Address);
                var known = _existingOperands.ContainsKey(key) || _operands.ContainsKey(key);
                var caption = CaptionText(slotInfo.CaptionType);
                var state = Touch(
                    operand.TypeCode,
                    operand.Address,
                    known ? null : caption,
                    null,
                    addressingType: 1,
                    formatView: VlxOperandTypes.IsBit(operand.TypeName) ? 0 : 3,
                    location: location);
                if (known
                    && string.Equals(state.Current, HardwarePlaceholderCaption, StringComparison.Ordinal)
                    && !string.Equals(caption, HardwarePlaceholderCaption, StringComparison.Ordinal))
                {
                    state.Current = caption;
                    state.Description = caption;
                    state.Dirty = true;
                }
            }
        }

        private int? ResolveMode(HardwareMemoryLinkedIo channel, string text, string location)
        {
            var trimmed = text.Trim();
            if (!int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var code)
                && !HardwareOptionCodes.TryParseMode(channel.GeneralType, trimmed, out code))
            {
                Error(
                    ProjectIssueCodes.HardwareModeInvalid,
                    Msg.Format(ProjectText.Hardware_UnknownMode, text, channel.IoGeneralIndex, string.Join(", ", channel.AvailableOptions)),
                    location);
                return null;
            }

            if (!channel.AvailableOptions.Contains(code))
            {
                Error(
                    ProjectIssueCodes.HardwareModeInvalid,
                    Msg.Format(ProjectText.Hardware_ModeNotAvailable, code, channel.IoGeneralIndex, string.Join(", ", channel.AvailableOptions)),
                    location);
                return null;
            }

            return code;
        }

        private void ValidateOperands(HardwareMemoryLinkedIo channel, ResolvedHardwareMemoryLinked entry, string location)
        {
            if (entry.Operands.Count != channel.OperandsCount)
            {
                Error(
                    ProjectIssueCodes.HardwareOperandsInvalid,
                    Msg.Format(ProjectText.Hardware_OperandCount, channel.IoGeneralIndex, channel.OperandsCount, entry.Operands.Count),
                    location);
                return;
            }

            for (var k = 1; k <= entry.Operands.Count; k++)
            {
                var operand = entry.Operands[k - 1];
                var enable = HardwareRules.EnableTypes(channel, k);
                if (!enable.Contains(operand.TypeCode))
                {
                    Error(
                        ProjectIssueCodes.HardwareOperandsInvalid,
                        Msg.Format(ProjectText.Hardware_OperandTypeNotAllowed, k, operand.TypeName, operand.Address, channel.IoGeneralIndex, string.Join(", ", enable)),
                        location);
                }
            }
        }

        private static string CaptionText(int captionType) => captionType switch
        {
            1 => "Operand for Duty Cycle",
            2 => "Operand for Frequency",
            3 => "Run MB",
            4 => "Counter Value",
            5 => "Counter Target Value",
            7 => "Enable Reload",
            8 => "Reload Event",
            9 => "Target",
            10 => "Current Position",
            _ => HardwarePlaceholderCaption,
        };

        /// <summary>VisiLogic placeholder description for a slot without a caption: literally a backslash and a zero (2 characters).</summary>
        private const string HardwarePlaceholderCaption = "\\0";

        // [INTENT AND RATIONALE]
        // Called after all sections are planned: LdrOperands rows of types 9/10 for addresses that ceased to exist are deleted
        // only when the description is empty and no plan section touches them. Described ones stay (Info PRJ068).
        // [ERROR HANDLING AND EDGE CASES]
        // An address that disappeared and is used in the LAD or HMI is error PRJ067 (the write would be rejected before changing the database).
        private void FinalizeHardware()
        {
            if (!_hwActive)
            {
                return;
            }

            CheckHardwareIoConflicts();

            var removedElements = new HashSet<int>(_hwRemovedElements);
            var oldPhysical = new HashSet<(int Type, int Address)>(
                _snapshot.HwOperands.Where(IsPhysicalIo).Select(r => (r.OperandType, r.Address)));
            var newPhysical = new HashSet<(int Type, int Address)>(
                _snapshot.HwOperands.Where(r => IsPhysicalIo(r) && !removedElements.Contains(r.ElementId)).Select(r => (r.OperandType, r.Address)));
            foreach (var row in _hwInsertedRows.Where(r => r.IoId == HardwareSimpleIoId))
            {
                newPhysical.Add((row.OperandType, row.Address));
            }

            var gone = oldPhysical
                .Where(k => !newPhysical.Contains(k))
                .OrderBy(k => k.Type)
                .ThenBy(k => k.Address)
                .ToList();

            var inUse = gone.Where(k => _snapshot.IoUsedInLadder.Contains(k) || _snapshot.IoUsedInHmi.Contains(k)).ToList();
            if (inUse.Count > 0)
            {
                Error(
                    ProjectIssueCodes.HardwareIoInUse,
                    Msg.Format(ProjectText.Hardware_IoInUse, string.Join(", ", inUse.Select(k => FormatHwOperand(k.Type, k.Address)))),
                    "hardware");
            }

            var removedLdr = new List<(int Type, int Address)>();
            var kept = new List<string>();
            foreach (var key in gone.Where(k => !inUse.Contains(k)))
            {
                if (!_existingOperands.TryGetValue(key, out var description) || _operands.ContainsKey(key))
                {
                    continue;
                }

                if (IsBlankText(description))
                {
                    removedLdr.Add(key);
                }
                else
                {
                    kept.Add($"{FormatHwOperand(key.Type, key.Address)} ('{description}')");
                }
            }

            if (kept.Count > 0)
            {
                Info(
                    ProjectIssueCodes.HardwareInfo,
                    Msg.Format(ProjectText.Hardware_KeptDescribedOperands, kept.Count, string.Join(", ", kept)),
                    "hardware");
            }

            _hwPlan = new PlannedHardware(_hwRemovedRows, _hwRemovedElements, _hwInsertedElements, _hwInsertedRows, removedLdr);
        }

        private static bool IsPhysicalIo(SnapshotHwOperand row) =>
            row.IoId == HardwareSimpleIoId && row.OperandType is HardwareInputOperandType or HardwareOutputOperandType;

        // [ERROR HANDLING AND EDGE CASES]
        // Build All in VisiLogic rejects two Memory Linked channels on one physical high-speed input or output
        // ("duplicate definition for high speed input"): HSC and HSC with reload on the same input (REF hw04),
        // PWM and stepper control on the same output (REF hw05). The physical point is given by the channel DestOperand (>= 0)
        // in the ini file; in the VisiLogic 9.09 catalog only GeneralType 5 and 7 (inputs) and 8 and 11 (outputs) channels have DestOperand >= 0.
        // A conflict involving an assignment from this manifest is an error; a conflict already present in the base file
        // that the manifest does not touch is a warning (the write does not make the file worse, but Build All rejects it anyway).
        private void CheckHardwareIoConflicts()
        {
            var slots = _hwModules.Values.ToDictionary(s => s.ElementId);
            if (_hwConfig is not null)
            {
                slots[_hwConfig.ElementId] = _hwConfig;
            }

            var removedElements = new HashSet<int>(_hwRemovedElements);
            var removedAssignments = new HashSet<(int ElementId, int IoId)>(
                _hwRemovedRows.Where(r => r.IoId is not null).Select(r => (r.ElementId, r.IoId!.Value)));

            var assignments = _snapshot.HwOperands
                .Where(r => r.IoId >= 0 && !removedElements.Contains(r.ElementId) && !removedAssignments.Contains((r.ElementId, r.IoId)))
                .Select(r => new HardwareAssignment(r.ElementId, r.IoId, r.IoGeneralIndex, false))
                .Concat(_hwInsertedRows.Where(r => r.IoId >= 0).Select(r => new HardwareAssignment(r.ElementId, r.IoId, r.IoGeneralIndex, true)));

            var conflicts = HardwareRules.FindIoConflicts(
                assignments,
                elementId => slots.TryGetValue(elementId, out var known) ? known.Catalog : null);

            foreach (var conflict in conflicts)
            {
                var slot = slots[conflict.ElementId];
                var owner = slot.Position == HardwareConfigurationPosition
                    ? Msg.Format(CoreText.Hardware_OwnerConfiguration, slot.Model)
                    : Msg.Format(CoreText.Hardware_OwnerModule, slot.Model, slot.Position);

                if (conflict.Kind == HardwareIoConflictKind.DuplicateChannel)
                {
                    ReportHardwareConflict(
                        conflict.TouchesNew,
                        Msg.Format(ProjectText.Hardware_DuplicateChannel, conflict.IoGeneralIndex, owner, conflict.AssignmentCount));
                    continue;
                }

                var channels = conflict.Channels
                    .Select(c => Msg.Format(CoreText.Hardware_ChannelWithKind, c.IoGeneralIndex, c.Kind));
                var definitions = Msg.Format(
                    CoreText.Hardware_HighSpeedConflict,
                    HardwareRules.DirectionName(conflict.Direction!.Value),
                    conflict.DestOperand,
                    owner,
                    string.Join(", ", channels));
                ReportHardwareConflict(conflict.TouchesNew, $"{definitions} {CoreText.Hardware_HighSpeedConflictRemoveHint}");
            }
        }

        private void ReportHardwareConflict(bool touchedByManifest, string message)
        {
            if (touchedByManifest)
            {
                Error(ProjectIssueCodes.HardwareIoConflict, message, "hardware.memoryLinked");
            }
            else
            {
                Warning(ProjectIssueCodes.HardwareIoConflict, Msg.Format(ProjectText.Hardware_ConflictInBase, message), "hardware");
            }
        }
    }
}
