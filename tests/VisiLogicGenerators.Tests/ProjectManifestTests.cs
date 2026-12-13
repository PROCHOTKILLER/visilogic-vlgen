using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Projects;

namespace VisiLogicGenerators.Tests;

public sealed class ProjectManifestTests
{
    private const string Valid = """
        {
          "operands":[{"address":"MB 100","description":"Start pompy","powerUp":"1"},{"address":"MI 5"}],
          "trends":[{"name":"Poziom","samplingInterval":10,"historyPoints":200,"run":"MB 120",
                     "curves":[{"name":"Zbiornik","operand":"MI 10"},{"name":"Cisnienie","operand":"MI 11","min":0,"max":500}]}]
        }
        """;

    private static string BaseDirectory => AppContext.BaseDirectory;

    [Fact]
    public void Resolve_ValidManifest_ReturnsOperandsAndTrends()
    {
        var resolved = ProjectManifest.Parse(Valid).Resolve(BaseDirectory);

        Assert.Equal(2, resolved.Operands.Count);
        Assert.Equal("MB", resolved.Operands[0].TypeName);
        Assert.Equal(100, resolved.Operands[0].Address);
        Assert.Equal(1m, resolved.Operands[0].PowerUp);
        Assert.Null(resolved.Operands[1].PowerUp);

        var trend = Assert.Single(resolved.Trends);
        Assert.Equal(120, trend.RunAddress);
        Assert.Equal(2, trend.Curves.Count);
        Assert.Equal(1000, trend.Curves[0].Max);
        Assert.Equal(1, trend.Curves[1].Color);
        Assert.Equal(ProjectManifest.DefaultTrendHistoryLimit, resolved.TrendHistoryLimit);
    }

    [Fact]
    public void Resolve_EmptyManifest_Throws()
    {
        var exception = Assert.Throws<DefinitionException>(() => ProjectManifest.Parse("{}").Resolve(BaseDirectory));

        Assert.Contains(exception.Issues, i => i.Message.Contains("pusty manifest", StringComparison.Ordinal));
    }

    [Fact]
    public void Resolve_CollectsAllErrorsAtOnce()
    {
        const string json = """
            {
              "operands":[{"address":"XX 1"},{"address":"MB 9000"}],
              "trends":[{"name":"T","samplingInterval":0,"historyPoints":10,"run":"MI 1","curves":[]}]
            }
            """;

        var exception = Assert.Throws<DefinitionException>(() => ProjectManifest.Parse(json).Resolve(BaseDirectory));

        Assert.True(exception.Issues.Count >= 4);
    }

    [Fact]
    public void Resolve_SubroutineWithFileAndDefinition_IsRejected()
    {
        const string json = """
            {"subroutines":[{"file":"a.json","definition":{"name":"X","rungs":[]}}]}
            """;

        var exception = Assert.Throws<DefinitionException>(() => ProjectManifest.Parse(json).Resolve(BaseDirectory));

        Assert.Contains(exception.Issues, i => i.Message.Contains("dokładnie jedno", StringComparison.Ordinal));
    }

    [Fact]
    public void Resolve_BitPowerUpOutsideZeroOneTwo_IsRejected()
    {
        const string json = """{"operands":[{"address":"MB 1","powerUp":"5"}]}""";

        Assert.Throws<DefinitionException>(() => ProjectManifest.Parse(json).Resolve(BaseDirectory));
    }

    private const string Rung = """{"number":2,"comment":"A"}""";

    private static ResolvedProjectManifest ResolveLadder(string operation) =>
        ProjectManifest.Parse($$"""{"ladder":[{"subroutine":"Sterowanie","operations":[{{operation}}]}]}""").Resolve(BaseDirectory);

    [Fact]
    public void Resolve_ValidLadderOperations_AreAccepted()
    {
        var resolved = ProjectManifest.Parse($$$"""
            {"ladder":[{"subroutine":"Sterowanie","operations":[
              {"op":"delete","rung":{{{Rung}}}},
              {"op":"move","rung":{{{Rung}}},"after":{"number":4,"comment":""}},
              {"op":"insert","position":"end","rungs":[{"comment":"N","elements":[{"type":"contact","kind":"no","operand":"MB 20"}],"output":{"type":"coil","kind":"direct","operand":"MB 30"}}]},
              {"op":"replace","rung":{{{Rung}}},"rungs":[{"elements":[{"type":"contact","kind":"nc","operand":"MB 21"}],"output":{"type":"coil","kind":"direct","operand":"MB 31"}}]},
              {"op":"comment","rung":{{{Rung}}},"text":""},
              {"op":"rebind","from":"MB 22","to":"MB 40"},
              {"op":"element","rung":{{{Rung}}},"at":{"x":0,"y":4},"expect":{"type":"contact-no","operand":"MB 20"},"action":"set-kind","kind":"rising"}
            ]}]}
            """).Resolve(BaseDirectory);

        var entry = Assert.Single(resolved.Ladder);
        Assert.Equal("Sterowanie", entry.Subroutine);
        Assert.Equal(7, entry.Operations.Count);
        Assert.Equal(LadderOp.Move, entry.Operations[1].Op);
        Assert.Equal(LadderPlacement.After, entry.Operations[1].Placement);
        Assert.Equal(LadderPlacement.End, entry.Operations[2].Placement);
        Assert.True(entry.Operations[3].KeepComment);
        Assert.Equal(ElementAction.SetKind, entry.Operations[6].Action);
    }

    [Fact]
    public void Resolve_LadderRungWithoutComment_IsRejected() =>
        Assert.Throws<DefinitionException>(() => ResolveLadder("""{"op":"delete","rung":{"number":2}}"""));

    [Fact]
    public void Resolve_LadderMoveWithoutAnchor_IsRejected() =>
        Assert.Throws<DefinitionException>(() => ResolveLadder($$"""{"op":"move","rung":{{Rung}}}"""));

    [Fact]
    public void Resolve_LadderMoveWithTwoAnchors_IsRejected() =>
        Assert.Throws<DefinitionException>(() => ResolveLadder($$"""{"op":"move","rung":{{Rung}},"before":{{Rung}},"position":"end"}"""));

    [Fact]
    public void Resolve_LadderReplaceWithTwoRungs_IsRejected()
    {
        const string rung = """{"elements":[{"type":"contact","kind":"no","operand":"MB 20"}],"output":{"type":"coil","kind":"direct","operand":"MB 30"}}""";

        Assert.Throws<DefinitionException>(() => ResolveLadder($$"""{"op":"replace","rung":{{Rung}},"rungs":[{{rung}},{{rung}}]}"""));
    }

    [Fact]
    public void Resolve_LadderUnknownOperationActionAndKind_AreRejected()
    {
        Assert.Throws<DefinitionException>(() => ResolveLadder("""{"op":"swap"}"""));
        Assert.Throws<DefinitionException>(() => ResolveLadder(
            $$"""{"op":"element","rung":{{Rung}},"at":{"x":0,"y":4},"expect":{"type":"contact-no"},"action":"explode"}"""));
        Assert.Throws<DefinitionException>(() => ResolveLadder(
            $$"""{"op":"element","rung":{{Rung}},"at":{"x":0,"y":4},"expect":{"type":"contact-no"},"action":"set-kind","kind":"zzz"}"""));
    }

    [Fact]
    public void Resolve_LadderConstantOnOutputPin_IsRejected() =>
        Assert.Throws<DefinitionException>(() => ResolveLadder(
            $$"""{"op":"element","rung":{{Rung}},"at":{"x":74,"y":4},"expect":{"type":"coil-direct"},"action":"set-operand","pin":"out1","operand":"5"}"""));

    private const string AddParallelHead = "{\"op\":\"element\",\"rung\":{\"number\":2,\"comment\":\"A\"},\"at\":{\"x\":0,\"y\":4},\"expect\":{\"type\":\"contact-no\"},\"action\":\"add-parallel\"";

    private const string BranchNo = "\"branch\":[{\"type\":\"contact\",\"kind\":\"no\",\"operand\":\"MB 25\"}]";

    [Fact]
    public void Resolve_LadderAddParallel_IsAccepted()
    {
        var resolved = ResolveLadder(
            AddParallelHead + ",\"until\":{\"x\":10,\"y\":4},\"untilExpect\":{\"type\":\"contact-no\",\"operand\":\"MB 21\"}," + BranchNo + "}");

        var operation = Assert.Single(Assert.Single(resolved.Ladder).Operations);
        Assert.Equal(ElementAction.AddParallel, operation.Action);
        Assert.NotNull(operation.Branch);
        Assert.NotEmpty(operation.Branch!);
        Assert.Equal(10, operation.UntilX);
        Assert.Equal(4, operation.UntilY);
        Assert.NotNull(operation.UntilExpect);
    }

    [Fact]
    public void Resolve_LadderAddParallelWithoutUntil_LeavesRangeToTheAnchor()
    {
        var resolved = ResolveLadder(AddParallelHead + "," + BranchNo + "}");

        var operation = Assert.Single(Assert.Single(resolved.Ladder).Operations);
        Assert.Null(operation.UntilX);
        Assert.Null(operation.UntilY);
        Assert.Single(operation.Branch!);
    }

    [Fact]
    public void Resolve_LadderAddParallelWithoutBranchOrWithEmptyBranch_IsRejected()
    {
        Assert.Throws<DefinitionException>(() => ResolveLadder(AddParallelHead + "}"));
        Assert.Throws<DefinitionException>(() => ResolveLadder(AddParallelHead + ",\"branch\":[]}"));
    }

    [Fact]
    public void Resolve_LadderAddParallelWithCoilInBranch_IsRejected() =>
        Assert.Throws<DefinitionException>(() => ResolveLadder(
            AddParallelHead + ",\"branch\":[{\"type\":\"coil\",\"kind\":\"direct\",\"operand\":\"MB 30\"}]}"));

    [Fact]
    public void Resolve_LadderAddParallelUntilInOtherRowOrBeforeAnchor_IsRejected()
    {
        Assert.Throws<DefinitionException>(() => ResolveLadder(AddParallelHead + ",\"until\":{\"x\":10,\"y\":11}," + BranchNo + "}"));
        Assert.Throws<DefinitionException>(() => ResolveLadder(
            """{"op":"element","rung":{"number":2,"comment":"A"},"at":{"x":10,"y":4},"expect":{"type":"contact-no"},"action":"add-parallel","until":{"x":0,"y":4},"branch":[{"type":"contact","kind":"no","operand":"MB 25"}]}"""));
    }

    [Fact]
    public void Resolve_LadderBranchFieldsOnOtherAction_AreRejected()
    {
        Assert.Throws<DefinitionException>(() => ResolveLadder(
            $$$"""{"op":"element","rung":{{{Rung}}},"at":{"x":0,"y":4},"expect":{"type":"contact-no"},"action":"remove","until":{"x":6,"y":4}}"""));
        Assert.Throws<DefinitionException>(() => ResolveLadder(
            $$"""{"op":"element","rung":{{Rung}},"at":{"x":0,"y":4},"expect":{"type":"contact-no"},"action":"remove","branch":[{"type":"contact","kind":"no","operand":"MB 25"}]}"""));
    }

    [Fact]
    public void Resolve_LadderExample_IsValid()
    {
        var path = ExampleFiles.Path("project-ladder-edit.json");

        var resolved = ProjectManifest.Load(path).Resolve(Path.GetDirectoryName(path)!);

        Assert.NotEmpty(Assert.Single(resolved.Ladder).Operations);
    }

    [Fact]
    public void Resolve_TemplateStartupExample_IsValid()
    {
        var path = ExampleFiles.Path("project-template-startup.json");

        var resolved = ProjectManifest.Load(path).Resolve(Path.GetDirectoryName(path)!);

        Assert.NotEmpty(Assert.Single(resolved.Append).Spec.Rungs);
        Assert.Equal(2, resolved.Displays!.Specs.Count);
        Assert.Single(resolved.Displays.Specs, s => s.IsStartUp);
    }

    [Fact]
    public void Resolve_ExampleManifest_LoadsReferencedFiles()
    {
        var path = ExampleFiles.Path("project-manifest.json");

        var resolved = ProjectManifest.Load(path).Resolve(Path.GetDirectoryName(path)!);

        Assert.NotEmpty(resolved.Operands);
        Assert.NotEmpty(resolved.Subroutines);
        Assert.NotNull(resolved.Displays);
        Assert.NotEmpty(resolved.Trends);
        Assert.NotEmpty(resolved.DataTables);
    }
}
