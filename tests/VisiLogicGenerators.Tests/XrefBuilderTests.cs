using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Inspection.Xref;

namespace VisiLogicGenerators.Tests;

/// <summary>Operand usage listing (xref) from a database snapshot, without Jet.</summary>
public sealed class XrefBuilderTests
{
    private static readonly int[] ExpectedRangeAddresses = [20, 21];

    private static XrefOperandSpec Query(string text)
    {
        Assert.True(XrefOperandSpec.TryParse(text, out var spec, out _));
        Assert.NotNull(spec);
        return spec;
    }

    private static InspectionSnapshot Snapshot() => new()
    {
        LadderFunctions = [new LadderFunctionRow(3, "Sterowanie", 3)],
        LadderStrips =
        [
            new LadderStripRow(11, 3, 2, false, null, null, 14),
            new LadderStripRow(10, 3, 1, false, "Zalaczenie", null, 14),
        ],
        LadderElements =
        [
            new LadderElementRow(100, 10, 200, 0, 4, 0, 0, 0),
            new LadderElementRow(101, 10, 204, 9, 4, 0, 0, 0),
            new LadderElementRow(102, 11, 204, 9, 4, 0, 0, 0),
            new LadderElementRow(103, 11, 1217, 20, 4, 0, 0, 0),
        ],
        LadderBindings =
        [
            new LadderBindingRow(100, 1, 20, 1, 0),
            new LadderBindingRow(101, 1, 21, 0, 1),
            new LadderBindingRow(102, 1, 21, 0, 1),
            new LadderBindingRow(103, 1, 30, 1, 0),
        ],
        Operands = [new OperandRow(1, 20, "Start\0", null, false)],
        Pages = [new PageRow(2, "Start")],
        HmiElements = [new HmiElementRow(7, 2) { Type = 11 }],
        HmiOperands = [new HmiOperandRow(7, 1, 40, 2)],
    };

    [Fact]
    public void Build_SingleOperand_ReportsLadderUsesWithRungNumbers()
    {
        var result = XrefBuilder.Build("p.vlp", "vlp", Snapshot(), [Query("MB 20")]);

        var query = Assert.Single(result.Report.Queries);
        Assert.Equal("MB 20", query.Query);
        var item = Assert.Single(query.Items);
        Assert.Equal(20, item.Address);
        Assert.Equal("Start", item.Description);
        var use = Assert.Single(item.Ladder);
        Assert.Equal("Sterowanie", use.Subroutine);
        Assert.Equal(1, use.Rung);
        Assert.Equal(10, use.StripId);
        Assert.Equal("contact-no", use.Element);
        Assert.Equal(XrefAccess.Read, use.Access);
        Assert.Null(use.Inferred);
        Assert.Equal(new XrefUsageSummary(1, 0, 0), item.Summary);
    }

    [Fact]
    public void Build_Range_SkipsAddressesWithoutUses()
    {
        var result = XrefBuilder.Build("p.vlp", "vlp", Snapshot(), [Query("MB 18-23")]);

        var items = Assert.Single(result.Report.Queries).Items;
        Assert.Equal(ExpectedRangeAddresses, items.Select(i => i.Address).ToArray());
    }

    [Fact]
    public void Build_SingleAddressWithoutUses_StillReturnsItem()
    {
        var result = XrefBuilder.Build("p.vlp", "vlp", Snapshot(), [Query("MB 99")]);

        var item = Assert.Single(Assert.Single(result.Report.Queries).Items);
        Assert.Empty(item.Ladder);
        Assert.Empty(item.Hmi);
    }

    [Fact]
    public void Build_NoWriterAndNoReader_ReportInfoFindings()
    {
        var result = XrefBuilder.Build("p.vlp", "vlp", Snapshot(), [Query("MB 20-21")]);

        Assert.Contains(result.Issues, i => i.Code == XrefIssueCodes.NoWriter && i.Severity == VisiLogicGenerators.Core.Reporting.ToolIssueSeverity.Info);
        Assert.Contains(result.Issues, i => i.Code == XrefIssueCodes.NoReader);
    }

    [Fact]
    public void Build_TwoDirectCoilsOnSameBit_ReportsMultipleCoils()
    {
        var result = XrefBuilder.Build("p.vlp", "vlp", Snapshot(), [Query("MB 21")]);

        var item = Assert.Single(Assert.Single(result.Report.Queries).Items);
        Assert.Equal(2, item.Ladder.Count);
        Assert.Contains(result.Issues, i => i.Code == XrefIssueCodes.MultipleDirectCoils);
    }

    [Fact]
    public void Build_UnknownElementCode_InfersDirectionAndReportsOnce()
    {
        var result = XrefBuilder.Build("p.vlp", "vlp", Snapshot(), [Query("MB 30"), Query("MB 30")]);

        foreach (var query in result.Report.Queries)
        {
            var use = Assert.Single(Assert.Single(query.Items).Ladder);
            Assert.Equal(XrefAccess.Read, use.Access);
            Assert.True(use.Inferred);
        }

        var unknown = Assert.Single(result.Issues, i => i.Code == XrefIssueCodes.UnknownElementCode);
        Assert.Contains("1217", unknown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_HmiTouchOperand_IsWriteWithScreenName()
    {
        var result = XrefBuilder.Build("p.vlp", "vlp", Snapshot(), [Query("MB 40")]);

        var item = Assert.Single(Assert.Single(result.Report.Queries).Items);
        var use = Assert.Single(item.Hmi);
        Assert.Equal(XrefAccess.Write, use.Access);
        Assert.Equal(2, use.Screen);
        Assert.Equal("Start", use.ScreenName);
        Assert.Equal(7, use.ElementId);
        Assert.Equal(1, item.Summary.HmiUses);
    }

    [Theory]
    [InlineData(0, XrefAccess.Read)]
    [InlineData(1, XrefAccess.ReadWrite)]
    public void Build_HmiVariable_IsReadAndKeypadAddsWrite(int keypad, string expected)
    {
        var snapshot = Snapshot() with
        {
            HmiElements = [new HmiElementRow(8, 2) { Type = 5, VarKeyPadEntry = keypad }],
            HmiOperands = [new HmiOperandRow(8, 3, 21, 1)],
        };

        var result = XrefBuilder.Build("p.vlp", "vlp", snapshot, [Query("MI 21")]);

        var use = Assert.Single(Assert.Single(Assert.Single(result.Report.Queries).Items).Hmi);
        Assert.Equal(expected, use.Access);
        Assert.Equal("variable", use.Purpose);
    }

    [Fact]
    public void Build_WrittenByLadderAndHmi_ReportsXrf004()
    {
        var snapshot = Snapshot() with
        {
            LadderBindings =
            [
                new LadderBindingRow(101, 1, 40, 0, 1),
            ],
        };

        var result = XrefBuilder.Build("p.vlp", "vlp", snapshot, [Query("MB 40")]);

        Assert.Contains(result.Issues, i => i.Code == XrefIssueCodes.WrittenByLadderAndHmi);
    }

    [Fact]
    public void Build_ReadErrors_BecomeWarnings()
    {
        var snapshot = Snapshot() with { ReadErrors = ["Brak kolumny"] };

        var result = XrefBuilder.Build("p.vlp", "vlp", snapshot, [Query("MB 20")]);

        Assert.Contains(
            result.Issues,
            i => i.Code == InspectionIssueCodes.ReadError && i.Severity == VisiLogicGenerators.Core.Reporting.ToolIssueSeverity.Warning);
    }
}
