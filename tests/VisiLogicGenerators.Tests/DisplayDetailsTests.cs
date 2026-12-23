using System.Text.Json.Nodes;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Tests;

/// <summary>Screen element details (inspect --section displays --display), without Jet.</summary>
public sealed class DisplayDetailsTests
{
    private static readonly ExtractedDatabase RawSource = new("x.udb", VisiLogicFileKind.Database, null);
    private static readonly byte[] BrokenBag = [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08];

    private static InspectionSnapshot Snapshot(byte[]? bag = null, int? varOprndAddr = 5, int touchAddr = 7) => new()
    {
        Pages = [new PageRow(1, "Start") { Guid = 11 }, new PageRow(2, "Parametry")],
        HmiElements =
        [
            new HmiElementRow(10, 1)
            {
                Type = 11,
                VarType = 1,
                Xs = 4,
                Ys = 8,
                Dx = 60,
                Dy = 20,
                OrderIndex = 1,
                Guid = 99,
                VarOprndType = 3,
                VarOprndAddr = varOprndAddr,
                TouchOprndAddr = touchAddr,
                Binary = bag ?? HmiPropertyBag.BuildBinaryText("STOP", 0, 7, "PRACA", 7, 0),
            },
            new HmiElementRow(11, 2) { Type = 4, Text = "Opis\0" },
        ],
        HmiOperands =
        [
            new HmiOperandRow(10, 3, 5, 1),
            new HmiOperandRow(10, 1, 7, 2),
        ],
    };

    private static InspectionResult Build(InspectionSnapshot snapshot, params string[] displays) =>
        InspectionBuilder.Build("p.vld", RawSource, snapshot, InspectSections.Displays, null, displays);

    [Fact]
    public void Build_WithoutDisplayOption_ReturnsSummaryWithGuidOnly()
    {
        var result = InspectionBuilder.Build("p.vld", RawSource, Snapshot(), InspectSections.Displays);

        Assert.Equal(2, result.Report.Displays!.Count);
        Assert.Equal(11, result.Report.Displays[0].Guid);
        Assert.All(result.Report.Displays, d => Assert.Null(d.Details));
    }

    [Fact]
    public void Build_DisplayById_ReturnsBagFieldsAndOperands()
    {
        var result = Build(Snapshot(), "1");

        var page = Assert.Single(result.Report.Displays!);
        var element = Assert.Single(page.Details!);
        Assert.Equal(10, element.Id);
        Assert.Equal(11, element.Type);
        Assert.Equal(4, element.X);
        Assert.Equal(60, element.W);
        Assert.Equal("STOP", element.Txt1);
        Assert.Equal("PRACA", element.Txt2);
        Assert.Equal("STOP", element.DrawingText);
        Assert.Equal("MI 5", element.Variable);
        Assert.Equal("MB 7", element.Touch);
        Assert.Equal(2, element.Operands!.Count);
        Assert.DoesNotContain(result.Issues, i => i.Code == InspectionIssueCodes.CorruptPropertyBag);
        Assert.DoesNotContain(result.Issues, i => i.Code == InspectionIssueCodes.MirrorColumnMismatch);
    }

    [Fact]
    public void Build_DisplayByName_IsCaseInsensitive()
    {
        var result = Build(Snapshot(), "parametry");

        var page = Assert.Single(result.Report.Displays!);
        Assert.Equal(2, page.Id);
        Assert.Equal("Opis", Assert.Single(page.Details!).Text);
    }

    [Fact]
    public void Build_UnknownDisplay_ThrowsDisplayNotFoundWithCode()
    {
        var ex = Assert.Throws<DisplayNotFoundException>(() => Build(Snapshot(), "99"));

        Assert.Contains(InspectionIssueCodes.UnknownDisplay, ex.Message, StringComparison.Ordinal);
        Assert.Contains("Start", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_CorruptBag_WarnsAndKeepsElementWithoutBagFields()
    {
        var result = Build(Snapshot(BrokenBag), "1");

        var element = Assert.Single(Assert.Single(result.Report.Displays!).Details!);
        Assert.Null(element.Txt1);
        Assert.Equal(4, element.X);
        var issue = Assert.Single(result.Issues, i => i.Code == InspectionIssueCodes.CorruptPropertyBag);
        Assert.Equal(ToolIssueSeverity.Warning, issue.Severity);
    }

    [Fact]
    public void Build_MirrorColumnDifferentFromHmiOperands_ReportsInfo()
    {
        var result = Build(Snapshot(varOprndAddr: 6), "1");

        var issue = Assert.Single(result.Issues, i => i.Code == InspectionIssueCodes.MirrorColumnMismatch);
        Assert.Equal(ToolIssueSeverity.Info, issue.Severity);
    }

    [Fact]
    public void Build_KeypadEntryTouchColumn_IsNotAMismatch()
    {
        var result = Build(Snapshot(touchAddr: -2), "1");

        Assert.DoesNotContain(result.Issues, i => i.Code == InspectionIssueCodes.MirrorColumnMismatch);
    }

    [Fact]
    public void ToJson_DisplayDetails_IsCamelCaseAndOmitsNulls()
    {
        var result = Build(Snapshot(), "1");

        var json = Assert.IsType<JsonObject>(InspectionJson.ToJson(result.Report));
        var page = Assert.IsType<JsonObject>(Assert.IsType<JsonArray>(json["displays"])[0]);
        var element = Assert.IsType<JsonObject>(Assert.IsType<JsonArray>(page["details"])[0]);

        Assert.Equal("STOP", (string?)element["txt1"]);
        Assert.False(element.ContainsKey("postfix"));
        Assert.False(element.ContainsKey("visible"));
    }
}
