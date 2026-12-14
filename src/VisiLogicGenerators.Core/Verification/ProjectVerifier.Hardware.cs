using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.Projects;

namespace VisiLogicGenerators.Core.Verification;

// [ARCHITEKTURA I ADR]
// Kontrole sprzętu (PRJ127-PRJ132) działają na snapshocie i opcjonalnym katalogu ini. Reguły współdzielone z planerem
// (zgodność modeli, typy operandów, konflikty punktów fizycznych) pochodzą z HardwareRules, więc plan i weryfikacja nie rozjeżdżają się.
// Kontrole niewymagające katalogu (układ elementów, użycie I/O bez sprzętu, wspólny operand) działają zawsze; reszta wymaga katalogu
// i bez niego jest jawnie zgłaszana jako PRJ132, żeby wynik „bez błędów” nie sugerował sprawdzenia kanałów.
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

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Katalog z błędem HWC001 (brak katalogu) nie zna żadnego modelu, więc jest traktowany jak brak katalogu.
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

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Układ: dokładnie jedna jednostka (GT1), najwyżej jedna konfiguracja I/O (GT2), moduły (GT3) na szynie 1 w pozycjach 1..8,
    // każda pozycja zajęta najwyżej raz, a wiersze operandów wskazują istniejące elementy. Jednostki zintegrowane i UMI
    // (GT5, GT7) oraz szyny inne niż 1 nie podlegają kontroli pozycji.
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
            // [OSTRZEŻENIA I KONSEKWENCJE]
            // Zdalne adaptery I/O (EX-RC1, EXF-RC15) też mają GeneralType 1, a ich zapis w projekcie nie jest jeszcze potwierdzony
            // plikiem REF; dlatego licznik jednostek i konfiguracji I/O obejmuje tylko wiersze główne (RailIndex -1, ElementPosition -1).
            var units = elements.Where(e => e.GeneralType == HwUnitType && IsMainRow(e)).ToList();
            var configurations = elements.Where(e => e.GeneralType == HwIoConfigurationType && IsMainRow(e)).ToList();
            var modules = elements.Where(e => e.GeneralType == HwModuleType).ToList();

            if (units.Count != 1)
            {
                report.Error(
                    ProjectIssueCodes.VerifyHardwareLayout,
                    string.Create(CultureInfo.InvariantCulture, $"HW_Elements zawiera {units.Count} jednostek głównych (GeneralType 1, RailIndex -1); wymagana jest dokładnie jedna."),
                    "HW_Elements");
            }

            if (configurations.Count > 1)
            {
                report.Error(
                    ProjectIssueCodes.VerifyHardwareLayout,
                    string.Create(CultureInfo.InvariantCulture, $"HW_Elements zawiera {configurations.Count} głównych konfiguracji I/O (GeneralType 2, RailIndex -1); dozwolona jest co najwyżej jedna."),
                    "HW_Elements");
            }

            var onRail = modules.Where(m => m.RailIndex == HwModuleRail).ToList();
            Report(
                report,
                ProjectIssueCodes.VerifyHardwareLayout,
                "Moduły rozszerzeń (GeneralType 3) z pozycją poza zakresem 1..8",
                onRail.Where(m => m.Position < HwMinPosition || m.Position > HwMaxPosition).Select(m => m.ElementId).ToList());
            Report(
                report,
                ProjectIssueCodes.VerifyHardwareLayout,
                "Moduły rozszerzeń (GeneralType 3) w tej samej pozycji",
                onRail.GroupBy(m => m.Position).Where(g => g.Count() > 1).SelectMany(g => g.Select(m => m.ElementId)).ToList());

            if (catalog is not null)
            {
                CheckHardwareCatalogLayout(catalog, units, configurations, modules, catalogFor, report);
            }
        }

        Report(
            report,
            ProjectIssueCodes.VerifyHardwareLayout,
            "Wiersze HW_Elements_Operands wskazują nieistniejący element (ElementID spoza HW_Elements)",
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
        // [OSTRZEŻENIA I KONSEKWENCJE]
        // Moduł z InternalAdapter = 1 jest adapterem wbudowanym i nie może współistnieć z innymi modułami rozszerzeń.
        // Zgodność z jednostką to heurystyka katalogu (rodzina panelu, port rozszerzeń), więc niezgodność jest tylko ostrzeżeniem.
        if (modules.Count > 1)
        {
            Report(
                report,
                ProjectIssueCodes.VerifyHardwareLayout,
                "Moduł z wbudowanym adapterem (InternalAdapter 1) współistnieje z innymi modułami rozszerzeń",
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
                $"Elementy niezgodne z jednostką '{unit.ElementModel}' według katalogu sprzętu: {FormatIdList(incompatible)}.");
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
            var owner = string.Create(CultureInfo.InvariantCulture, $"elementu '{model}' (ElementID {conflict.ElementId})");
            var location = string.Create(CultureInfo.InvariantCulture, $"HW_Elements_Operands ElementID {conflict.ElementId}");
            if (conflict.Kind == HardwareIoConflictKind.DuplicateChannel)
            {
                report.Error(
                    ProjectIssueCodes.VerifyHardwareIoConflict,
                    string.Create(CultureInfo.InvariantCulture, $"Kanał {conflict.IoGeneralIndex} {owner} ma {conflict.AssignmentCount} przypisania Memory Linked; dozwolone jest jedno (duplicate definition)."),
                    location);
                continue;
            }

            var channels = conflict.Channels.Select(c => string.Create(CultureInfo.InvariantCulture, $"kanał {c.IoGeneralIndex} ({c.Kind})"));
            report.Error(
                ProjectIssueCodes.VerifyHardwareIoConflict,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Szybkie {HardwareRules.DirectionName(conflict.Direction!.Value)} nr {conflict.DestOperand} {owner} ma kilka definicji: {string.Join(", ", channels)}; VisiLogic przy Build All zgłasza duplicate definition."),
                location);
        }

        return conflicts;
    }

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Jedno ustalenie na przypisanie (ElementID, IOID); kolejność sprawdzeń: istnienie kanału w ini, tryb (IOType) wśród opcji kanału,
    // liczba wierszy równa OperandsCount, typ operandu k wśród EnableTypes slotu albo równy OperandType slotu.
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
                string.Create(CultureInfo.InvariantCulture, $"Przypisanie IOID {group.Key.IoId} elementu '{model}' (ElementID {group.Key.ElementId}): {problem}"),
                string.Create(CultureInfo.InvariantCulture, $"HW_Elements_Operands ElementID {group.Key.ElementId}, IOID {group.Key.IoId}"));
        }
    }

    private static string? DescribeChannelProblem(HardwareElement element, List<VerifyHwOperandRow> rows)
    {
        var first = rows[0];
        var channel = element.MemoryLinkedIos.FirstOrDefault(m => m.IoGeneralIndex == first.IoGeneralIndex);
        if (channel is null)
        {
            return string.Create(CultureInfo.InvariantCulture, $"kanał {first.IoGeneralIndex} nie występuje w pliku ini ({element.SourceFile}).");
        }

        if (channel.AvailableOptions.Count > 0 && !channel.AvailableOptions.Contains(first.IoType))
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"tryb (IOType) {first.IoType} nie należy do opcji kanału {channel.IoGeneralIndex} ({string.Join(", ", channel.AvailableOptions)}).");
        }

        if (rows.Count != channel.OperandsCount)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"kanał {channel.IoGeneralIndex} wymaga {channel.OperandsCount} operandów, a przypisanie ma {rows.Count}.");
        }

        foreach (var row in rows.OrderBy(r => r.OperandIndex))
        {
            var slot = channel.Operands.FirstOrDefault(o => o.Index == row.OperandIndex);
            var slotType = slot?.OperandType ?? HardwareRules.DefaultOperandType;
            var allowed = HardwareRules.EnableTypes(channel, row.OperandIndex);
            if (!allowed.Contains(row.OprndType) && row.OprndType != slotType)
            {
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"operand {row.OperandIndex} ma typ {row.OprndType} niedozwolony dla slotu kanału {channel.IoGeneralIndex} (dozwolone kody typów: {string.Join(", ", allowed)}).");
            }
        }

        return null;
    }

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Para przypisań, którą już opisuje PRJ127 (ten sam element i ten sam punkt fizyczny albo ten sam kanał), nie jest zgłaszana drugi raz.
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
            string.Create(
                CultureInfo.InvariantCulture,
                $"Ten sam operand jest przypisany do kilku przypisań Memory Linked: {shared.Count} (typ:adres: {sample})."));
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
        var suffix = missing.Count > MaxListedIds ? string.Create(CultureInfo.InvariantCulture, $" i {missing.Count - MaxListedIds} kolejnych") : string.Empty;
        report.Warning(
            ProjectIssueCodes.VerifyIoWithoutHardware,
            string.Create(
                CultureInfo.InvariantCulture,
                $"Wejścia lub wyjścia użyte w LAD albo HMI bez odpowiadającego wiersza sprzętu w HW_Elements_Operands: {missing.Count} ({sample}{suffix})."));
    }

    private static bool IsPhysicalIoType(int type) => type is HwInputOperandType or HwOutputOperandType;

    private static bool IsMainRow(VerifyHwElementRow row) => row.RailIndex == HwMainRail && row.Position == HwMainRail;

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Jedno ustalenie na przyczynę, żeby czytelnik raportu wiedział, które kontrole nie zostały wykonane i dlaczego.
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

        const string Skipped = "Pominięto kontrole sprzętu wymagające katalogu (PRJ127, PRJ130 i zgodność elementów w PRJ131)";
        if (requested is null)
        {
            report.Info(ProjectIssueCodes.VerifyHardwareUnchecked, $"{Skipped}: nie przekazano katalogu sprzętu.");
            return;
        }

        if (usable is null)
        {
            report.Info(ProjectIssueCodes.VerifyHardwareUnchecked, $"{Skipped}: katalog sprzętu nie został wczytany ({HardwareIssueCodes.CatalogMissing}).");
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
        var suffix = unknown.Count > MaxListedIds ? string.Create(CultureInfo.InvariantCulture, $" i {unknown.Count - MaxListedIds} kolejnych") : string.Empty;
        report.Info(
            ProjectIssueCodes.VerifyHardwareUnchecked,
            string.Create(CultureInfo.InvariantCulture, $"{Skipped}: modele spoza katalogu: {unknown.Count} ({sample}{suffix})."));
    }

    private static string FormatIdList(List<int> ids)
    {
        var sample = string.Join(", ", ids.Take(MaxListedIds).Select(i => i.ToString(CultureInfo.InvariantCulture)));
        var suffix = ids.Count > MaxListedIds ? string.Create(CultureInfo.InvariantCulture, $" i {ids.Count - MaxListedIds} kolejnych") : string.Empty;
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

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Zmienna elementu HMI (np. lampka powiązana z wejściem) leży w HMI_Elements.VarOprndType/VarOprndAddr, a nie w HMI_Operands;
    // bez niej PRJ128 pomijałby część użycia I/O. Kolumny są opcjonalne w starszych schematach.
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
