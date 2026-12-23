namespace VisiLogicGenerators.Core.Graph;

/// <summary>Values of <see cref="GraphNode.Kind"/>.</summary>
public static class GraphNodeKinds
{
    public const string Operand = "operand";
    public const string Subroutine = "subroutine";
    public const string Rung = "rung";
    public const string Screen = "screen";
    public const string Element = "element";
    public const string Table = "table";
    public const string Io = "io";

    /// <summary>Owner of an operand reference that is neither an HMI element nor a screen (trend, curve).</summary>
    public const string Ref = "ref";
}

/// <summary>Values of <see cref="GraphEdge.Kind"/>; an edge points in the direction of the data flow.</summary>
public static class GraphEdgeKinds
{
    public const string Read = "read";
    public const string Write = "write";
    public const string Unknown = "unknown";
    public const string Display = "display";
    public const string Touch = "touch";
    public const string Call = "call";
    public const string Load = "load";
    public const string Jump = "jump";
    public const string Contains = "contains";
    public const string Io = "io";
}

/// <summary>Graph node; optional properties depend on <see cref="Kind"/> and are not written to JSON when null.</summary>
/// <param name="Id">Stable identifier, e.g. <c>operand:MB 23</c>, <c>rung:12</c>, <c>element:7</c>.</param>
/// <param name="Kind">One of <see cref="GraphNodeKinds"/>.</param>
/// <param name="Label">Short text for renderers.</param>
public sealed record GraphNode(string Id, string Kind, string Label)
{
    public string? Subroutine { get; init; }

    public int? Number { get; init; }

    public string? Comment { get; init; }

    public int? StripId { get; init; }

    public string? Operand { get; init; }

    public string? Description { get; init; }

    public string? PowerUp { get; init; }

    public string? TypeName { get; init; }

    public int? Screen { get; init; }

    public string? Text { get; init; }

    public string? Name { get; init; }
}

/// <summary>One use behind an edge: ladder element and pin, or HMI element type and purpose.</summary>
public sealed record GraphUse(string? Element, string? Pin, string? Purpose, bool? Inferred);

/// <summary>Edge between two nodes; all uses with the same ends and kind are merged.</summary>
public sealed record GraphEdge(string From, string To, string Kind, IReadOnlyList<GraphUse> Uses);

/// <summary>Something that the graph cannot determine; see <see cref="GraphIssueCodes"/>.</summary>
public sealed record GraphUnknown(string Code, string Reason, string? Node, string? Element, string? Operand);

/// <summary>Result of <c>vlgen graph</c> (serialized to camelCase JSON).</summary>
public sealed record GraphReport(
    string File,
    string Kind,
    IReadOnlyList<GraphNode> Nodes,
    IReadOnlyList<GraphEdge> Edges,
    IReadOnlyList<GraphUnknown> Unknown);
