using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Tests;

public sealed class CompareOpcodeTests
{
    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Test złoty kodów porównań VisiLogic (ElmntType 300..305 = GT, GE, EQ, NE, LE, LT). Wzorzec: szczebel projektu
    // zapisanego w VisiLogic, w którym kod 300 (MI, #4) -> MOV 0 ogranicza wartości powyżej 4, czyli 300 = GT.
    [Theory]
    [InlineData("gt", 300, "compare-gt")]
    [InlineData("ge", 301, "compare-ge")]
    [InlineData("eq", 302, "compare-eq")]
    [InlineData("ne", 303, "compare-ne")]
    [InlineData("le", 304, "compare-le")]
    [InlineData("lt", 305, "compare-lt")]
    public void CompareKind_MapsToVisiLogicCodeAndName(string kind, int code, string name)
    {
        Assert.True(VlxElementNames.TryGetKind(kind, out var opcode));
        Assert.Equal(code, (int)opcode);
        Assert.Equal(name, VlxElementNames.NameOf(code));
        Assert.True(VlxElementNames.TryGetCode(name, out var parsed));
        Assert.Equal(code, parsed);
        Assert.Equal(VlxElementFamily.Compare, VlxElementNames.FamilyOf(code));
        Assert.Equal(10, VlxElementNames.HeightOf(code));
    }

    [Theory]
    [InlineData("gt", 300)]
    [InlineData("ge", 301)]
    [InlineData("eq", 302)]
    [InlineData("ne", 303)]
    [InlineData("le", 304)]
    [InlineData("lt", 305)]
    public void SubroutineCompare_WritesVisiLogicCode(string kind, int code)
    {
        var json = $$$"""
            {"name":"CMP","rungs":[{"elements":[{"type":"compare","kind":"{{{kind}}}","left":"MI 1","right":"2"}],
              "output":{"type":"coil","kind":"direct","operand":"MB 1"}}]}
            """;

        var plan = VlxLayoutPlanner.Plan(SubroutineDefinition.Parse(json).Resolve());

        Assert.Equal(code, plan.Strips[0].Elements[0].ElementType);
        Assert.Equal(0, plan.Strips[0].Elements[0].Xs);
    }

    [Fact]
    public void CompareRange_CoversExactlySixCodes()
    {
        Assert.Equal(300, VlxCompareRange.FirstCompare);
        Assert.Equal(305, VlxCompareRange.LastCompare);
        Assert.False(VlxCompareRange.Contains(299));
        Assert.False(VlxCompareRange.Contains(306));
    }
}
