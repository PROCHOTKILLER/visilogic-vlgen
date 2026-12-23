using VisiLogicGenerators.Core.Graph;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Inspection.Xref;
using VisiLogicGenerators.Core.Subroutines;
using static VisiLogicGenerators.Tests.GraphFixture;

namespace VisiLogicGenerators.Tests;

public sealed class ProjectGraphBuilderTests
{
    private const int Mb = OperandTypeCodes.Mb;
    private const int Mi = OperandTypeCodes.Mi;

    private static GraphFixture Project()
    {
        var project = new GraphFixture();
        project.Functions.Add(new LadderFunctionRow(2, "Aux", 3));
        project.Logic(10, (OperandTypeCodes.Input, 0), (OperandTypeCodes.Output, 0));
        project.Rung(11)
            .Element(11, (int)VlxOpcode.Inc, In(Mi, 1))
            .Element(11, Contact, Out(Mb, 9))
            .Element(11, (int)VlxOpcode.CallSub, In(OperandTypeCodes.SubroutineCall, 2))
            .Element(11, 603, In(OperandTypeCodes.HmiPage, 2))
            .Element(11, 600, In(29, 10));
        project.Rung(20, 2)
            .Element(20, 1217, In(Mi, 5), Out(Mi, 6, 1))
            .Element(20, 1402, In(Mi, 7));
        project.Operands.Add(new OperandRow(Mb, 40, "Start button", "1", true));
        project.Pages.Add(new PageRow(2, "Start"));
        project.HmiElements.Add(new HmiElementRow(7, 2) { Type = 11 });
        project.HmiElements.Add(new HmiElementRow(8, 2) { Type = 5, VarKeyPadEntry = 1 });
        project.HmiOperands.Add(new HmiOperandRow(7, Mb, 40, 2));
        project.HmiOperands.Add(new HmiOperandRow(8, Mi, 1, 1));
        project.HwElements.Add(new HwElementRow(1, "V350", 0, 0) { ElementId = 1 });
        project.HwOperands.Add(new HwOperandRow(OperandTypeCodes.Input, 0) { ElementId = 1 });
        project.HwOperands.Add(new HwOperandRow(OperandTypeCodes.Output, 0) { ElementId = 1 });
        return project;
    }

    private static string Operand(int type, int address) => "operand:" + OperandFormat.Format(type, address);

    private static void AssertEdge(ProjectGraph graph, string from, string to, string kind) =>
        Assert.Contains(graph.Edges, e => e.From == from && e.To == to && e.Kind == kind);

    [Fact]
    public void Build_CreatesEveryEdgeKind()
    {
        var graph = ProjectGraphBuilder.Build(Project().Snapshot());

        AssertEdge(graph, Operand(OperandTypeCodes.Input, 0), "rung:10", GraphEdgeKinds.Read);
        AssertEdge(graph, "rung:10", Operand(OperandTypeCodes.Output, 0), GraphEdgeKinds.Write);
        AssertEdge(graph, Operand(Mi, 1), "rung:11", GraphEdgeKinds.Read);
        AssertEdge(graph, "rung:11", Operand(Mi, 1), GraphEdgeKinds.Write);
        AssertEdge(graph, Operand(Mb, 9), "rung:11", GraphEdgeKinds.Unknown);
        AssertEdge(graph, "rung:11", "subroutine:2", GraphEdgeKinds.Call);
        AssertEdge(graph, "rung:11", "screen:2", GraphEdgeKinds.Load);
        AssertEdge(graph, "rung:11", "rung:10", GraphEdgeKinds.Jump);
        AssertEdge(graph, "element:7", Operand(Mb, 40), GraphEdgeKinds.Touch);
        AssertEdge(graph, Operand(Mi, 1), "element:8", GraphEdgeKinds.Display);
        AssertEdge(graph, "element:8", Operand(Mi, 1), GraphEdgeKinds.Touch);
        AssertEdge(graph, "subroutine:1", "rung:10", GraphEdgeKinds.Contains);
        AssertEdge(graph, "screen:2", "element:7", GraphEdgeKinds.Contains);
        AssertEdge(graph, "io:1:" + OperandFormat.Format(OperandTypeCodes.Input, 0), Operand(OperandTypeCodes.Input, 0), GraphEdgeKinds.Io);
        AssertEdge(graph, Operand(OperandTypeCodes.Output, 0), "io:1:" + OperandFormat.Format(OperandTypeCodes.Output, 0), GraphEdgeKinds.Io);
    }

    [Fact]
    public void Build_NodesCarryData_AndPseudoOperandsAreNotNodes()
    {
        var graph = ProjectGraphBuilder.Build(Project().Snapshot());

        var operand = Assert.Single(graph.Nodes, n => n.Id == Operand(Mb, 40));
        Assert.Equal("Start button", operand.Description);
        Assert.Equal("1", operand.PowerUp);
        var rung = Assert.Single(graph.Nodes, n => n.Id == "rung:20");
        Assert.Equal("Aux", rung.Subroutine);
        Assert.Equal(1, rung.Number);
        Assert.DoesNotContain(graph.Nodes, n => n.Id == Operand(OperandTypeCodes.SubroutineCall, 2));
        Assert.DoesNotContain(graph.Nodes, n => n.Id == Operand(OperandTypeCodes.HmiPage, 2));
    }

    [Fact]
    public void Build_Unknown_ReportsEveryCodeAndExternalWritesOnce()
    {
        var graph = ProjectGraphBuilder.Build(Project().Snapshot());

        Assert.Contains(graph.Unknown, u => u.Code == GraphIssueCodes.UnknownElementCode && u.Node == "rung:20");
        Assert.Contains(
            graph.Unknown,
            u => u.Code == GraphIssueCodes.IndirectAddressing && u.Node == "rung:20" && u.Operand == OperandFormat.Format(Mi, 5));
        Assert.Contains(graph.Unknown, u => u.Code == GraphIssueCodes.DataTableBlock && u.Node == "rung:20");
        Assert.Single(graph.Unknown, u => u.Code == GraphIssueCodes.ExternalWrites);
    }

    [Fact]
    public void Build_UsesAgreeWithXref()
    {
        var snapshot = Project().Snapshot();
        var graph = ProjectGraphBuilder.Build(snapshot);

        foreach (var node in graph.Nodes.Where(n => n.Kind == GraphNodeKinds.Operand))
        {
            Assert.True(XrefOperandSpec.TryParse(node.Operand, out var spec, out _));
            var item = Assert.Single(Assert.Single(XrefBuilder.Build("p.vlp", "vlp", snapshot, [spec]).Report.Queries).Items);

            var expected = new List<string>();
            foreach (var use in item.Ladder)
            {
                foreach (var kind in Kinds(use.Access, GraphEdgeKinds.Read, GraphEdgeKinds.Write))
                {
                    expected.Add($"{kind} rung:{use.StripId} {use.Element} {use.Pin}");
                }
            }

            var actual = new List<string>();
            foreach (var edge in graph.Edges.Where(e => e.Kind is GraphEdgeKinds.Read or GraphEdgeKinds.Write or GraphEdgeKinds.Unknown))
            {
                if (edge.From == node.Id || edge.To == node.Id)
                {
                    var rung = edge.From == node.Id ? edge.To : edge.From;
                    actual.AddRange(edge.Uses
                        .Where(u => u.Purpose is null)
                        .Where(_ => rung.StartsWith("rung:", StringComparison.Ordinal))
                        .Select(u => $"{edge.Kind} {rung} {u.Element} {u.Pin}"));
                }
            }

            Assert.Equal(expected.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));

            var hmiUses = item.Hmi.Sum(u => Kinds(u.Access, GraphEdgeKinds.Display, GraphEdgeKinds.Touch).Length);
            var hmiEdges = graph.Edges
                .Where(e => (e.From == node.Id || e.To == node.Id) && e.Kind is GraphEdgeKinds.Display or GraphEdgeKinds.Touch)
                .Sum(e => e.Uses.Count);
            Assert.Equal(hmiUses, hmiEdges);
        }
    }

    [Fact]
    public void Build_IsIndependentOfRowOrder()
    {
        static string Json(InspectionSnapshot snapshot)
        {
            var graph = ProjectGraphBuilder.Build(snapshot);
            return GraphJson.ToJson(new GraphReport("p.vlp", "vlp", graph.Nodes, graph.Edges, graph.Unknown)).ToJsonString();
        }

        Assert.Equal(Json(Project().Snapshot()), Json(Project().Snapshot(reversed: true)));
    }

    private static string[] Kinds(string access, string read, string write) => access switch
    {
        XrefAccess.Read => [read],
        XrefAccess.Write => [write],
        XrefAccess.ReadWrite => [read, write],
        _ => [GraphEdgeKinds.Unknown],
    };
}
