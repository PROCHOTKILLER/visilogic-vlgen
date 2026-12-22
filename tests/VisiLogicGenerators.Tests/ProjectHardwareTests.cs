using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Tests;

// [ARCHITEKTURA I ADR]
// Testy planera sekcji hardware na snapshotach w pamięci i prawdziwym katalogu templates\hwcfg (bez bazy Jet).
public sealed class ProjectHardwareTests
{
    private const int UnitId = 1;
    private const int ConfigId = 2;
    private const int TypeInput = 9;
    private const int TypeOutput = 10;
    private const int TypeMi = 3;

    private static readonly Lazy<HardwareCatalog> Catalog = new(() => HardwareCatalog.Load(RepositoryCatalogDirectory()));

    private static ResolvedProjectManifest Manifest(string json) => ProjectManifest.Parse(json).Resolve(AppContext.BaseDirectory);

    private static bool Has(ProjectPlan plan, string code) => plan.Issues.Any(i => i.Code == code);

    private static ProjectPlan Plan(string json, ProjectSnapshot snapshot) =>
        ProjectPlanner.Plan(Manifest(json), snapshot, new ProjectPlanOptions(CanCreateFunctions: true, IsTemplateMode: false, Hardware: Catalog.Value));

    private static List<SnapshotHwOperand> SimpleRows(int elementId, int inputs, int outputs, int baseAddress)
    {
        var rows = new List<SnapshotHwOperand>();
        for (var i = 0; i < inputs; i++)
        {
            rows.Add(new SnapshotHwOperand(elementId, -1, 1, 0, -1, -1, TypeInput, baseAddress + i, 0, 0, -1));
        }

        for (var i = 0; i < outputs; i++)
        {
            rows.Add(new SnapshotHwOperand(elementId, -1, 2, 0, -1, -1, TypeOutput, baseAddress + i, 0, 0, -1));
        }

        return rows;
    }

    private static SnapshotHwOperand Assignment(int elementId, int ioId, int ioGeneralType, int ioType, int ioGeneralIndex, int address) =>
        new(elementId, ioId, ioGeneralType, ioType, ioGeneralIndex, 1, TypeMi, address, 0, 0, 0);

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Snapshot bazowy: jednostka V350-35 i konfiguracja I/O w ElementID 2 z jej prostymi I/O (opcjonalnie moduły, przypisania i użycie I/O).
    private static ProjectSnapshot Snapshot(
        string config = "V350-35-RA22",
        int inputs = 12,
        int outputs = 8,
        IEnumerable<SnapshotHwElement>? modules = null,
        IEnumerable<SnapshotHwOperand>? extraRows = null,
        IEnumerable<SnapshotOperand>? operands = null,
        IEnumerable<(int Type, int Address)>? usedInLadder = null)
    {
        var rows = SimpleRows(ConfigId, inputs, outputs, 0);
        rows.AddRange(extraRows ?? []);
        var existing = new List<SnapshotOperand>();
        for (var i = 0; i < inputs; i++)
        {
            existing.Add(new SnapshotOperand(TypeInput, i, string.Empty));
        }

        for (var i = 0; i < outputs; i++)
        {
            existing.Add(new SnapshotOperand(TypeOutput, i, string.Empty));
        }

        existing.AddRange(operands ?? []);

        return new ProjectSnapshot
        {
            MaxStripId = 100,
            MaxElementId = 500,
            MaxRiseFallId = 10,
            MaxFuncId = 7,
            MaxHmiElementId = 300,
            MaxPageId = 4,
            MaxTrendId = 2,
            MaxGuid = 1000,
            Pt58Length = 24,
            Operands = [.. existing.GroupBy(o => (o.Type, o.Address)).Select(g => g.Last())],
            HwElements =
            [
                new SnapshotHwElement(UnitId, 1, "V350-35", -1, -1),
                new SnapshotHwElement(ConfigId, 2, config, -1, -1),
                .. modules ?? [],
            ],
            HwOperands = rows,
            IoUsedInLadder = new HashSet<(int Type, int Address)>(usedInLadder ?? []),
        };
    }

    private static SnapshotHwElement Module(int elementId, string model, int position) => new(elementId, 3, model, 1, position);

    [Fact]
    public void Plan_ModuleAtPosition1_UsesBaseAddress32AndNextElementId()
    {
        var plan = Plan("""{"hardware":{"modules":[{"position":1,"model":"IO-DI8-TO8"}]}}""", Snapshot());

        Assert.False(plan.HasErrors);
        var element = Assert.Single(plan.Hardware!.InsertedElements);
        Assert.Equal(3, element.ElementId);
        Assert.Equal(3, element.GeneralType);
        Assert.Equal("IO-DI8-TO8", element.Model);
        Assert.Equal(1, element.RailIndex);
        Assert.Equal(1, element.Position);
        Assert.Equal(16, plan.Hardware.InsertedOperandRows.Count);
        Assert.All(plan.Hardware.InsertedOperandRows, r => Assert.Equal(-1, r.IoId));
        Assert.Equal(32, plan.Hardware.InsertedOperandRows.Where(r => r.OperandType == TypeInput).Min(r => r.Address));
        Assert.Equal(39, plan.Hardware.InsertedOperandRows.Where(r => r.OperandType == TypeOutput).Max(r => r.Address));
        Assert.Equal(8, plan.Operands.Count(o => o.IsNew && o.Type == TypeInput));
        Assert.Equal(1, plan.Stats.HardwareModulesAdded);
    }

    [Fact]
    public void Plan_ModuleAtPosition3_UsesBaseAddress64()
    {
        var plan = Plan("""{"hardware":{"modules":[{"position":3,"model":"IO-DI8-TO8"}]}}""", Snapshot());

        Assert.False(plan.HasErrors);
        Assert.Equal(64, plan.Hardware!.InsertedOperandRows.Min(r => r.Address));
        Assert.Equal(71, plan.Hardware.InsertedOperandRows.Max(r => r.Address));
    }

    [Fact]
    public void Plan_SmallerIoConfiguration_RemovesRowsAndKeepsDescribedOperands()
    {
        var snapshot = Snapshot(
            extraRows: [Assignment(ConfigId, 0, 3, 12, 5, 5)],
            operands: [new SnapshotOperand(TypeOutput, 7, "Alarm")]);

        var plan = Plan("""{"hardware":{"ioConfiguration":"V350-35-R2"}}""", snapshot);

        Assert.False(plan.HasErrors);
        Assert.True(plan.Stats.HardwareIoConfigurationChanged);
        Assert.Contains(plan.Hardware!.RemovedOperandRows, r => r.ElementId == ConfigId && r.IoId is null);
        Assert.Equal(ConfigId, Assert.Single(plan.Hardware.RemovedElementIds));
        var inserted = Assert.Single(plan.Hardware.InsertedElements);
        Assert.Equal(3, inserted.ElementId);
        Assert.Equal("V350-35-R2", inserted.Model);
        Assert.Equal(18, plan.Hardware.InsertedOperandRows.Count);
        Assert.Contains((TypeOutput, 6), plan.Hardware.RemovedLdrOperands);
        Assert.DoesNotContain((TypeOutput, 7), plan.Hardware.RemovedLdrOperands);
        Assert.True(Has(plan, ProjectIssueCodes.HardwareInfo));
        var warning = Assert.Single(plan.Issues, i => i.Code == ProjectIssueCodes.HardwareAssignmentsRemoved);
        Assert.Equal(ToolIssueSeverity.Warning, warning.Severity);
        Assert.Equal(1, plan.Stats.HardwareAssignmentsRemoved);
    }

    [Fact]
    public void Plan_RemovedOutputUsedInLadder_IsError()
    {
        var plan = Plan(
            """{"hardware":{"ioConfiguration":"V350-35-R2"}}""",
            Snapshot(usedInLadder: [(TypeOutput, 7)]));

        Assert.True(plan.HasErrors);
        Assert.True(Has(plan, ProjectIssueCodes.HardwareIoInUse));
    }

    [Fact]
    public void Plan_MemoryLinkedByModeName_UsesModeCodeFirstIoIdAndFilter()
    {
        const string json = """
            {"hardware":{"memoryLinked":[{"position":0,"ioGeneralIndex":5,"mode":"0-10V","operands":["MI 7"],"filter":"medium"}]}}
            """;

        var plan = Plan(json, Snapshot());

        Assert.False(plan.HasErrors);
        var row = Assert.Single(plan.Hardware!.InsertedOperandRows);
        Assert.Equal(ConfigId, row.ElementId);
        Assert.Equal(0, row.IoId);
        Assert.Equal(3, row.IoGeneralType);
        Assert.Equal(12, row.IoType);
        Assert.Equal(5, row.IoGeneralIndex);
        Assert.Equal(1, row.OperandIndex);
        Assert.Equal(TypeMi, row.OperandType);
        Assert.Equal(7, row.Address);
        Assert.Equal(2, row.FilterType);
        var operand = Assert.Single(plan.Operands, o => o.Type == TypeMi && o.Address == 7);
        Assert.True(operand.IsNew);
        Assert.Equal("\\0", operand.Description);
        Assert.Equal(1, plan.Stats.HardwareAssignmentsSet);
    }

    [Fact]
    public void Plan_MemoryLinked_NewIoIdIsMaxPlusOne()
    {
        const string json = """
            {"hardware":{"memoryLinked":[{"position":0,"ioGeneralIndex":5,"mode":12,"operands":["MI 7"]}]}}
            """;

        var plan = Plan(json, Snapshot(extraRows: [Assignment(ConfigId, 4, 3, 12, 6, 9)]));

        Assert.False(plan.HasErrors);
        Assert.Equal(5, Assert.Single(plan.Hardware!.InsertedOperandRows).IoId);
        Assert.Empty(plan.Hardware.RemovedOperandRows);
    }

    [Fact]
    public void Plan_MemoryLinkedHighSpeedOutput_SetsCaptionsAndKeepsExistingDescription()
    {
        const string json = """
            {"hardware":{"memoryLinked":[{"position":0,"ioGeneralIndex":11,"mode":21,"operands":["MI 10","MI 11","MB 12"]}]}}
            """;
        var snapshot = Snapshot(config: "V350-35-TA24", inputs: 12, outputs: 10, operands: [new SnapshotOperand(TypeMi, 10, "Moja czestotliwosc")]);

        var plan = Plan(json, snapshot);

        Assert.False(plan.HasErrors);
        Assert.Equal(3, plan.Hardware!.InsertedOperandRows.Count);
        Assert.DoesNotContain(plan.Operands, o => o.Type == TypeMi && o.Address == 10);
        Assert.Equal("Operand for Duty Cycle", Assert.Single(plan.Operands, o => o.Type == TypeMi && o.Address == 11).Description);
        var run = Assert.Single(plan.Operands, o => o.Type == 1 && o.Address == 12);
        Assert.Equal("Run MB", run.Description);
        Assert.Equal(0, run.FormatView);
    }

    [Fact]
    public void Plan_HscReplacedByReload_ExistingPlaceholderGetsSlotCaptionWithoutWarning()
    {
        // [INTENCJA I POWÓD DZIAŁANIA]
        // MI 30 z opisem zastępczym "\0" (dawny HSC bez podpisu slotu) przechodzi do przeładowania i dostaje podpis "Counter Value",
        // jak w VisiLogic. HSC jest usuwany w tym samym manifeście, bo oba kanały leżą na tym samym fizycznym wejściu (PRJ070).
        const string json = """
            {"hardware":{"memoryLinked":[
              {"position":0,"ioGeneralIndex":1,"remove":true},
              {"position":0,"ioGeneralIndex":7,"mode":"5","operands":["MI 30","MI 31","MB 40","MB 41"]}]}}
            """;
        var snapshot = Snapshot(
            extraRows: [Assignment(ConfigId, 0, 5, 5, 1, 30)],
            operands: [new SnapshotOperand(TypeMi, 30, "\\0"), new SnapshotOperand(TypeMi, 31, "\\0")]);

        var plan = Plan(json, snapshot);

        Assert.False(plan.HasErrors);
        var counter = Assert.Single(plan.Operands, o => o.Type == TypeMi && o.Address == 30);
        Assert.False(counter.IsNew);
        Assert.Equal("Counter Value", counter.Description);
        var target = Assert.Single(plan.Operands, o => o.Type == TypeMi && o.Address == 31);
        Assert.False(target.IsNew);
        Assert.Equal("Counter Target Value", target.Description);
        Assert.Equal("Reload Event", Assert.Single(plan.Operands, o => o.Type == 1 && o.Address == 40).Description);
        Assert.Equal("Enable Reload", Assert.Single(plan.Operands, o => o.Type == 1 && o.Address == 41).Description);
        Assert.Contains(plan.Hardware!.RemovedOperandRows, r => r.ElementId == ConfigId && r.IoId == 0);
        Assert.DoesNotContain(plan.Issues, i => i.Severity == ToolIssueSeverity.Warning);
    }

    [Fact]
    public void Plan_HscAndReloadOnSameInput_IsConflictError()
    {
        // [INTENCJA I POWÓD DZIAŁANIA]
        // REF hw04: Build All w VisiLogic odrzuca HSC (kanał 1) i HSC z przeładowaniem (kanał 7) na wejściu 0 (DestOperand 0).
        const string json = """
            {"hardware":{"memoryLinked":[
              {"position":0,"ioGeneralIndex":1,"mode":"Counter","operands":["MI 30"]},
              {"position":0,"ioGeneralIndex":7,"mode":"5","operands":["MI 30","MI 31","MB 40","MB 41"]}]}}
            """;

        var plan = Plan(json, Snapshot());

        Assert.True(plan.HasErrors);
        var conflict = Assert.Single(plan.Issues, i => i.Code == ProjectIssueCodes.HardwareIoConflict);
        Assert.Equal(ToolIssueSeverity.Error, conflict.Severity);
        Assert.Contains("channel 1", conflict.Message, StringComparison.Ordinal);
        Assert.Contains("channel 7", conflict.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Plan_NewAssignmentOnInputUsedByBaseChannel_IsConflictError()
    {
        const string json = """
            {"hardware":{"memoryLinked":[{"position":0,"ioGeneralIndex":2,"mode":7,"operands":["MI 32"]}]}}
            """;

        var plan = Plan(json, Snapshot(extraRows: [Assignment(ConfigId, 0, 5, 5, 1, 30)]));

        Assert.True(plan.HasErrors);
        Assert.Equal(ToolIssueSeverity.Error, Assert.Single(plan.Issues, i => i.Code == ProjectIssueCodes.HardwareIoConflict).Severity);
    }

    [Fact]
    public void Plan_PwmAndStepperOnSameOutput_IsConflictError()
    {
        // [INTENCJA I POWÓD DZIAŁANIA]
        // REF hw05: PWM (kanał 11) i sterowanie krokowe (kanał 16) TA24 na wyjściu 0 (DestOperand 0).
        const string json = """
            {"hardware":{"memoryLinked":[
              {"position":0,"ioGeneralIndex":11,"mode":"21","operands":["MI 50","MI 51","MB 52"]},
              {"position":0,"ioGeneralIndex":16,"mode":"22","operands":["MI 55","MI 56","MB 57","MDW 58","MDW 59"]}]}}
            """;

        var plan = Plan(json, Snapshot(config: "V350-35-TA24", inputs: 12, outputs: 10));

        Assert.True(plan.HasErrors);
        var conflict = Assert.Single(plan.Issues, i => i.Code == ProjectIssueCodes.HardwareIoConflict);
        Assert.Contains("output no. 0", conflict.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Plan_PwmOnDifferentOutputs_HasNoConflict()
    {
        const string json = """
            {"hardware":{"memoryLinked":[
              {"position":0,"ioGeneralIndex":11,"mode":"21","operands":["MI 50","MI 51","MB 52"]},
              {"position":0,"ioGeneralIndex":12,"mode":"21","operands":["MI 60","MI 61","MB 62"]}]}}
            """;

        var plan = Plan(json, Snapshot(config: "V350-35-TA24", inputs: 12, outputs: 10));

        Assert.False(plan.HasErrors);
        Assert.False(Has(plan, ProjectIssueCodes.HardwareIoConflict));
    }

    [Fact]
    public void Plan_ChannelAssignedTwiceInBase_IsWarningAndManifestFixesIt()
    {
        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Ten sam kanał dwa razy w manifeście odrzuca już Resolve; tu dwa IOID jednego kanału pochodzą z pliku bazowego.
        var snapshot = Snapshot(extraRows:
        [
            Assignment(ConfigId, 0, 3, 12, 5, 7),
            Assignment(ConfigId, 1, 3, 13, 5, 8),
        ]);

        var untouched = Plan("""{"hardware":{"memoryLinked":[{"position":0,"ioGeneralIndex":6,"mode":12,"operands":["MI 9"]}]}}""", snapshot);
        var fixedByManifest = Plan("""{"hardware":{"memoryLinked":[{"position":0,"ioGeneralIndex":5,"mode":12,"operands":["MI 7"]}]}}""", snapshot);

        Assert.False(untouched.HasErrors);
        var warning = Assert.Single(untouched.Issues, i => i.Code == ProjectIssueCodes.HardwareIoConflict);
        Assert.Equal(ToolIssueSeverity.Warning, warning.Severity);
        Assert.Contains("Channel 5", warning.Message, StringComparison.Ordinal);
        Assert.False(fixedByManifest.HasErrors);
        Assert.False(Has(fixedByManifest, ProjectIssueCodes.HardwareIoConflict));
    }

    [Fact]
    public void Plan_ConflictAlreadyInBaseAndUntouched_IsWarning()
    {
        const string json = """
            {"hardware":{"memoryLinked":[{"position":0,"ioGeneralIndex":5,"mode":12,"operands":["MI 7"]}]}}
            """;
        var snapshot = Snapshot(extraRows:
        [
            Assignment(ConfigId, 0, 5, 5, 1, 30),
            Assignment(ConfigId, 1, 7, 5, 7, 30),
        ]);

        var plan = Plan(json, snapshot);

        Assert.False(plan.HasErrors);
        Assert.Equal(ToolIssueSeverity.Warning, Assert.Single(plan.Issues, i => i.Code == ProjectIssueCodes.HardwareIoConflict).Severity);
    }

    [Fact]
    public void Plan_MemoryLinkedWrongOperandCount_IsError()
    {
        const string json = """
            {"hardware":{"memoryLinked":[{"position":0,"ioGeneralIndex":5,"mode":12,"operands":["MI 7","MI 8"]}]}}
            """;

        var plan = Plan(json, Snapshot());

        Assert.True(plan.HasErrors);
        Assert.True(Has(plan, ProjectIssueCodes.HardwareOperandsInvalid));
    }

    [Fact]
    public void Plan_MemoryLinkedOperandTypeOutsideEnableTypes_IsError()
    {
        const string json = """
            {"hardware":{"memoryLinked":[{"position":0,"ioGeneralIndex":11,"mode":21,"operands":["MI 10","MI 11","MI 12"]}]}}
            """;

        var plan = Plan(json, Snapshot(config: "V350-35-TA24", outputs: 10));

        Assert.True(plan.HasErrors);
        Assert.True(Has(plan, ProjectIssueCodes.HardwareOperandsInvalid));
    }

    [Fact]
    public void Plan_FilterOnElementWithoutFilter_IsError()
    {
        const string json = """
            {"hardware":{"memoryLinked":[{"position":1,"ioGeneralIndex":1,"mode":"0-10V","operands":["MI 5"],"filter":2}]}}
            """;

        var plan = Plan(json, Snapshot(modules: [Module(3, "IO-AI4-AO2", 1)]));

        Assert.True(plan.HasErrors);
        Assert.True(Has(plan, ProjectIssueCodes.HardwareOperandsInvalid));
    }

    [Fact]
    public void Plan_ModeOutsideAvailableOptions_IsError()
    {
        const string numeric = """{"hardware":{"memoryLinked":[{"position":0,"ioGeneralIndex":5,"mode":99,"operands":["MI 7"]}]}}""";
        const string unknownName = """{"hardware":{"memoryLinked":[{"position":0,"ioGeneralIndex":5,"mode":"nieznany","operands":["MI 7"]}]}}""";

        Assert.True(Has(Plan(numeric, Snapshot()), ProjectIssueCodes.HardwareModeInvalid));
        Assert.True(Has(Plan(unknownName, Snapshot()), ProjectIssueCodes.HardwareModeInvalid));
    }

    [Fact]
    public void Plan_UnknownModel_IsError()
    {
        var plan = Plan("""{"hardware":{"modules":[{"position":1,"model":"NIE-MA-TAKIEGO"}]}}""", Snapshot());

        Assert.True(plan.HasErrors);
        Assert.True(Has(plan, ProjectIssueCodes.HardwareModelUnknown));
    }

    [Fact]
    public void Plan_DuplicateOrOutOfRangeModulePosition_IsError()
    {
        const string duplicate = """{"hardware":{"modules":[{"position":1,"model":"IO-DI8-TO8"},{"position":1,"model":"IO-AI4-AO2"}]}}""";
        const string outOfRange = """{"hardware":{"modules":[{"position":9,"model":"IO-DI8-TO8"}]}}""";

        Assert.True(Has(Plan(duplicate, Snapshot()), ProjectIssueCodes.HardwarePositionInvalid));
        Assert.True(Has(Plan(outOfRange, Snapshot()), ProjectIssueCodes.HardwarePositionInvalid));
    }

    [Fact]
    public void Plan_ChangeModeOfExistingChannel_UsesNewIoIdAndRemovesOldRows()
    {
        const string json = """
            {"hardware":{"memoryLinked":[{"position":0,"ioGeneralIndex":5,"mode":14,"operands":["MI 5"]}]}}
            """;

        var plan = Plan(json, Snapshot(extraRows: [Assignment(ConfigId, 3, 3, 12, 5, 5)]));

        Assert.False(plan.HasErrors);
        Assert.Contains(plan.Hardware!.RemovedOperandRows, r => r.ElementId == ConfigId && r.IoId == 3);
        var row = Assert.Single(plan.Hardware.InsertedOperandRows);
        Assert.Equal(4, row.IoId);
        Assert.Equal(14, row.IoType);
    }

    [Fact]
    public void Plan_RemoveModuleWithAssignments_WarnsAndRemovesElement()
    {
        var snapshot = Snapshot(
            modules: [Module(3, "IO-AI4-AO2", 1)],
            extraRows: [Assignment(3, 0, 3, 12, 1, 5)]);

        var plan = Plan("""{"hardware":{"modules":[{"position":1,"remove":true}]}}""", snapshot);

        Assert.False(plan.HasErrors);
        Assert.Equal(3, Assert.Single(plan.Hardware!.RemovedElementIds));
        Assert.True(Has(plan, ProjectIssueCodes.HardwareAssignmentsRemoved));
        Assert.Equal(1, plan.Stats.HardwareModulesRemoved);
    }

    [Fact]
    public void Plan_WithoutCatalog_IsError()
    {
        var plan = ProjectPlanner.Plan(
            Manifest("""{"hardware":{"modules":[{"position":1,"model":"IO-DI8-TO8"}]}}"""),
            Snapshot(),
            new ProjectPlanOptions(CanCreateFunctions: true, IsTemplateMode: false));

        Assert.True(plan.HasErrors);
        Assert.Null(plan.Hardware);
    }

    [Fact]
    public void Plan_ManifestWithoutHardware_LeavesHardwareUntouched()
    {
        var plan = ProjectPlanner.Plan(
            Manifest("""{"operands":[{"address":"MB 100","description":"Test"}]}"""),
            Snapshot());

        Assert.Null(plan.Hardware);
        Assert.False(plan.Stats.HardwareIoConfigurationChanged);
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Snapshot projektu bez snap-in (np. V-570): tylko wiersz jednostki, bez GeneralType 2 i bez operandów sprzętowych.
    private static ProjectSnapshot UnitOnlySnapshot(bool withUnit = true) => new()
    {
        MaxStripId = 100,
        MaxElementId = 500,
        MaxRiseFallId = 10,
        MaxFuncId = 7,
        MaxHmiElementId = 300,
        MaxPageId = 4,
        MaxTrendId = 2,
        MaxGuid = 1000,
        Pt58Length = 24,
        HwElements = withUnit ? new List<SnapshotHwElement> { new(UnitId, 1, "V-570", -1, -1) } : new List<SnapshotHwElement>(),
        HwOperands = new List<SnapshotHwOperand>(),
    };

    [Fact]
    public void Plan_UnitWithoutIoConfigurationRow_InsertsSnapInElement()
    {
        var plan = Plan("""{"hardware":{"ioConfiguration":"V200-18-E3B"}}""", UnitOnlySnapshot());

        Assert.False(plan.HasErrors);
        Assert.False(Has(plan, ProjectIssueCodes.HardwareBaseMissing));
        Assert.True(plan.Stats.HardwareIoConfigurationChanged);
        var element = Assert.Single(plan.Hardware!.InsertedElements);
        Assert.Equal(2, element.GeneralType);
        Assert.Equal("V200-18-E3B", element.Model);
        Assert.Equal(-1, element.RailIndex);
        Assert.Equal(-1, element.Position);
        Assert.Empty(plan.Hardware.RemovedElementIds);
        var inputs = plan.Hardware.InsertedOperandRows.Where(r => r.OperandType == TypeInput).Select(r => r.Address).Order().ToList();
        var outputs = plan.Hardware.InsertedOperandRows.Where(r => r.OperandType == TypeOutput).Select(r => r.Address).Order().ToList();
        Assert.Equal(Enumerable.Range(0, 18).ToList(), inputs);
        Assert.Equal(Enumerable.Range(0, 17).ToList(), outputs);
        Assert.All(plan.Hardware.InsertedOperandRows, r => Assert.Equal(-1, r.IoId));
        Assert.Contains(plan.Issues, i => i.Code == ProjectIssueCodes.HardwareInfo && i.Message.Contains("without a snap-in", StringComparison.Ordinal));
    }

    [Fact]
    public void Plan_UnitWithoutIoConfigurationRow_MemoryLinkedAtPositionZeroWithoutIoConfiguration_IsError()
    {
        const string json = """
            {"hardware":{"memoryLinked":[{"position":0,"ioGeneralIndex":5,"mode":12,"operands":["MI 7"]}]}}
            """;

        var plan = Plan(json, UnitOnlySnapshot());

        Assert.True(plan.HasErrors);
        Assert.Contains(
            plan.Issues,
            i => i.Code == ProjectIssueCodes.HardwareChannelUnknown && i.Message.Contains("hardware.ioConfiguration", StringComparison.Ordinal));
    }

    [Fact]
    public void Plan_ProjectWithoutUnitRow_ReportsBaseMissing()
    {
        var plan = Plan("""{"hardware":{"ioConfiguration":"V200-18-E3B"}}""", UnitOnlySnapshot(withUnit: false));

        Assert.True(plan.HasErrors);
        var issue = Assert.Single(plan.Issues, i => i.Code == ProjectIssueCodes.HardwareBaseMissing);
        Assert.Contains("unit", issue.Message, StringComparison.Ordinal);
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Katalog szablonów nie jest kopiowany do wyniku testów; szukamy go w górę drzewa, jak ExampleFiles szuka examples/.
    private static string RepositoryCatalogDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "VisiLogicGenerators.Cli", "templates", "hwcfg");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(
            $"Nie znaleziono src/VisiLogicGenerators.Cli/templates/hwcfg powyżej {AppContext.BaseDirectory}.");
    }
}
