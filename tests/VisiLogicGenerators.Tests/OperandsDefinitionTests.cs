using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Operands;

namespace VisiLogicGenerators.Tests;

public sealed class OperandsDefinitionTests
{
    [Theory]
    [InlineData("MB 22", "MB", 22)]
    [InlineData("MB22", "MB", 22)]
    [InlineData("  mi 8191 ", "MI", 8191)]
    public void TryParse_AcceptsSupportedNotations(string text, string type, int index)
    {
        Assert.True(OperandAddress.TryParse(text, out var address, out _));
        Assert.Equal(new OperandAddress(type, index), address);
    }

    [Theory]
    [InlineData("")]
    [InlineData("22")]
    [InlineData("MB")]
    [InlineData("MB 2x")]
    public void TryParse_RejectsMalformedText(string text)
    {
        Assert.False(OperandAddress.TryParse(text, out _, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void ApplyTo_WritesDescriptionsToSheet()
    {
        var definition = OperandsDefinition.Parse("""{"operands":[{"address":"MB 22","description":"Pompa 1 praca"}]}""");
        var sheet = new OperandsSheet();

        var applied = definition.ApplyTo(sheet);

        Assert.Equal(1, applied);
        Assert.Equal("Pompa 1 praca", sheet.Get("MB", 22));
    }

    [Fact]
    public void Parse_ReportsAllErrorsWithPositions()
    {
        const string json = """
            {"operands":[
              {"address":"MB 9000","description":"poza zakresem"},
              {"address":"SB 1","description":"systemowy"},
              {"address":"MB 5","description":""}
            ]}
            """;

        var ex = Assert.Throws<DefinitionException>(() => OperandsDefinition.Parse(json));

        Assert.Contains("pozycja 1", ex.Message, StringComparison.Ordinal);
        Assert.Contains("pozycja 2", ex.Message, StringComparison.Ordinal);
        Assert.Contains("pozycja 3", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Apply_DoesNotOverwriteExistingDescriptions()
    {
        var sheet = new OperandsSheet();
        sheet.Set("MB", 1, "Opis użytkownika");

        var (imported, named) = VlxOperandScanner.Apply(
            sheet,
            [new VlxOperandUsage(1, 1, "Opis z vlx"), new VlxOperandUsage(1, 2, "Drugi opis")],
            [new VlxOperandUsage(1, 3, null), new VlxOperandUsage(2, 4, null)],
            autoNameMissing: true);

        Assert.Equal(1, imported);
        Assert.Equal(1, named);
        Assert.Equal("Opis użytkownika", sheet.Get("MB", 1));
        Assert.Equal("Drugi opis", sheet.Get("MB", 2));
        Assert.Equal("Auto_MB_3", sheet.Get("MB", 3));
    }

    [Fact]
    public void ExampleFile_LoadsWithoutErrors()
    {
        var definition = OperandsDefinition.Load(ExampleFiles.Path("operands.json"));
        var sheet = new OperandsSheet();

        var applied = definition.ApplyTo(sheet);

        Assert.Equal(5, applied);
        Assert.Equal("Pompa 1 praca", sheet.Get("MB", 22));
        Assert.Equal("Pompa 1 awaria", sheet.Get("MB", 23));
    }

    [Fact]
    public void CsvVerifier_AcceptsSavedSheetAndRejectsTruncatedFile()
    {
        var sheet = new OperandsSheet();
        sheet.Set("MB", 22, "Pompa 1 praca");
        using var writer = new StringWriter();
        sheet.Save(writer);

        var valid = VisiLogicGenerators.Core.Verification.OperandsCsvVerifier.Verify(new StringReader(writer.ToString()));
        var truncated = VisiLogicGenerators.Core.Verification.OperandsCsvVerifier.Verify(
            new StringReader(string.Join("\r\n", writer.ToString().Split("\r\n").Take(100))));

        Assert.True(valid.IsValid);
        Assert.False(truncated.IsValid);
        Assert.True(truncated.Has("OP007"));
    }
}
