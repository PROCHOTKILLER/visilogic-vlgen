using System.Globalization;
using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Projects;

// [ARCHITEKTURA I ADR]
// Planowanie sekcji hardware: konfiguracja I/O (GT2) -> moduły rozszerzeń (GT3) -> przypisania Memory Linked IO.
// Planer pracuje na modelu roboczym (bieżąca konfiguracja i moduły), a wynik opisuje jako listy usunięć i wstawień
// (PlannedHardware), które ProjectWriter wykonuje w jednej transakcji. Katalog sprzętu pochodzi z ProjectPlanOptions.Hardware.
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
                Error(ProjectIssueCodes.HardwareModelUnknown, "Katalog sprzętu nie został wczytany; sekcja hardware wymaga katalogu templates\\hwcfg.", "hardware");
                return;
            }

            var unitRow = _snapshot.HwElements.FirstOrDefault(e => e.GeneralType == HardwareUnitType);
            var configRow = _snapshot.HwElements.FirstOrDefault(e => e.GeneralType == HardwareIoConfigurationType);
            if (unitRow is null)
            {
                Error(
                    ProjectIssueCodes.HardwareBaseMissing,
                    "Projekt nie ma jednostki (GeneralType 1) w HW_Elements; sekcja hardware wymaga wiersza jednostki.",
                    "hardware");
                return;
            }

            var unit = catalog.Find(unitRow.Model);
            if (unit is null)
            {
                Error(ProjectIssueCodes.HardwareModelUnknown, $"Jednostka projektu '{unitRow.Model}' nie występuje w katalogu sprzętu.", "hardware");
                return;
            }

            _hwActive = true;
            _hwNextElement = _snapshot.HwElements.Max(e => e.ElementId) + 1;

            // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
            // IOID jest wspólnym licznikiem projektu: nowy kanał dostaje MAX(IOID)+1, a projekt bez wierszy zaczyna od 0.
            // Proste I/O mają IOID -1, więc maksimum po wszystkich wierszach daje 0 także przy samych prostych I/O.
            _hwNextIoId = (_snapshot.HwOperands.Count == 0 ? HardwareSimpleIoId : _snapshot.HwOperands.Max(r => r.IoId)) + 1;

            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Projekt bez snap-in (np. V-570) nie ma wiersza GeneralType 2: _hwConfig zostaje null, a konfigurację I/O
            // dodaje PlanIoConfiguration tą samą ścieżką wstawienia co zamiana (REF: wiersz Rail/Position -1, 2 bajty BinaryData).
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
                Error(ProjectIssueCodes.HardwareModelUnknown, $"Model '{model}' nie występuje w katalogu sprzętu.", location);
                return;
            }

            if (target.Kind != HardwareElementKind.IoConfiguration)
            {
                Error(ProjectIssueCodes.HardwareModelUnknown, $"Model '{target.ElementModel}' nie jest konfiguracją I/O (GeneralType {target.GeneralType}).", location);
                return;
            }

            if (!HardwareRules.IsCompatible(catalog, unit, target))
            {
                Error(ProjectIssueCodes.HardwareIncompatible, $"Konfiguracja I/O '{target.ElementModel}' jest niezgodna z jednostką '{unit.ElementModel}'.", location);
                return;
            }

            var current = _hwConfig;
            if (current is null)
            {
                _hwConfig = InsertHwElement(target, HardwareConfigurationRail, HardwareConfigurationPosition, 0, location);
                _hwIoConfigurationChanged = true;
                Info(ProjectIssueCodes.HardwareInfo, $"Dodano konfigurację I/O '{target.ElementModel}' do projektu bez snap-in.", location);
                return;
            }

            if (string.Equals(current.Model, target.ElementModel, StringComparison.OrdinalIgnoreCase))
            {
                Info(ProjectIssueCodes.HardwareInfo, $"Konfiguracja I/O '{target.ElementModel}' jest już ustawiona; bez zmian.", location);
                return;
            }

            RemoveHwElement(current, "konfiguracji I/O", location);
            _hwConfig = InsertHwElement(target, HardwareConfigurationRail, HardwareConfigurationPosition, 0, location);
            _hwIoConfigurationChanged = true;
        }

        private void PlanModules(HardwareCatalog catalog, HardwareElement unit, IReadOnlyList<ResolvedHardwareModule> modules)
        {
            var seen = new HashSet<int>();
            var accepted = new List<(string Location, ResolvedHardwareModule Module)>();
            for (var i = 0; i < modules.Count; i++)
            {
                var location = $"hardware.modules, pozycja {i + 1}";
                var module = modules[i];
                if (module.Position is < 1 or > HardwareMaxPosition)
                {
                    Error(ProjectIssueCodes.HardwarePositionInvalid, $"Pozycja modułu {module.Position} poza zakresem 1..{HardwareMaxPosition}.", location);
                }
                else if (!seen.Add(module.Position))
                {
                    Error(ProjectIssueCodes.HardwarePositionInvalid, $"Pozycja {module.Position} powtarza się w sekcji modules.", location);
                }
                else
                {
                    accepted.Add((location, module));
                }
            }

            // [INTENCJA I POWÓD DZIAŁANIA]
            // Najpierw usunięcia, potem dodania i zamiany: kolejność numeracji ElementID jest wtedy przewidywalna
            // i nie zależy od kolejności wpisów w manifeście.
            foreach (var (location, module) in accepted.Where(a => a.Module.Model is null))
            {
                if (!_hwModules.Remove(module.Position, out var slot))
                {
                    Error(ProjectIssueCodes.HardwarePositionInvalid, $"Pozycja {module.Position} jest pusta; nie ma modułu do usunięcia.", location);
                    continue;
                }

                RemoveHwElement(slot, $"modułu '{slot.Model}' (pozycja {module.Position})", location);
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
                    $"Moduł '{adapter.Model}' (pozycja {adapter.Position}) ma wewnętrzny adapter i musi być jedynym modułem na szynie.",
                    "hardware.modules");
            }
        }

        private void PlanModuleInsert(HardwareCatalog catalog, HardwareElement unit, ResolvedHardwareModule module, string location)
        {
            var target = catalog.Find(module.Model!);
            if (target is null)
            {
                Error(ProjectIssueCodes.HardwareModelUnknown, $"Model '{module.Model}' nie występuje w katalogu sprzętu.", location);
                return;
            }

            if (target.Kind != HardwareElementKind.ExpansionModule)
            {
                Error(ProjectIssueCodes.HardwareModelUnknown, $"Model '{target.ElementModel}' nie jest modułem rozszerzeń (GeneralType {target.GeneralType}).", location);
                return;
            }

            if (!HardwareRules.IsCompatible(catalog, unit, target))
            {
                Error(ProjectIssueCodes.HardwareIncompatible, $"Moduł '{target.ElementModel}' jest niezgodny z jednostką '{unit.ElementModel}'.", location);
                return;
            }

            if (_hwModules.TryGetValue(module.Position, out var existing))
            {
                if (string.Equals(existing.Model, target.ElementModel, StringComparison.OrdinalIgnoreCase))
                {
                    Info(ProjectIssueCodes.HardwareInfo, $"Moduł '{target.ElementModel}' już jest w pozycji {module.Position}; bez zmian.", location);
                    return;
                }

                RemoveHwElement(existing, $"modułu '{existing.Model}' (pozycja {module.Position}, zamiana)", location);
            }

            _hwModules[module.Position] = InsertHwElement(
                target,
                HardwareModuleRail,
                module.Position,
                HardwareModuleAddressStep * (module.Position + 1),
                location);
            _hwModulesAdded++;
        }

        // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
        // Adres bazowy proste I/O: konfiguracja I/O zaczyna od 0, moduł w pozycji p od 16 * (p + 1); punkty numerowane kolejno
        // od bazy (liczba wejść i wyjść z pliku ini, nie z tekstu PNP). Każdy punkt dostaje też wiersz LdrOperands typu 9 lub 10.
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

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Usunięcie albo zamiana elementu kasuje jego przypisania Memory Linked (VisiLogic nie przenosi ich automatycznie);
        // lista kanałów trafia do ostrzeżenia, aby manifest mógł je od razu odtworzyć w sekcji memoryLinked.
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
                    $"Zmiana {what} kasuje przypisania Memory Linked IO ({channels.Count}): {string.Join("; ", channels)}.",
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
                result.Add($"kanał {first.IoGeneralIndex}, tryb {mode} ({operands})");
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
                var location = $"hardware.memoryLinked, pozycja {i + 1}";
                if (entry.Position is < 0 or > HardwareMaxPosition)
                {
                    Error(ProjectIssueCodes.HardwarePositionInvalid, $"Pozycja {entry.Position} poza zakresem 0..{HardwareMaxPosition} (0 = konfiguracja I/O).", location);
                    continue;
                }

                var slot = entry.Position == 0 ? _hwConfig : _hwModules.GetValueOrDefault(entry.Position);
                if (slot is null && entry.Position == 0)
                {
                    Error(ProjectIssueCodes.HardwareChannelUnknown, "Projekt nie ma konfiguracji I/O (snap-in); dodaj hardware.ioConfiguration.", location);
                    continue;
                }

                if (slot is null)
                {
                    Error(ProjectIssueCodes.HardwareChannelUnknown, $"W pozycji {entry.Position} nie ma elementu (po zmianach z sekcji modules).", location);
                    continue;
                }

                if (slot.Catalog is null)
                {
                    Error(ProjectIssueCodes.HardwareModelUnknown, $"Element '{slot.Model}' (pozycja {entry.Position}) nie występuje w katalogu sprzętu; nie znam jego kanałów.", location);
                    continue;
                }

                var channel = slot.Catalog.MemoryLinkedIos.FirstOrDefault(m => m.IoGeneralIndex == entry.IoGeneralIndex);
                if (channel is null)
                {
                    Error(ProjectIssueCodes.HardwareChannelUnknown, $"Element '{slot.Model}' nie ma kanału Memory Linked o ioGeneralIndex {entry.IoGeneralIndex}.", location);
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
                Info(ProjectIssueCodes.HardwareInfo, $"Kanał {channel.IoGeneralIndex} elementu '{slot.Model}' nie ma przypisania; nic do usunięcia.", location);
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
                    $"Kanał {channel.IoGeneralIndex} elementu '{slot.Model}' nie obsługuje filtra (wymaga kanału analogowego elementu z NeedsFilter).",
                    location);
            }

            if (entry.Units is not null && !element.NeedsUnits)
            {
                Error(ProjectIssueCodes.HardwareOperandsInvalid, $"Element '{slot.Model}' nie obsługuje jednostek (NeedsUnits = 0).", location);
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

                // [INTENCJA I POWÓD DZIAŁANIA]
                // Istniejący operand zachowuje opis (null = bez zmiany); brakujący dostaje opis wynikający z rodzaju slotu.
                // Wyjątek: zastępczy opis "\0" (slot bez podpisu) ustępuje podpisowi slotu, jak w VisiLogic (REF hw04: MI 30 wspólny
                // dla HSC i przeładowania dostaje "Counter Value"). Opis wpisany przez użytkownika nigdy nie jest nadpisywany.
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
                    $"Nieznana nazwa trybu '{text}' dla kanału {channel.IoGeneralIndex}; użyj kodu liczbowego z opcji kanału ({string.Join(", ", channel.AvailableOptions)}).",
                    location);
                return null;
            }

            if (!channel.AvailableOptions.Contains(code))
            {
                Error(
                    ProjectIssueCodes.HardwareModeInvalid,
                    $"Tryb {code} nie należy do opcji kanału {channel.IoGeneralIndex} ({string.Join(", ", channel.AvailableOptions)}).",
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
                    $"Kanał {channel.IoGeneralIndex} wymaga {channel.OperandsCount} operandów, podano {entry.Operands.Count}.",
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
                        $"Operand {k} ({operand.TypeName} {operand.Address}) ma typ niedozwolony dla slotu kanału {channel.IoGeneralIndex} (dozwolone kody typów: {string.Join(", ", enable)}).",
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

        /// <summary>Opis zastępczy VisiLogic dla slotu bez podpisu: dosłownie backslash i zero (2 znaki).</summary>
        private const string HardwarePlaceholderCaption = "\\0";

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Wywoływane po zaplanowaniu wszystkich sekcji: wiersze LdrOperands typów 9/10 adresów, które przestały istnieć, są kasowane
        // tylko przy pustym opisie i tylko wtedy, gdy żadna sekcja planu ich nie dotyka. Opisane zostają (Info PRJ068).
        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Adres, który zniknął, a jest użyty w LAD albo HMI, to błąd PRJ067 (zapis zostałby odrzucony przed zmianą bazy).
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
                    $"Zmiana sprzętu usuwa wejścia lub wyjścia używane w LAD albo HMI: {string.Join(", ", inUse.Select(k => FormatHwOperand(k.Type, k.Address)))}.",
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
                    $"Zachowano {kept.Count} opisanych operandów I/O poza nowym zakresem sprzętu: {string.Join(", ", kept)}.",
                    "hardware");
            }

            _hwPlan = new PlannedHardware(_hwRemovedRows, _hwRemovedElements, _hwInsertedElements, _hwInsertedRows, removedLdr);
        }

        private static bool IsPhysicalIo(SnapshotHwOperand row) =>
            row.IoId == HardwareSimpleIoId && row.OperandType is HardwareInputOperandType or HardwareOutputOperandType;

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Build All w VisiLogic odrzuca dwa kanały Memory Linked na jednym fizycznym szybkim wejściu lub wyjściu
        // ("duplicate definition for high speed input"): HSC i HSC z przeładowaniem na tym samym wejściu (REF hw04),
        // PWM i sterowanie krokowe na tym samym wyjściu (REF hw05). Fizyczny punkt wskazuje DestOperand kanału (>= 0)
        // w pliku ini; w katalogu VisiLogic 9.09 tylko kanały GeneralType 5 i 7 (wejścia) oraz 8 i 11 (wyjścia) mają DestOperand >= 0.
        // Konflikt, w którym bierze udział przypisanie z tego manifestu, jest błędem; konflikt zastany w pliku bazowym,
        // którego manifest nie dotyka, jest ostrzeżeniem (zapis nie pogarsza pliku, ale Build All i tak go odrzuci).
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
                var owner = slot.Position == HardwareConfigurationPosition ? $"konfiguracji I/O '{slot.Model}'" : $"modułu '{slot.Model}' (pozycja {slot.Position})";

                if (conflict.Kind == HardwareIoConflictKind.DuplicateChannel)
                {
                    ReportHardwareConflict(
                        conflict.TouchesNew,
                        $"Kanał {conflict.IoGeneralIndex} {owner} ma {conflict.AssignmentCount} przypisania Memory Linked; dozwolone jest jedno.");
                    continue;
                }

                var channels = conflict.Channels
                    .Select(c => Msg.Format(CoreText.Hardware_ChannelWithKind, c.IoGeneralIndex, c.Kind));
                var localizedOwner = slot.Position == HardwareConfigurationPosition
                    ? Msg.Format(CoreText.Hardware_OwnerConfiguration, slot.Model)
                    : Msg.Format(CoreText.Hardware_OwnerModule, slot.Model, slot.Position);
                var definitions = Msg.Format(
                    CoreText.Hardware_HighSpeedConflict,
                    HardwareRules.DirectionName(conflict.Direction!.Value),
                    conflict.DestOperand,
                    localizedOwner,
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
                Warning(ProjectIssueCodes.HardwareIoConflict, $"{message} Konflikt jest już w pliku bazowym.", "hardware");
            }
        }
    }
}
