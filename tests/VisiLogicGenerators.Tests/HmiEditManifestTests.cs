using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Projects;

namespace VisiLogicGenerators.Tests;

/// <summary>Walidacja składniowa <c>displays.operations</c> manifestu projektu (bez Jet i bez migawki projektu).</summary>
public sealed class HmiEditManifestTests
{
    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // JSON zawiera sekwencje '}}', więc szablon używa trzech znaków '$' i interpolacji '{{{...}}}'.
    private static ResolvedProjectManifest Resolve(string operations) =>
        ProjectManifest.Parse($$$"""{"displays":{"operations":[{{{operations}}}]}}""").Resolve(AppContext.BaseDirectory);

    private static DefinitionException Rejected(string operations) =>
        Assert.Throws<DefinitionException>(() => Resolve(operations));

    private static bool Mentions(DefinitionException exception, string fragment) =>
        exception.Issues.Any(i => i.Message.Contains(fragment, StringComparison.Ordinal));

    [Fact]
    public void Resolve_OperationsOnly_ReturnsOperationsWithoutDisplaySpecs()
    {
        var resolved = Resolve("""{"op":"remove","element":10,"expect":{"type":"button"}}""");

        var displays = resolved.Displays!;
        Assert.Empty(displays.Specs);
        var operation = Assert.Single(displays.Operations!);
        Assert.Equal(HmiOp.Remove, operation.Op);
        Assert.Equal(10, operation.ElementId);
        Assert.Equal(1, operation.Index);
        Assert.Equal("button", operation.Expect!.Type);
    }

    [Fact]
    public void Resolve_AllOperationKinds_AreParsed()
    {
        const string json = """
            {"op":"relabel","element":1,"expect":{"x":1},"text":"A"},
            {"op":"rebind","element":2,"expect":{"x":1},"operand":"MI 7"},
            {"op":"rebind","element":2,"expect":{"x":1},"purpose":"visible","operand":"none"},
            {"op":"move","element":3,"expect":{"x":1},"x":4,"y":5},
            {"op":"resize","element":3,"expect":{"x":1},"w":40,"h":20},
            {"op":"style","element":3,"expect":{"x":1},"flat3D":2,"font":"Small","color":"Red","background":"ButtonBlue"},
            {"op":"clone","element":3,"expect":{"x":1},"x":10,"y":20,"alias":"kopia","touchOperand":"MB 20"},
            {"op":"relabel","element":"@kopia","texts":["A:0","A:1"]},
            {"op":"rename-display","display":"Glowny","expect":{"name":"Glowny"},"name":"Nowy"}
            """;

        var operations = Resolve(json).Displays!.Operations!;

        Assert.Equal(9, operations.Count);
        Assert.Equal(HmiRebindPurpose.Visible, operations[2].Purpose);
        Assert.True(operations[2].ClearOperand);
        Assert.Equal(new HmiOperandValue(3, 7), operations[1].Operand);
        Assert.Equal(2, operations[5].Flat3D);
        Assert.Equal("kopia", operations[6].Alias);
        Assert.Equal(new HmiOperandValue(1, 20), operations[6].TouchOperand);
        Assert.Equal("kopia", operations[7].ElementAlias);
        Assert.Null(operations[7].ElementId);
        Assert.Equal(HmiOp.RenameDisplay, operations[8].Op);
    }

    [Fact]
    public void Resolve_UnknownOperation_IsRejected()
    {
        var exception = Rejected("""{"op":"explode","element":1}""");

        Assert.True(Mentions(exception, "nieznana operacja"));
    }

    [Fact]
    public void Resolve_NumericElementWithoutExpect_IsRejected()
    {
        var exception = Rejected("""{"op":"remove","element":10}""");

        Assert.True(Mentions(exception, "'expect' jest wymagane"));
    }

    [Fact]
    public void Resolve_AliasElementWithoutExpect_IsAccepted()
    {
        var operations = Resolve("""
            {"op":"clone","element":3,"expect":{"x":1},"x":10,"y":20,"alias":"k"},
            {"op":"remove","element":"@k"}
            """).Displays!.Operations!;

        Assert.Equal(2, operations.Count);
    }

    [Fact]
    public void Resolve_EmptyExpect_IsRejected()
    {
        var exception = Rejected("""{"op":"remove","element":10,"expect":{}}""");

        Assert.True(Mentions(exception, "co najmniej jedną wartość"));
    }

    [Fact]
    public void Resolve_EmptyOperationsList_IsRejected()
    {
        var exception = Assert.Throws<DefinitionException>(
            () => ProjectManifest.Parse("""{"displays":{"operations":[]}}""").Resolve(AppContext.BaseDirectory));

        Assert.True(Mentions(exception, "pustą listą"));
    }

    [Theory]
    [InlineData("MB")]
    [InlineData("MB x")]
    [InlineData("QQ 5")]
    [InlineData("MB 99999")]
    public void Resolve_RebindWithBadOperand_IsRejected(string operand)
    {
        var exception = Rejected($$$"""{"op":"rebind","element":2,"expect":{"x":1},"operand":"{{{operand}}}"}""");

        Assert.True(Mentions(exception, "jest niepoprawny"));
    }

    [Fact]
    public void Resolve_RebindWithoutOperand_IsRejected()
    {
        var exception = Rejected("""{"op":"rebind","element":2,"expect":{"x":1}}""");

        Assert.True(Mentions(exception, "rebind wymaga pola 'operand'"));
    }

    [Fact]
    public void Resolve_NoneOperandForVariablePurpose_IsRejectedAsBadOperand()
    {
        var exception = Rejected("""{"op":"rebind","element":2,"expect":{"x":1},"operand":"none"}""");

        Assert.True(Mentions(exception, "jest niepoprawny"));
    }

    [Fact]
    public void Resolve_PurposeOutsideRebind_IsRejected()
    {
        var exception = Rejected("""{"op":"move","element":2,"expect":{"x":1},"x":1,"y":1,"purpose":"touch"}""");

        Assert.True(Mentions(exception, "dotyczy tylko operacji rebind"));
    }

    [Fact]
    public void Resolve_DuplicateAlias_IsRejected()
    {
        var exception = Rejected("""
            {"op":"clone","element":3,"expect":{"x":1},"x":1,"y":1,"alias":"k"},
            {"op":"clone","element":3,"expect":{"x":1},"x":2,"y":2,"alias":"K"}
            """);

        Assert.True(Mentions(exception, "powtarza się"));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("4")]
    public void Resolve_Flat3DOutOfRange_IsRejected(string value)
    {
        var exception = Rejected($$$"""{"op":"style","element":3,"expect":{"x":1},"flat3D":{{{value}}} }""");

        Assert.True(Mentions(exception, "'flat3D' musi być w zakresie"));
    }

    [Fact]
    public void Resolve_StyleWithoutAnyField_IsRejected()
    {
        var exception = Rejected("""{"op":"style","element":3,"expect":{"x":1}}""");

        Assert.True(Mentions(exception, "style wymaga co najmniej jednego"));
    }

    [Fact]
    public void Resolve_RelabelWithBothTextAndTexts_IsRejected()
    {
        var exception = Rejected("""{"op":"relabel","element":1,"expect":{"x":1},"text":"A","texts":["a","b"]}""");

        Assert.True(Mentions(exception, "dokładnie jednego"));
    }

    [Fact]
    public void Resolve_RelabelWithOneText_IsRejected()
    {
        var exception = Rejected("""{"op":"relabel","element":1,"expect":{"x":1},"texts":["a"]}""");

        Assert.True(Mentions(exception, "dokładnie dwa teksty"));
    }

    [Theory]
    [InlineData("""{"op":"move","element":1,"expect":{"x":1},"x":-1,"y":0}""", "pole 'x'")]
    [InlineData("""{"op":"move","element":1,"expect":{"x":1},"x":1}""", "pole 'y'")]
    [InlineData("""{"op":"resize","element":1,"expect":{"x":1},"w":0,"h":5}""", "pole 'w'")]
    [InlineData("""{"op":"clone","element":1,"expect":{"x":1},"x":1}""", "pole 'y'")]
    public void Resolve_GeometryOutOfRange_IsRejected(string operation, string fragment)
    {
        var exception = Rejected(operation);

        Assert.True(Mentions(exception, fragment));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("abc")]
    [InlineData("@")]
    [InlineData("@a b")]
    public void Resolve_BadElementReference_IsRejected(string element)
    {
        var exception = Rejected($$$"""{"op":"remove","element":"{{{element}}}","expect":{"x":1}}""");

        Assert.NotEmpty(exception.Issues);
    }

    [Fact]
    public void Resolve_RenameDisplayWithoutName_IsRejected()
    {
        var exception = Rejected("""{"op":"rename-display","display":"Glowny","expect":{"name":"Glowny"}}""");

        Assert.True(Mentions(exception, "niepustego pola 'name'"));
    }

    [Fact]
    public void Resolve_ExpectWithUnknownType_IsRejected()
    {
        var exception = Rejected("""{"op":"remove","element":10,"expect":{"type":"widget"}}""");

        Assert.True(Mentions(exception, "expect.type"));
    }
}
