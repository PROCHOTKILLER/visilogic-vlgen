using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Tests;

public sealed class HmiScreenTests
{
    private static readonly HmiScreen Wide = new(800, 480);

    // Label in the bottom right corner of an 800x480 screen: it fits only on a panel larger than 320x240.
    private const string WideDisplays = """
        {"screen":"800x480","displays":[{"name":"E1","elements":[
          {"type":"label","x":700,"y":400,"width":50,"height":30,"text":"A"}]}]}
        """;

    private const string DefaultScreenDisplays = """
        {"displays":[{"name":"E1","elements":[
          {"type":"label","x":700,"y":400,"width":50,"height":30,"text":"A"}]}]}
        """;

    private static HmiElementSpec WideLabel() =>
        HmiElements.Label(700, 400, 50, 30, "A", HmiColors.Black, HmiColors.LightSteelBlue, 0, HmiCodes.DefaultFont);

    private static ProjectSnapshot Snapshot() => new()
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
        Functions = [new SnapshotFunction(3, "Istniejaca", 3)],
        Operands = [],
        Pt58Length = 24,
    };

    private static string ManifestWithScreen(string? screen)
    {
        var field = screen is null ? string.Empty : $"\"screen\":\"{screen}\",";
        return "{\"displays\":{\"definition\":{" + field + "\"displays\":[{\"name\":\"E1\",\"elements\":["
            + "{\"type\":\"label\",\"x\":0,\"y\":0,\"width\":100,\"height\":20,\"text\":\"A\"}]}]}}}";
    }

    private static ProjectPlan PlanFor(string? screen, string? panelModel) =>
        ProjectPlanner.Plan(
            ProjectManifest.Parse(ManifestWithScreen(screen)).Resolve(AppContext.BaseDirectory),
            Snapshot(),
            new ProjectPlanOptions(CanCreateFunctions: false, IsTemplateMode: false, PanelModel: panelModel));

    [Theory]
    [InlineData("V350-35-R34", 320, 240)]
    [InlineData("V560-60", 320, 240)]
    [InlineData("V-570", 320, 240)]
    [InlineData("SM35-J", 320, 240)]
    [InlineData("V-Color", 320, 240)]
    [InlineData("V430-J", 480, 272)]
    [InlineData("SM43-J", 480, 272)]
    [InlineData("V-700", 800, 480)]
    [InlineData("SM70-J", 800, 480)]
    [InlineData("V-1040", 800, 600)]
    [InlineData("V-1210", 800, 600)]
    public void ForModel_KnownModel_ReturnsPanelResolution(string model, int width, int height)
    {
        Assert.Equal(new HmiScreen(width, height), HmiScreen.ForModel(model));
    }

    [Theory]
    [InlineData("XYZ-100")]
    [InlineData("")]
    [InlineData(null)]
    public void ForModel_UnknownOrEmptyModel_ReturnsNull(string? model)
    {
        Assert.Null(HmiScreen.ForModel(model));
    }

    [Theory]
    [InlineData("V120-22-R2C", 128, 64)]
    [InlineData("V130-33-RA22", 128, 64)]
    [InlineData("V230-13-B20", 128, 64)]
    [InlineData("V260-18-B20", 240, 64)]
    [InlineData("V280-18-B20", 320, 240)]
    [InlineData("V290-19-B20", 320, 240)]
    [InlineData("V530-53-B20", 320, 240)]
    public void ForModel_MonochromeModel_ReturnsPanelResolution(string model, int width, int height)
    {
        Assert.Equal(new HmiScreen(width, height), HmiScreen.ForModel(model));
    }

    [Fact]
    public void TryParseMono_AcceptsOnlyMonochromeResolutions()
    {
        Assert.True(HmiScreen.TryParseMono("128x64", out var small));
        Assert.Equal(new HmiScreen(128, 64), small);
        Assert.True(HmiScreen.TryParseMono("240x64", out _));
        Assert.True(HmiScreen.TryParseMono("320x240", out _));
        Assert.False(HmiScreen.TryParseMono("800x480", out _));
        Assert.False(HmiScreen.TryParse("128x64", out _));
    }

    [Theory]
    [InlineData("800x480", true)]
    [InlineData(" 480X272 ", true)]
    [InlineData("1024x768", false)]
    [InlineData("abc", false)]
    [InlineData("800x", false)]
    public void TryParse_AcceptsOnlyKnownResolutions(string text, bool expected)
    {
        Assert.Equal(expected, HmiScreen.TryParse(text, out _));
    }

    [Fact]
    public void Planner_ElementFitsWideScreenButNotDefault()
    {
        HmiDisplaySpec[] displays = [new HmiDisplaySpec("A", true, [WideLabel()], [])];

        var plan = HmiPlanner.Plan(displays, Wide);
        var ex = Assert.Throws<DefinitionException>(() => HmiPlanner.Plan(displays));

        Assert.Single(plan.Elements);
        Assert.Contains("outside screen 320x240", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Definition_ScreenField_AllowsElementOutsideDefault()
    {
        var definition = HmiDisplayDefinition.Parse(WideDisplays);

        var specs = definition.Resolve();

        Assert.Single(specs);
        Assert.True(definition.HasScreen);
        Assert.Equal(Wide, definition.EffectiveScreen);
    }

    [Fact]
    public void Definition_WithoutScreenField_UsesDefaultAndRejectsWideElement()
    {
        var definition = HmiDisplayDefinition.Parse(DefaultScreenDisplays);

        Assert.False(definition.HasScreen);
        Assert.Equal(HmiScreen.Default, definition.EffectiveScreen);
        Assert.Throws<DefinitionException>(() => definition.Resolve());
    }

    [Fact]
    public void Definition_UnknownScreen_ThrowsMentioningScreenField()
    {
        const string json = """
            {"screen":"1024x768","displays":[{"name":"E1","elements":[
              {"type":"label","x":0,"y":0,"width":50,"height":20,"text":"A"}]}]}
            """;

        var ex = Assert.Throws<DefinitionException>(() => HmiDisplayDefinition.Parse(json).Resolve());

        Assert.Contains("screen", ex.Message, StringComparison.Ordinal);
        Assert.Contains("1024x768", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ProjectPlanner_LargerPanelThanDisplays_WarnsPrj039WithoutErrors()
    {
        var plan = PlanFor(null, "V-700");

        Assert.False(plan.HasErrors);
        Assert.Contains(plan.Issues, i => i.Code == ProjectIssueCodes.PanelScreenNotChecked && i.Severity == ToolIssueSeverity.Warning);
    }

    [Fact]
    public void ProjectPlanner_DisplaysLargerThanPanel_IsErrorPrj038()
    {
        var plan = PlanFor("800x480", "V350-35-R34");

        Assert.True(plan.HasErrors);
        Assert.Contains(plan.Issues, i => i.Code == ProjectIssueCodes.PanelScreenMismatch && i.Severity == ToolIssueSeverity.Error);
        Assert.Empty(plan.Displays);
    }

    [Fact]
    public void ProjectPlanner_UnknownPanelModel_WarnsPrj039()
    {
        var plan = PlanFor(null, null);

        Assert.False(plan.HasErrors);
        Assert.Contains(plan.Issues, i => i.Code == ProjectIssueCodes.PanelScreenNotChecked);
    }

    [Fact]
    public void ProjectPlanner_MatchingPanel_HasNoScreenIssues()
    {
        var plan = PlanFor(null, "V350-35-R34");

        Assert.False(plan.HasErrors);
        Assert.DoesNotContain(plan.Issues, i => i.Code is ProjectIssueCodes.PanelScreenMismatch or ProjectIssueCodes.PanelScreenNotChecked);
    }

    [Fact]
    public void Verifier_ScreenOption_AcceptsElementThatDefaultRejects()
    {
        var snapshot = new HmiSnapshot(
            [1],
            PagesAllCount: 1,
            NotesCount: 1,
            [new HmiElementRow(1, 1, HmiCodes.Rectangle, 700, 400, 50, 30, false, HatchStyle: HmiCodes.HatchNone, PenWidth: 1)],
            [],
            []);

        var byDefault = HmiDisplayVerifier.Verify(snapshot);
        var wide = HmiDisplayVerifier.Verify(snapshot, options: new HmiVerifyOptions(Screen: Wide));

        Assert.True(byDefault.Has("VLD033"));
        Assert.False(wide.Has("VLD033"));
    }
}
