using VisiLogicGenerators.Core.Diff;

namespace VisiLogicGenerators.Tests;

public sealed class TextDifferTests
{
    [Fact]
    public void Compare_LineEndingsOnly_NoDifferences()
    {
        var report = TextDiffer.Compare("a", "b", "x\r\ny\r\n", "x\ny");

        Assert.Empty(report.Hunks);
        Assert.Equal(0, report.LinesAdded);
        Assert.Equal(0, report.LinesRemoved);
        Assert.Null(report.Approximate);
    }

    [Fact]
    public void Compare_ChangedAndAddedLines_GivesSeparateHunks()
    {
        var report = TextDiffer.Compare("a", "b", "1\n2\n3\n4\n", "1\ndwa\n3\n4\n5\n");

        Assert.Equal(2, report.LinesAdded);
        Assert.Equal(1, report.LinesRemoved);
        Assert.Equal(2, report.Hunks.Count);
        Assert.Equal(2, report.Hunks[0].BaseStart);
        Assert.Equal(new[] { "2" }, report.Hunks[0].Removed);
        Assert.Equal(new[] { "dwa" }, report.Hunks[0].Added);
        Assert.Equal(5, report.Hunks[1].FileStart);
        Assert.Equal(new[] { "5" }, report.Hunks[1].Added);
    }

    [Fact]
    public void Compare_TooLargeChangedPart_IsMarkedApproximate()
    {
        var before = string.Join('\n', Enumerable.Range(0, 2001).Select(i => "a" + i));
        var after = string.Join('\n', Enumerable.Range(0, 2001).Select(i => "b" + i));

        var report = TextDiffer.Compare("a", "b", before, after);

        Assert.True(report.Approximate);
        Assert.Single(report.Hunks);
        Assert.Equal(2001, report.LinesAdded);
        Assert.Equal(2001, report.LinesRemoved);
    }

    [Theory]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0xC4, 0x85 })]
    [InlineData(new byte[] { 0xC4, 0x85 })]
    [InlineData(new byte[] { 0xFF, 0xFE, 0x05, 0x01 })]
    [InlineData(new byte[] { 0xFE, 0xFF, 0x01, 0x05 })]
    [InlineData(new byte[] { 0xB9 })]
    public void DecodeText_RecognizesEncodings(byte[] data) => Assert.Equal("ą", TextDiffer.DecodeText(data));
}
