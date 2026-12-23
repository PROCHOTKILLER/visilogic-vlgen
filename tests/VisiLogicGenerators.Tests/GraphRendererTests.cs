using VisiLogicGenerators.Core.Graph;

namespace VisiLogicGenerators.Tests;

public sealed class GraphRendererTests
{
    private static GraphReport Report(string label) => new(
        "p.vlp",
        "vlp",
        [new GraphNode("operand:MB 1", GraphNodeKinds.Operand, label), new GraphNode("rung:10", GraphNodeKinds.Rung, "Main #1")],
        [new GraphEdge("operand:MB 1", "rung:10", GraphEdgeKinds.Read, [])],
        [new GraphUnknown(GraphIssueCodes.DataTableBlock, "reason", "rung:10", "fb-1402", null)]);

    [Fact]
    public void Mermaid_UsesNeutralIdsAndEscapesLabels()
    {
        var text = GraphRenderer.Mermaid(Report("a \"b\" <c> & #1\r\nd"));

        Assert.StartsWith("flowchart LR\n", text, StringComparison.Ordinal);
        Assert.Contains("n1[\"a #quot;b#quot; #lt;c#gt; #amp; #35;1 d\"]", text, StringComparison.Ordinal);
        Assert.Contains("n1 -->|read| n2", text, StringComparison.Ordinal);
        Assert.Contains("u1 -.-> n2", text, StringComparison.Ordinal);
        Assert.Contains("classDef unknown", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Mermaid_TruncatesLongLabels()
    {
        var text = GraphRenderer.Mermaid(Report(new string('x', 100)));

        Assert.Contains("n1[\"" + new string('x', 60) + "\"]", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Dot_EscapesBackslashAndQuote()
    {
        var text = GraphRenderer.Dot(Report("a\\b \"c\""));

        Assert.StartsWith("digraph ", text, StringComparison.Ordinal);
        Assert.Contains("label=\"a\\\\b \\\"c\\\"\"", text, StringComparison.Ordinal);
        Assert.Contains("\"operand:MB 1\" -> \"rung:10\" [label=\"read\"];", text, StringComparison.Ordinal);
        Assert.Contains("style=dashed", text, StringComparison.Ordinal);
    }
}
