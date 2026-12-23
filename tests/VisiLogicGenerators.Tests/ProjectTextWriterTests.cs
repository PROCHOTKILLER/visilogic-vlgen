using VisiLogicGenerators.Core.Diff;
using VisiLogicGenerators.Core.Inspection;

namespace VisiLogicGenerators.Tests;

public sealed class ProjectTextWriterTests
{
    private static LadderRungInfo Rung(int number, int stripId, params LadderElementInfo[] elements) =>
        new(number, null, null, false, 1, elements) { StripId = stripId };

    private static LadderElementInfo Contact(int x, string operand) =>
        new(x, 0, "contact", null, null, null, [new LadderOperandInfo("in", operand)]);

    private static InspectionReport Report(
        IReadOnlyList<OperandInfo>? mb = null,
        IReadOnlyList<LadderRungInfo>? rungs = null,
        IReadOnlyList<DisplayElementInfo>? elements = null) =>
        new(
            @"C:\tajne\projekt.vlp",
            "vlp",
            null,
            new HardwareInfo("V350", [new HardwareElementInfo(1, "V350", 0, 0)], 0),
            null,
            [new OperandTypeInfo("MB", 0, string.Empty, mb ?? [new OperandInfo(1, "Start", null, 1, 0, false)])],
            [new DisplayInfo(1, "Glowny", 0, 0) { Details = elements ?? [] }],
            null,
            null,
            [new LadderSubroutineInfo("Main", 1, 2, rungs ?? [Rung(1, 100, Contact(0, "MB 1"))])]);

    [Fact]
    public void Write_HasHeaderSectionsAndNoPaths()
    {
        var text = ProjectTextWriter.Write(Report());

        Assert.StartsWith("# vlgen textconv 1\n", text, StringComparison.Ordinal);
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", text, StringComparison.Ordinal);
        Assert.DoesNotContain("tajne", text, StringComparison.Ordinal);
        Assert.Contains("\n## hardware\nmodel: V350\nelement 1/0/0 | V350\n", text, StringComparison.Ordinal);
        Assert.Contains("\n## operands\nMB 1 | Start | \n", text, StringComparison.Ordinal);
        Assert.Contains("\n## ladder\nsubroutine Main\nrung 100\nE|contact|0|0|0|0|0|in=MB 1\n", text, StringComparison.Ordinal);
        Assert.Contains("\n## displays\nscreen 1 Glowny\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("## trends", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_EmptyReport_HeaderOnly()
    {
        var empty = new InspectionReport("a.vlp", "vlp", null, null, null, null, null, null, null);

        Assert.Equal("# vlgen textconv 1\n", ProjectTextWriter.Write(empty));
    }

    [Fact]
    public void Write_RowOrderDoesNotMatter()
    {
        var first = new OperandInfo(1, "A", null, 0, 0, false);
        var second = new OperandInfo(2, "B", null, 0, 0, false);
        var label = new DisplayElementInfo(10, 4, "text") { X = 1, Text = "A" };
        var other = new DisplayElementInfo(11, 4, "text") { X = 2, Text = "B" };

        var ordered = ProjectTextWriter.Write(
            Report([first, second], [Rung(1, 100, Contact(0, "MB 1"), Contact(1, "MB 2"))], [label, other]));
        var shuffled = ProjectTextWriter.Write(
            Report([second, first], [Rung(1, 100, Contact(1, "MB 2"), Contact(0, "MB 1"))], [other, label]));

        Assert.Equal(ordered, shuffled);
        Assert.Contains("element 10 text\n  type=4\n  x=1\n  text=A\n", ordered, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_InsertedRung_KeepsOtherLines()
    {
        var before = ProjectTextWriter.Write(Report(rungs: [Rung(1, 100, Contact(0, "MB 1"))]));
        var after = ProjectTextWriter.Write(
            Report(rungs: [Rung(1, 101, Contact(0, "MB 9")), Rung(2, 100, Contact(0, "MB 1"))]));

        Assert.Equal(before, after.Replace("rung 101\nE|contact|0|0|0|0|0|in=MB 9\n", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void Write_ControlCharactersAreEscaped()
    {
        var text = ProjectTextWriter.Write(Report([new OperandInfo(1, "a\r\nb\tc\\d", null, 0, 0, false)]));

        Assert.Contains(@"MB 1 | a\r\nb\tc\\d | ", text, StringComparison.Ordinal);
    }
}
