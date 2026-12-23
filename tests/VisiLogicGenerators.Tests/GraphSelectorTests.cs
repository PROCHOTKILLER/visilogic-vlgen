using VisiLogicGenerators.Core.Graph;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Inspection.Xref;

namespace VisiLogicGenerators.Tests;

public sealed class GraphSelectorTests
{
    private const int Mb = OperandTypeCodes.Mb;

    private static ProjectGraph Graph()
    {
        var project = new GraphFixture();
        project.Functions.Add(new LadderFunctionRow(2, "Aux", 3));
        project.Logic(10, (Mb, 1), (Mb, 2)).Logic(11, (Mb, 2), (Mb, 3)).Logic(12, (Mb, 3), (Mb, 4));
        project.Logic(20, (Mb, 50), (Mb, 51), funcId: 2);
        project.Pages.Add(new PageRow(5, "Service"));
        project.HmiElements.Add(new HmiElementRow(7, 5) { Type = 11 });
        project.HmiOperands.Add(new HmiOperandRow(7, Mb, 50, 2));
        return ProjectGraphBuilder.Build(project.Snapshot());
    }

    private static XrefOperandSpec Spec(string text)
    {
        Assert.True(XrefOperandSpec.TryParse(text, out var spec, out _));
        return spec;
    }

    private static GraphQuery Query(int depth, string[]? operands = null, string[]? subroutines = null, string[]? displays = null) =>
        new([.. (operands ?? []).Select(Spec)], subroutines ?? [], displays ?? [], depth);

    private static HashSet<string> Ids(ProjectGraph graph) => graph.Nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);

    private static string Operand(int address) => "operand:" + OperandFormat.Format(Mb, address);

    [Fact]
    public void Select_EmptyQuery_ReturnsWholeGraph()
    {
        var graph = Graph();

        Assert.Same(graph, GraphSelector.Select(graph, Query(1)));
    }

    [Fact]
    public void Select_DepthLimitsNeighborhood_AndAddsContainers()
    {
        var graph = Graph();

        var one = Ids(GraphSelector.Select(graph, Query(1, operands: ["MB 2"])));
        var two = Ids(GraphSelector.Select(graph, Query(2, operands: ["MB 2"])));

        Assert.Equal(
            new HashSet<string>(StringComparer.Ordinal) { Operand(2), "rung:10", "rung:11", "subroutine:1" },
            one);
        Assert.Contains(Operand(1), two);
        Assert.Contains(Operand(3), two);
        Assert.DoesNotContain("rung:12", two);
        Assert.DoesNotContain("subroutine:2", two);
    }

    [Fact]
    public void Select_DepthZero_KeepsOnlyContainment()
    {
        var selected = GraphSelector.Select(Graph(), Query(0, subroutines: ["aux"]));

        Assert.Equal(2, selected.Nodes.Count);
        var edge = Assert.Single(selected.Edges);
        Assert.Equal(GraphEdgeKinds.Contains, edge.Kind);
    }

    [Theory]
    [InlineData("2")]
    [InlineData("AUX")]
    public void Select_SubroutineByIdOrName(string value)
    {
        var ids = Ids(GraphSelector.Select(Graph(), Query(1, subroutines: [value])));

        Assert.Contains("rung:20", ids);
        Assert.Contains(Operand(50), ids);
        Assert.DoesNotContain("rung:10", ids);
    }

    [Theory]
    [InlineData("5")]
    [InlineData("service")]
    public void Select_ScreenByIdOrName_IncludesElements(string value)
    {
        var ids = Ids(GraphSelector.Select(Graph(), Query(1, displays: [value])));

        Assert.Contains("element:7", ids);
        Assert.Contains(Operand(50), ids);
    }

    [Fact]
    public void Select_Unknown_IsFilteredButExternalWritesStay()
    {
        var selected = GraphSelector.Select(Graph(), Query(1, operands: ["MB 2"]));

        var unknown = Assert.Single(selected.Unknown);
        Assert.Equal(GraphIssueCodes.ExternalWrites, unknown.Code);
    }

    [Fact]
    public void Select_Range_TakesExistingOperandsOnly()
    {
        var ids = Ids(GraphSelector.Select(Graph(), Query(0, operands: ["MB 3-9"])));

        Assert.Equal(2, ids.Count);
    }

    [Fact]
    public void Select_UnknownStart_Throws()
    {
        var graph = Graph();

        Assert.Throws<ArgumentException>(() => GraphSelector.Select(graph, Query(1, operands: ["MB 99"])));
        Assert.Throws<ArgumentException>(() => GraphSelector.Select(graph, Query(1, subroutines: ["Missing"])));
        Assert.Throws<ArgumentException>(() => GraphSelector.Select(graph, Query(1, displays: ["99"])));
    }
}
