using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Tests;

public sealed class ProjectPlannerTests
{
    private const string Sub = """
        {"subroutines":[{"definition":{"name":"Nowa","operands":[{"address":"MB 20","description":"Zadanie"}],
          "rungs":[{"elements":[{"type":"contact","kind":"no","operand":"MB 20"}],
                    "output":{"type":"coil","kind":"direct","operand":"MB 22"}}]}}]}
        """;

    private static ProjectSnapshot Snapshot(HashSet<(int Type, int Address)>? written = null) =>
        Snapshot(written, PlcDbImage.Empty, null);

    private static ProjectSnapshot Snapshot(HashSet<(int Type, int Address)>? written, PlcDbImage? dataTables, string? problem) => new()
    {
        DataTables = dataTables,
        DataTablesProblem = problem,
        WrittenOperands = written ?? [],
        MaxStripId = 100,
        MaxElementId = 500,
        MaxRiseFallId = 10,
        MaxFuncId = 7,
        MaxHmiElementId = 300,
        MaxPageId = 4,
        MaxTrendId = 2,
        MaxGuid = 1000,
        Functions = [new SnapshotFunction(3, "Istniejaca", 3), new SnapshotFunction(7, "Inna", 3)],
        Operands = [new SnapshotOperand(1, 100, "Stary opis")],
        Pt58Length = 24,
    };

    private static ResolvedProjectManifest Manifest(string json) => ProjectManifest.Parse(json).Resolve(AppContext.BaseDirectory);

    private static bool Has(ProjectPlan plan, string code) => plan.Issues.Any(i => i.Code == code);

    [Fact]
    public void Plan_NewAndExistingOperands_AreClassified()
    {
        var plan = ProjectPlanner.Plan(
            Manifest("""{"operands":[{"address":"MB 100","description":"Nowy opis"},{"address":"MB 101","description":"Calkiem nowy"}]}"""),
            Snapshot());

        Assert.False(plan.HasErrors);
        Assert.Equal(1, plan.Stats.OperandsAdded);
        Assert.Equal(1, plan.Stats.OperandsUpdated);
        Assert.True(Has(plan, ProjectIssueCodes.DescriptionOverwritten));
    }

    [Fact]
    public void Plan_NewSubroutine_GetsNextFuncIdAndGuidsAndReturnStripLast()
    {
        var plan = ProjectPlanner.Plan(Manifest(Sub), Snapshot());

        Assert.False(plan.HasErrors);
        var function = Assert.Single(plan.Functions, f => f.IsNew);
        Assert.Equal(8, function.FuncId);
        Assert.Equal(1001, function.Guid);
        Assert.Equal(1002, function.DataGuid);
        Assert.True(function.Strips[^1].IsReturn);
        Assert.Equal(function.Strips.Count, function.Strips[^1].SeqNum);
        Assert.Equal(101, function.Strips[0].StripId);
        Assert.True(plan.AddsFunction);
    }

    [Fact]
    public void Plan_WithoutCom_ExportsSubroutineInsteadOfWritingFunction()
    {
        var plan = ProjectPlanner.Plan(Manifest(Sub), Snapshot(), new ProjectPlanOptions(CanCreateFunctions: false, IsTemplateMode: false));

        Assert.False(plan.HasErrors);
        Assert.Empty(plan.Functions);
        Assert.Single(plan.SubroutineExports);
        Assert.True(Has(plan, ProjectIssueCodes.SubroutineExported));
        Assert.Equal(1, plan.Stats.SubroutinesExported);
    }

    [Fact]
    public void Plan_SubroutineNameAlreadyInProject_IsError()
    {
        const string json = """
            {"subroutines":[{"definition":{"name":"Istniejaca",
              "rungs":[{"elements":[{"type":"contact","kind":"no","operand":"MB 1"}],"output":{"type":"coil","kind":"direct","operand":"MB 2"}}]}}]}
            """;

        var plan = ProjectPlanner.Plan(Manifest(json), Snapshot());

        Assert.True(plan.HasErrors);
        Assert.True(Has(plan, ProjectIssueCodes.SubroutineExists));
    }

    [Fact]
    public void Plan_AppendToMissingSubroutine_IsError()
    {
        const string json = """
            {"append":[{"subroutine":"Brak","rungs":[{"elements":[{"type":"contact","kind":"no","operand":"MB 1"}],"output":{"type":"coil","kind":"direct","operand":"MB 2"}}]}]}
            """;

        var plan = ProjectPlanner.Plan(Manifest(json), Snapshot());

        Assert.True(plan.HasErrors);
    }

    [Fact]
    public void Plan_AppendToExistingSubroutine_UsesHighSequenceAndNoReturnStrip()
    {
        const string json = """
            {"append":[{"subroutine":"Istniejaca","rungs":[{"elements":[{"type":"contact","kind":"no","operand":"MB 1"}],"output":{"type":"coil","kind":"direct","operand":"MB 2"}}]}]}
            """;

        var plan = ProjectPlanner.Plan(Manifest(json), Snapshot());

        Assert.False(plan.HasErrors);
        var function = Assert.Single(plan.Functions);
        Assert.False(function.IsNew);
        Assert.Equal(3, function.FuncId);
        Assert.All(function.Strips, s => Assert.False(s.IsReturn));
        Assert.Equal(ProjectPlanner.AppendSequenceBase + 1, function.Strips[0].SeqNum);
        Assert.Equal(1, plan.Stats.RungsAppended);
    }

    [Fact]
    public void Plan_Trend_GetsSequentialIdsAndCurves()
    {
        const string json = """
            {"trends":[{"name":"T1","samplingInterval":10,"historyPoints":100,"eraseHistory":"MB 120","curves":[{"name":"A","operand":"MI 1"},{"name":"B","operand":"MI 2"}]}]}
            """;

        var plan = ProjectPlanner.Plan(Manifest(json), Snapshot());

        Assert.False(plan.HasErrors);
        var trend = Assert.Single(plan.Trends);
        Assert.Equal(3, trend.TrendId);
        Assert.Equal(2, trend.Curves.Count);
        Assert.Equal(120, trend.EraseHistoryAddress);
        Assert.Equal(0, trend.DescriptionOperandType);
        Assert.Equal(0, trend.DescriptionOperandAddress);
        Assert.False(Has(plan, ProjectIssueCodes.TrendLegacyRunKey));
    }

    [Fact]
    public void Plan_TrendWithLegacyRunKey_ReportsWarning()
    {
        const string json = """
            {"trends":[{"name":"T1","samplingInterval":10,"historyPoints":100,"run":"MB 120","curves":[{"name":"A","operand":"MI 1"}]}]}
            """;

        var plan = ProjectPlanner.Plan(Manifest(json), Snapshot());

        Assert.False(plan.HasErrors);
        Assert.True(Has(plan, ProjectIssueCodes.TrendLegacyRunKey));
        Assert.Equal(120, Assert.Single(plan.Trends).EraseHistoryAddress);
    }

    [Fact]
    public void Plan_TrendWithDescriptionOperand_PlansMiTypeAndAddress()
    {
        const string json = """
            {"trends":[{"name":"T1","samplingInterval":10,"historyPoints":100,"eraseHistory":"MB 120","descriptionOperand":"MI 112","curves":[{"name":"A","operand":"MI 1"}]}]}
            """;

        var plan = ProjectPlanner.Plan(Manifest(json), Snapshot());

        Assert.False(plan.HasErrors);
        var trend = Assert.Single(plan.Trends);
        Assert.Equal(3, trend.DescriptionOperandType);
        Assert.Equal(112, trend.DescriptionOperandAddress);
    }

    [Fact]
    public void Plan_TrendHistoryOverLimit_IsReported()
    {
        const string json = """
            {"trendHistoryLimit":100,
             "trends":[{"name":"T1","samplingInterval":10,"historyPoints":100,"eraseHistory":"MB 120","curves":[{"name":"A","operand":"MI 1"},{"name":"B","operand":"MI 2"}]}]}
            """;

        var plan = ProjectPlanner.Plan(Manifest(json), Snapshot());

        Assert.True(Has(plan, ProjectIssueCodes.TrendHistoryLimit));
    }

    [Fact]
    public void Plan_DisplayReferencingUnknownTrend_IsError()
    {
        const string json = """
            {"displays":{"definition":{"displays":[{"name":"E1","elements":[
              {"type":"trend","x":0,"y":0,"width":200,"height":100,"operand":1,"trend":"Brak"}]}]}}}
            """;

        var plan = ProjectPlanner.Plan(Manifest(json), Snapshot());

        Assert.True(plan.HasErrors);
        Assert.True(Has(plan, ProjectIssueCodes.TrendReference));
    }

    private const string TrendDisplay = """
        {"trends":[{"name":"T1","samplingInterval":10,"historyPoints":100,"eraseHistory":"MB 120","curves":[CURVES]}],
         "displays":{"definition":{"displays":[{"name":"E1","elements":[
           {"type":"trend","x":0,"y":0,"width":240,"height":160,"operand":1,"trend":"T1"}]}]}}}
        """;

    private static ProjectPlanOptions TrendOptions(byte[] template) =>
        new(CanCreateFunctions: true, IsTemplateMode: false, TrendBagTemplate: template);

    [Fact]
    public void Plan_TrendElement_UsesVisiLogicBagKeys()
    {
        var template = File.ReadAllBytes(TemplatePath("trend_propertybag.bin"));
        var json = TrendDisplay.Replace("CURVES", """{"name":"A","operand":"MI 1"},{"name":"B","operand":"MI 2"}""", StringComparison.Ordinal);

        var plan = ProjectPlanner.Plan(Manifest(json), Snapshot(), TrendOptions(template));

        Assert.False(Has(plan, ProjectIssueCodes.TrendBagTemplate));
        var element = Assert.Single(plan.Elements, e => e.Spec.Bag == HmiBagKind.Trend);
        var bag = HmiPropertyBag.Parse(HmiPropertyBag.Rewrite(template, element.Spec.BagInts, element.Spec.BagTexts)).ToDictionary(p => p.Name);
        Assert.Equal<int?>(3, bag["trendid"].IntValue);
        Assert.Equal<int?>(2, bag["listcount"].IntValue);
        Assert.Equal<int?>(17, bag["curveid_1"].IntValue);
        Assert.Equal("B", bag["name_2"].TextValue);
    }

    [Fact]
    public void Plan_TrendElementWithMoreCurvesThanTemplate_IsError()
    {
        var template = File.ReadAllBytes(TemplatePath("trend_propertybag.bin"));
        var curves = string.Join(",", Enumerable.Range(1, ProjectPlanner.MaxBagCurves + 1).Select(i => $$"""{"name":"K{{i}}","operand":"MI {{i}}"}"""));
        var json = TrendDisplay.Replace("CURVES", curves, StringComparison.Ordinal);

        var plan = ProjectPlanner.Plan(Manifest(json), Snapshot(), TrendOptions(template));

        Assert.True(Has(plan, ProjectIssueCodes.TrendBagTemplate));
    }

    private static string TemplatePath(string fileName) => HmiDisplayTests.TemplatePath(fileName);

    [Fact]
    public void Plan_Displays_GetNextPageIdAndElementIds()
    {
        const string json = """
            {"displays":{"definition":{"displays":[{"name":"E1","elements":[
              {"type":"label","x":0,"y":0,"width":100,"height":20,"text":"A"},
              {"type":"numeric","x":0,"y":30,"width":100,"height":20,"operand":10}]}]}}}
            """;

        var plan = ProjectPlanner.Plan(Manifest(json), Snapshot());

        Assert.False(plan.HasErrors);
        var page = Assert.Single(plan.Displays);
        Assert.Equal(5, page.Id);
        Assert.Equal(2, plan.Elements.Count);
        Assert.Equal(301, plan.Elements.Min(e => e.Id));
    }

    [Fact]
    public void Plan_DataTables_AreCarriedAndIssueInfoIsNotError()
    {
        var plan = ProjectPlanner.Plan(
            ProjectManifest.Load(ExampleFiles.Path("project-manifest.json")).Resolve(Path.GetDirectoryName(ExampleFiles.Path("project-manifest.json"))!),
            Snapshot(),
            new ProjectPlanOptions(CanCreateFunctions: false, IsTemplateMode: false));

        Assert.Equal(1, plan.Stats.DataTables);
        Assert.False(Has(plan, ProjectIssueCodes.DataTablesNotWritable));
        Assert.False(Has(plan, ProjectIssueCodes.DataTableNameExists));
        var written = Assert.Single(plan.Issues, i => i.Code == ProjectIssueCodes.DataTablesWritten);
        Assert.Equal(ToolIssueSeverity.Info, written.Severity);
        Assert.NotNull(plan.DataTablesImage);
    }

    private static string DataTableManifest(string name, string type, string extra = "", string cell = "1") =>
        $$"""
        {"dataTables":{"definition":{"tables":[{"name":"{{name}}","rows":1,{{extra}}
          "columns":[{"name":"C","type":"{{type}}"}],"data":[[{{cell}}]] } ] } } }
        """;

    [Fact]
    public void Plan_DataTableNameTaken_IsError()
    {
        var first = ProjectPlanner.Plan(Manifest(DataTableManifest("Recipes", "Integer")), Snapshot());
        var snapshot = Snapshot(null, first.DataTablesImage, null);

        var plan = ProjectPlanner.Plan(Manifest(DataTableManifest("RECIPES", "Integer")), snapshot);

        Assert.True(Has(plan, ProjectIssueCodes.DataTableNameExists));
        Assert.Null(plan.DataTablesImage);
    }

    [Fact]
    public void Plan_DataTablesUnreadableOrUInt16_IsError()
    {
        var unreadable = ProjectPlanner.Plan(
            Manifest(DataTableManifest("T", "Integer")),
            Snapshot(null, null, "damaged"));
        var unsigned = ProjectPlanner.Plan(Manifest(DataTableManifest("T", "UInt16")), Snapshot());

        Assert.True(Has(unreadable, ProjectIssueCodes.DataTablesNotWritable));
        Assert.True(Has(unsigned, ProjectIssueCodes.DataTablesNotWritable));
        Assert.Null(unsigned.DataTablesImage);
    }

    [Theory]
    [InlineData("Integer", "\"readOnly\":true,", "1")]
    [InlineData("Timer", "", "500")]
    public void Plan_DataTableSettings_ReportWarning(string type, string extra, string cell)
    {
        var plan = ProjectPlanner.Plan(Manifest(DataTableManifest("T", type, extra, cell)), Snapshot());

        Assert.False(plan.HasErrors);
        var issue = Assert.Single(plan.Issues, i => i.Code == ProjectIssueCodes.DataTableSettingAdjusted);
        Assert.Equal(ToolIssueSeverity.Warning, issue.Severity);
    }

    [Fact]
    public void Plan_ExampleManifest_InBaseMode_HasNoErrors()
    {
        var path = ExampleFiles.Path("project-manifest.json");

        var plan = ProjectPlanner.Plan(ProjectManifest.Load(path).Resolve(Path.GetDirectoryName(path)!), Snapshot());

        Assert.DoesNotContain(plan.Issues, i => i.Severity == ToolIssueSeverity.Error);
        Assert.Equal(2, plan.Stats.DisplaysAdded);
        Assert.Equal(1, plan.Stats.TrendsAdded);
    }

    [Fact]
    public void Plan_StartupDisplayInBaseMode_IsError()
    {
        const string json = """
            {"displays":{"definition":{"displays":[{"name":"E1","startup":true,"elements":[
              {"type":"label","x":0,"y":0,"width":100,"height":20,"text":"A"}]}]}}}
            """;

        var plan = ProjectPlanner.Plan(Manifest(json), Snapshot());

        Assert.True(Has(plan, ProjectIssueCodes.StartupInBase));
    }

    private static readonly ProjectPlanOptions TemplateOptions = new(CanCreateFunctions: true, IsTemplateMode: true);

    private const string AppendToMain = """
        {"append":[{"subroutine":"! Main Routine","rungs":[{"elements":[{"type":"contact","kind":"no","operand":"MB 1"}],"output":{"type":"coil","kind":"direct","operand":"MB 2"}}]}]}
        """;

    // Every jump has a button with the same MB bit on its screen (required by HmiPlanner.Validate).
    private const string TwoDisplays = """
        {"displays":{"definition":{"displays":[
          {"name":"S1","startup":true,"elements":[
             {"type":"label","x":0,"y":0,"width":100,"height":20,"text":"A"},
             {"type":"button","x":5,"y":210,"width":100,"height":26,"text":"Start","operand":40},
             {"type":"button","x":110,"y":210,"width":100,"height":26,"text":"Dalej","operand":41}],
           "jumps":[{"touch":40,"target":1},{"touch":41,"target":2}]},
          {"name":"S2","elements":[
             {"type":"label","x":0,"y":0,"width":100,"height":20,"text":"B"},
             {"type":"button","x":5,"y":210,"width":100,"height":26,"text":"Start","operand":42}],
           "jumps":[{"touch":42,"target":1}]}]}}}
        """;

    // Template: startup page (Id 1, Guid 2) and ! Main Routine with empty rungs 11, 12, a rung with element 13 and Return Strip 14.
    private static ProjectSnapshot TemplateSnapshot(int startupElements = 0, IReadOnlyList<SnapshotStrip>? strips = null, int mainType = 2) => new()
    {
        MaxStripId = 100,
        MaxElementId = 500,
        MaxHmiElementId = 300,
        MaxPageId = 1,
        MaxGuid = 1000,
        Functions = [new SnapshotFunction(1, "! Main Routine", mainType)],
        Pages = [new SnapshotPage(1, "! Start-Up Display", 2, 1) { ElementCount = startupElements }],
        Strips = strips ??
        [
            new SnapshotStrip(11, 1, 1, false, "", "", 1),
            new SnapshotStrip(12, 1, 2, false, "\0", " ", 1),
            new SnapshotStrip(13, 1, 3, false, "", "", 1),
            new SnapshotStrip(14, 1, 4, true, "", "", 1),
        ],
        Elements = [new SnapshotElement(1, 13, 1, 0, 0, 1, 1, 0)],
    };

    [Fact]
    public void Plan_TemplateStartupDisplay_TakesOverEmptyStartupPage()
    {
        var plan = ProjectPlanner.Plan(Manifest(TwoDisplays), TemplateSnapshot(), TemplateOptions);

        Assert.False(plan.HasErrors);
        Assert.True(plan.StartupReplaced);
        var startup = plan.Displays[0];
        Assert.True(startup.ReplacesExisting);
        Assert.True(startup.IsStartUp);
        Assert.Equal(1, startup.Id);
        Assert.Equal(2, startup.Guid);
        Assert.Equal(1, startup.ModuleId);
        var second = plan.Displays[1];
        Assert.False(second.ReplacesExisting);
        Assert.Equal(2, second.Id);
        Assert.NotEqual(startup.Guid, second.Guid);
        Assert.DoesNotContain(plan.Elements, e => e.Guid == second.Guid);
        Assert.Contains(plan.Operands, o => o.Type == 30 && o.Address == 1 && o.IsNew);
    }

    [Fact]
    public void Plan_TemplateStartupDisplay_MapsJumpsThroughPageIds()
    {
        var plan = ProjectPlanner.Plan(Manifest(TwoDisplays), TemplateSnapshot(), TemplateOptions);

        Assert.Contains(plan.Jumps, j => j.PageNum == 1 && j.DispOpAddress == 1);
        Assert.Contains(plan.Jumps, j => j.PageNum == 1 && j.DispOpAddress == 2);
        Assert.Contains(plan.Jumps, j => j.PageNum == 2 && j.DispOpAddress == 1);
    }

    [Fact]
    public void Plan_TemplateStartupDisplay_NotTakenOverInBaseMode()
    {
        var plan = ProjectPlanner.Plan(Manifest(TwoDisplays), TemplateSnapshot());

        Assert.True(Has(plan, ProjectIssueCodes.StartupInBase));
        Assert.False(plan.StartupReplaced);
        Assert.DoesNotContain(plan.Displays, d => d.ReplacesExisting);
    }

    [Fact]
    public void Plan_TemplateStartupExample_InTemplateMode_HasNoErrors()
    {
        var path = ExampleFiles.Path("project-template-startup.json");

        var plan = ProjectPlanner.Plan(ProjectManifest.Load(path).Resolve(Path.GetDirectoryName(path)!), TemplateSnapshot(), TemplateOptions);

        Assert.DoesNotContain(plan.Issues, i => i.Severity == ToolIssueSeverity.Error);
        Assert.True(plan.StartupReplaced);
        Assert.Equal(2, plan.EmptyRungsRemoved);
        Assert.Equal(2, plan.Stats.DisplaysAdded);
    }

    [Fact]
    public void Plan_TemplateWithoutStartupFlag_AddsAllDisplaysAsNewPages()
    {
        const string json = """
            {"displays":{"definition":{"displays":[{"name":"E1","elements":[
              {"type":"label","x":0,"y":0,"width":100,"height":20,"text":"A"}]}]}}}
            """;

        var plan = ProjectPlanner.Plan(Manifest(json), TemplateSnapshot(), TemplateOptions);

        Assert.False(plan.HasErrors);
        Assert.False(plan.StartupReplaced);
        Assert.Equal(2, Assert.Single(plan.Displays).Id);
    }

    [Fact]
    public void Plan_TemplateWithTwoStartupDisplays_IsError()
    {
        var resolved = Manifest(TwoDisplays);
        var all = resolved.Displays!.Specs.Select(s => s with { IsStartUp = true }).ToList();
        resolved = resolved with { Displays = new ResolvedDisplays(all, resolved.Displays.TrendNames, HmiScreen.Default, false) };

        var plan = ProjectPlanner.Plan(resolved, TemplateSnapshot(), TemplateOptions);

        Assert.True(Has(plan, ProjectIssueCodes.MultipleStartup));
        Assert.False(plan.StartupReplaced);
    }

    [Fact]
    public void Plan_TemplateStartupPageWithElements_IsError()
    {
        var plan = ProjectPlanner.Plan(Manifest(TwoDisplays), TemplateSnapshot(startupElements: 3), TemplateOptions);

        Assert.True(Has(plan, ProjectIssueCodes.StartupNotEmpty));
        Assert.False(plan.StartupReplaced);
    }

    [Fact]
    public void Plan_TemplateAppend_RemovesOnlyEmptyNonReturnStrips()
    {
        var plan = ProjectPlanner.Plan(Manifest(AppendToMain), TemplateSnapshot(), TemplateOptions);

        Assert.False(plan.HasErrors);
        var function = Assert.Single(plan.Functions);
        Assert.Equal(new[] { 11, 12 }, function.RemovedStripIds!.ToArray());
        Assert.Equal(2, plan.EmptyRungsRemoved);
        var info = Assert.Single(plan.Issues, i => i.Code == ProjectIssueCodes.EmptyRungsRemoved);
        Assert.Equal(ToolIssueSeverity.Info, info.Severity);
        Assert.Contains("2 empty template rungs", info.Message);
    }

    [Fact]
    public void Plan_BaseModeAppend_DoesNotRemoveEmptyStrips()
    {
        var plan = ProjectPlanner.Plan(Manifest(AppendToMain), TemplateSnapshot());

        var function = Assert.Single(plan.Functions);
        Assert.Null(function.RemovedStripIds);
        Assert.Equal(0, plan.EmptyRungsRemoved);
        Assert.False(Has(plan, ProjectIssueCodes.EmptyRungsRemoved));
    }

    [Fact]
    public void Plan_TemplateAppend_KeepsStripsWithCommentOrLabel()
    {
        var strips = new[]
        {
            new SnapshotStrip(11, 1, 1, false, "Opis", "", 1),
            new SnapshotStrip(12, 1, 2, false, "", "ETYKIETA", 1),
            new SnapshotStrip(14, 1, 3, true, "", "", 1),
        };

        var plan = ProjectPlanner.Plan(Manifest(AppendToMain), TemplateSnapshot(strips: strips), TemplateOptions);

        Assert.Null(Assert.Single(plan.Functions).RemovedStripIds);
        Assert.False(Has(plan, ProjectIssueCodes.EmptyRungsRemoved));
    }

    [Fact]
    public void Plan_TemplateAppend_SkipsStartFunction()
    {
        var plan = ProjectPlanner.Plan(Manifest(AppendToMain), TemplateSnapshot(mainType: 1), TemplateOptions);

        Assert.Null(Assert.Single(plan.Functions).RemovedStripIds);
    }

    [Fact]
    public void Plan_TouchButtonOnBitWrittenByLad_IsWarningOncePerAddress()
    {
        const string json = """
            {"displays":{"definition":{"displays":[{"name":"E1","elements":[
              {"type":"button","x":0,"y":0,"width":100,"height":30,"text":"A","operand":30},
              {"type":"button","x":0,"y":40,"width":100,"height":30,"text":"B","operand":30},
              {"type":"button","x":0,"y":80,"width":100,"height":30,"text":"C","operand":31}]}]}}}
            """;
        var plan = ProjectPlanner.Plan(Manifest(json), Snapshot(written: [(1, 30)]));

        Assert.False(plan.HasErrors);
        var warning = Assert.Single(plan.Issues, i => i.Code == ProjectIssueCodes.TouchWrittenByLad);
        Assert.Equal(ToolIssueSeverity.Warning, warning.Severity);
        Assert.Contains("MB 30", warning.Message);
    }
}
