using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Tests;

// [INTENT AND RATIONALE]
// Tests of the schema feature gate (PRJ042): the planner rejects screens, trends and edge contacts not supported
// by the Compact or Legacy family, and a snapshot without a schema profile behaves as before.
public sealed class ProjectPlannerSchemaTests
{
    private const string EdgeContactManifest = """
        {"subroutines":[{"definition":{"name":"Zbocze","operands":[{"address":"MB 20","description":"Zadanie"}],
          "rungs":[{"elements":[{"type":"contact","kind":"rising","operand":"MB 20"}],
                    "output":{"type":"coil","kind":"direct","operand":"MB 22"}}]}}]}
        """;

    private const string DisplayManifest = """
        {"displays":{"definition":{"displays":[{"name":"E1","elements":[
          {"type":"button","x":0,"y":0,"width":100,"height":30,"text":"A","operand":30}]}]}}}
        """;

    private const string TrendManifest = """
        {"trends":[{"name":"T1","samplingInterval":10,"historyPoints":100,"eraseHistory":"MB 120","curves":[{"name":"A","operand":"MI 1"}]}]}
        """;

    private static readonly (string Table, string Column)[] LegacyColumns =
    [
        ("LdrFunctions", "FuncID"),
        ("LdrStrips", "StripID"),
        ("Pages", "Id"),
        ("HMI_Elements", "ID"),
    ];

    private static readonly (string Table, string Column)[] CompactColumns =
    [
        .. LegacyColumns,
        ("LdrFunctions", "Guid"),
        ("LdrFunctions", "DataGuid"),
        ("DownloadDLUs", "Guid"),
        ("DownloadDLUs", "TopicType"),
        ("RiseFallTbl", "StripID"),
        ("Trends", "TrendID"),
        ("Curves", "CurveID"),
    ];

    private static ProjectSnapshot Snapshot(ProjectSchemaProfile? schema) => new()
    {
        WrittenOperands = new HashSet<(int Type, int Address)>(),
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
        Schema = schema,
    };

    private static ResolvedProjectManifest Manifest(string json) => ProjectManifest.Parse(json).Resolve(AppContext.BaseDirectory);

    private static ProjectSchemaProfile Legacy() => ProjectSchemaProfile.Create(28, LegacyColumns);

    private static ProjectSchemaProfile Compact() => ProjectSchemaProfile.Create(313, CompactColumns);

    private static int CountCode(ProjectPlan plan, string code) => plan.Issues.Count(i => i.Code == code);

    [Fact]
    public void Plan_LegacySchemaWithDisplay_IsPrj042Error()
    {
        var plan = ProjectPlanner.Plan(Manifest(DisplayManifest), Snapshot(Legacy()));

        Assert.True(plan.HasErrors);
        var issue = Assert.Single(plan.Issues, i => i.Code == ProjectIssueCodes.SchemaFeatureUnsupported);
        Assert.Equal(ToolIssueSeverity.Error, issue.Severity);
        Assert.Contains("HMI screens", issue.Message, StringComparison.Ordinal);
        Assert.Equal("displays", issue.Location);
    }

    [Fact]
    public void Plan_LegacySchemaWithTrend_IsPrj042Error()
    {
        var plan = ProjectPlanner.Plan(Manifest(TrendManifest), Snapshot(Legacy()));

        Assert.True(plan.HasErrors);
        Assert.Equal(1, CountCode(plan, ProjectIssueCodes.SchemaFeatureUnsupported));
    }

    [Fact]
    public void Plan_CompactSchemaWithDisplayAndTrend_IsPrj042Error()
    {
        var plan = ProjectPlanner.Plan(Manifest(DisplayManifest), Snapshot(Compact()));
        Assert.Equal(1, CountCode(plan, ProjectIssueCodes.SchemaFeatureUnsupported));

        var trendPlan = ProjectPlanner.Plan(Manifest(TrendManifest), Snapshot(Compact()));
        Assert.Equal(1, CountCode(trendPlan, ProjectIssueCodes.SchemaFeatureUnsupported));
    }

    [Fact]
    public void Plan_LegacySchemaWithEdgeContact_IsPrj042ErrorWithSubroutineName()
    {
        var plan = ProjectPlanner.Plan(Manifest(EdgeContactManifest), Snapshot(Legacy()));

        Assert.True(plan.HasErrors);
        var issue = Assert.Single(plan.Issues, i => i.Code == ProjectIssueCodes.SchemaFeatureUnsupported);
        Assert.Contains("Zbocze", issue.Message + issue.Location, StringComparison.Ordinal);
    }

    [Fact]
    public void Plan_CompactSchemaWithEdgeContact_HasNoPrj042()
    {
        var plan = ProjectPlanner.Plan(Manifest(EdgeContactManifest), Snapshot(Compact()));

        Assert.Equal(0, CountCode(plan, ProjectIssueCodes.SchemaFeatureUnsupported));
        Assert.False(plan.HasErrors);
    }

    [Fact]
    public void Plan_LegacySchemaWithoutRestrictedFeatures_HasNoPrj042()
    {
        const string json = """
            {"operands":[{"address":"MB 100","description":"Nowy"}]}
            """;

        var plan = ProjectPlanner.Plan(Manifest(json), Snapshot(Legacy()));

        Assert.Equal(0, CountCode(plan, ProjectIssueCodes.SchemaFeatureUnsupported));
        Assert.False(plan.HasErrors);
    }

    [Fact]
    public void Plan_NullSchema_KeepsPreviousBehavior()
    {
        foreach (var json in new[] { DisplayManifest, TrendManifest, EdgeContactManifest })
        {
            var plan = ProjectPlanner.Plan(Manifest(json), Snapshot(schema: null));

            Assert.Equal(0, CountCode(plan, ProjectIssueCodes.SchemaFeatureUnsupported));
        }
    }
}
