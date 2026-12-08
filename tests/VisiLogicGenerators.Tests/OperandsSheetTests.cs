using VisiLogicGenerators.Core.Operands;

namespace VisiLogicGenerators.Tests;

public sealed class OperandsSheetTests
{
    [Fact]
    public void Save_WritesHeaderAnd8192RowsWithTrailingComma()
    {
        var lines = SaveToLines(new OperandsSheet());

        Assert.Equal(OperandsCsvFormat.AddressCount + 1, lines.Length);
        Assert.Equal(OperandsCsvFormat.Header, lines[0]);
        Assert.Equal("0" + new string(',', OperandsCsvFormat.Columns.Count), lines[1]);
        Assert.StartsWith("8191,", lines[^1], StringComparison.Ordinal);
        Assert.All(lines.Skip(1), line => Assert.Equal(OperandsCsvFormat.Columns.Count, line.Count(c => c == ',')));
    }

    [Fact]
    public void Set_PlacesDescriptionInMatchingColumn()
    {
        var sheet = new OperandsSheet();
        sheet.Set("mi", 101, "Temperatura zadana");

        var fields = SaveToLines(sheet)[102].Split(',');

        Assert.Equal("101", fields[0]);
        Assert.Equal("Temperatura zadana", fields[2]);
    }

    [Theory]
    [InlineData("A, B", false, "A| B")]
    [InlineData("linia1\r\nlinia2", false, "linia1 linia2")]
    [InlineData("   ", false, "")]
    public void SanitizeDescription_RemovesCsvBreakingCharacters(string raw, bool system, string expected)
    {
        Assert.Equal(expected, OperandsCsvFormat.SanitizeDescription(raw, system));
    }

    [Fact]
    public void SanitizeDescription_TruncatesOnlyUserColumns()
    {
        var longText = new string('x', 80);

        Assert.Equal(OperandsCsvFormat.MaxDescriptionLength, OperandsCsvFormat.SanitizeDescription(longText, false).Length);
        Assert.Equal(80, OperandsCsvFormat.SanitizeDescription(longText, true).Length);
    }

    [Fact]
    public void Load_RoundTripsSavedSheet()
    {
        var original = new OperandsSheet();
        original.Set("SB", 2, "Power-up bit");
        original.Set("O", 5, "Wentylator");

        using var buffer = new StringWriter();
        original.Save(buffer);
        var loaded = OperandsSheet.Load(new StringReader(buffer.ToString()));

        Assert.Equal("Power-up bit", loaded.Get("SB", 2));
        Assert.Equal("Wentylator", loaded.Get("O", 5));
        Assert.Null(loaded.Get("MI", 0));
    }

    [Fact]
    public void Set_RejectsUnknownTypeAndAddress()
    {
        var sheet = new OperandsSheet();

        Assert.Throws<ArgumentException>(() => sheet.Set("QQ", 0, "x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => sheet.Set("MB", OperandsCsvFormat.AddressCount, "x"));
    }

    private static string[] SaveToLines(OperandsSheet sheet)
    {
        using var writer = new StringWriter();
        sheet.Save(writer);
        return writer.ToString().Split(OperandsCsvFormat.LineEnding, StringSplitOptions.RemoveEmptyEntries);
    }
}
