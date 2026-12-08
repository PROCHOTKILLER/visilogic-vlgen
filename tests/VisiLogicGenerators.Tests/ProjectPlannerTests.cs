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

    private static ProjectSnapshot Snapshot(HashSet<(int Type, int Address)>? written = null) => new()
    {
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
            {"trends":[{"name":"T1","samplingInterval":10,"historyPoints":100,"run":"MB 120","curves":[{"name":"A","operand":"MI 1"},{"name":"B","operand":"MI 2"}]}]}
            """;

        var plan = ProjectPlanner.Plan(Manifest(json), Snapshot());

        Assert.False(plan.HasErrors);
        var trend = Assert.Single(plan.Trends);
        Assert.Equal(3, trend.TrendId);
        Assert.Equal(2, trend.Curves.Count);
        Assert.Equal(120, trend.RunAddress);
    }

    [Fact]
    public void Plan_TrendHistoryOverLimit_IsReported()
    {
        const string json = """
            {"trendHistoryLimit":100,
             "trends":[{"name":"T1","samplingInterval":10,"historyPoints":100,"run":"MB 120","curves":[{"name":"A","operand":"MI 1"},{"name":"B","operand":"MI 2"}]}]}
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
        Assert.DoesNotContain(plan.Issues, i => i.Severity == ToolIssueSeverity.Error && i.Code == ProjectIssueCodes.DataTablesExported);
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
