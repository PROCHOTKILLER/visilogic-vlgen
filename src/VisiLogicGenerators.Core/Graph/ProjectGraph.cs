namespace VisiLogicGenerators.Core.Graph;

/// <summary>Dependency graph of one project (or a selection of it), without file information.</summary>
public sealed record ProjectGraph(
    IReadOnlyList<GraphNode> Nodes,
    IReadOnlyList<GraphEdge> Edges,
    IReadOnlyList<GraphUnknown> Unknown)
{
    // [INTENT AND RATIONALE]
    // Impact analysis needs operand type and address as numbers; parsing them back from the node Id would be fragile.
    internal IReadOnlyDictionary<string, (int Type, int Address)> OperandKeys { get; init; } =
        new Dictionary<string, (int Type, int Address)>(StringComparer.Ordinal);

    internal IReadOnlyList<GraphIndirectBlock> IndirectBlocks { get; init; } = [];
}

/// <summary>Indirectly addressing rung with the first operand of the block it works on.</summary>
internal sealed record GraphIndirectBlock(string Node, int Type, int Address);
