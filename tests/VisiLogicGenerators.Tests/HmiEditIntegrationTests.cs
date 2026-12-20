using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Tests;

/// <summary>
/// Przykładowe manifesty <c>project-hmi-edit*.json</c> przechodzą parsowanie, rozwiązanie i planowanie na migawce
/// odtwarzającej ekran '1_Glowny' projektu demonstracyjnego (bez Jet; ścieżkę zapisu pokrywają przypadki CI z vlgen.exe).
/// </summary>
public sealed class HmiEditIntegrationTests
{
    private const string PanelModel = "V350-35-R34";

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Identyfikatory 1..16 odpowiadają kolejności elementów wygenerowanych dla ekranu '1_Glowny' przez
    // 'project --new V350-35-R34 --manifest examples/demo-zbiornik/manifest-320x240.json' (pusty szablon, MaxID = 0).
    private static SnapshotHmiElement Element(int id, int type, int varType, int xs, int ys, int dx, int dy, string text, int touch = -1, int varAddr = -1, byte[]? binary = null) =>
        new(id, 1, 700 + id, type, varType, xs, ys, dx, dy, text, HmiCodes.DefaultFont, 0, HmiColors.LightSteelBlue, 0, HmiColors.LightSteelBlue, 0, touch, -1, varAddr >= 0 ? 1 : 0, varAddr, binary);

    private static ProjectSnapshot DemoSnapshot() => new()
    {
        WrittenOperands = new HashSet<(int Type, int Address)>(),
        MaxStripId = 100,
        MaxElementId = 500,
        MaxRiseFallId = 10,
        MaxFuncId = 7,
        MaxHmiElementId = 16,
        MaxPageId = 4,
        MaxTrendId = 1,
        MaxGuid = 800,
        Pt58Length = 24,
        Pages =
        [
            new SnapshotPage(1, "1_Glowny", 500, 1) { ElementCount = 16 },
            new SnapshotPage(2, "2_Ustawienia", 501, 1),
            new SnapshotPage(3, "3_Alarmy", 502, 1),
            new SnapshotPage(4, "4_Trend", 503, 1),
        ],
        HmiElements =
        [
            Element(1, 4, 0, 0, 0, 320, 24, "ZBIORNIK - EKRAN GLOWNY"),
            Element(3, 4, 0, 10, 32, 140, 18, "Poziom zbiornika:"),
            Element(6, 5, 2, 162, 30, 152, 22, "Var 42", varAddr: 42, binary: HmiPropertyBag.BuildBinaryText("UKLAD: STOP", 0, 7, "UKLAD: PRACA", 7, 0)),
            Element(9, 11, 0, 162, 110, 74, 30, "START", touch: 40),
            Element(10, 11, 0, 240, 110, 74, 30, "STOP", touch: 41),
        ],
        HmiOperands =
        [
            new SnapshotHmiOperand(6, 1, 42, 1),
            new SnapshotHmiOperand(9, 1, 40, 2),
            new SnapshotHmiOperand(10, 1, 41, 2),
        ],
        HasFreeDluSlot = true,
    };

    private static ResolvedProjectManifest Load(string fileName)
    {
        var path = ExampleFiles.Path(fileName);
        return ProjectManifest.Parse(File.ReadAllText(path)).Resolve(Path.GetDirectoryName(path)!);
    }

    private static ProjectPlan Plan(ResolvedProjectManifest manifest) =>
        ProjectPlanner.Plan(manifest, DemoSnapshot(), new ProjectPlanOptions(CanCreateFunctions: true, IsTemplateMode: false, PanelModel: PanelModel));

    [Fact]
    public void Example_HmiEdit_ResolvesAllOperationKinds()
    {
        var operations = Load("project-hmi-edit.json").Displays!.Operations!;

        Assert.Equal(8, operations.Count);
        Assert.Contains(operations, o => o.Op == HmiOp.Relabel);
        Assert.Contains(operations, o => o.Op == HmiOp.Move);
        Assert.Contains(operations, o => o.Op == HmiOp.Resize);
        Assert.Contains(operations, o => o.Op == HmiOp.Style);
        Assert.Contains(operations, o => o.Op == HmiOp.Clone);
        Assert.Contains(operations, o => o.Op == HmiOp.RenameDisplay);
    }

    [Fact]
    public void Example_HmiEdit_PlansWithoutErrors()
    {
        var plan = Plan(Load("project-hmi-edit.json"));

        Assert.False(plan.HasErrors, string.Join("; ", plan.Issues.Where(i => i.Severity == ToolIssueSeverity.Error).Select(i => i.Code + " " + i.Message)));
        Assert.NotNull(plan.HmiEdits);
        Assert.Equal(1, plan.Stats.HmiElementsCloned);
        Assert.Equal(1, plan.Stats.DisplaysRenamed);
        Assert.True(plan.Stats.HmiElementsEdited >= 4);
    }

    [Fact]
    public void Example_HmiEdit_PlanningIsRepeatableAndDoesNotMutateSnapshot()
    {
        var snapshot = DemoSnapshot();
        var manifest = Load("project-hmi-edit.json");
        var options = new ProjectPlanOptions(CanCreateFunctions: true, IsTemplateMode: false, PanelModel: PanelModel);

        var first = ProjectPlanner.Plan(manifest, snapshot, options);
        var second = ProjectPlanner.Plan(manifest, snapshot, options);

        Assert.Equal(first.Stats.HmiElementsEdited, second.Stats.HmiElementsEdited);
        Assert.Equal(first.HmiEdits!.Updates.Count, second.HmiEdits!.Updates.Count);
        Assert.Equal(16, snapshot.MaxHmiElementId);
    }

    [Fact]
    public void Example_HmiEditBadExpect_ReportsExpectMismatch()
    {
        var plan = Plan(Load("project-hmi-edit-bad-expect.json"));

        Assert.True(plan.HasErrors);
        Assert.Contains(plan.Issues, i => i.Code == ProjectIssueCodes.HmiExpectMismatch);
        Assert.True(plan.HmiEdits is null || plan.HmiEdits.Updates.Count == 0);
    }
}
