using System.Globalization;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Graph;

/// <summary>Cuts the neighborhood of the queried operands, subroutines and screens out of a graph.</summary>
public static class GraphSelector
{
    /// <exception cref="ArgumentException">A start operand, subroutine or screen does not exist in the project.</exception>
    public static ProjectGraph Select(ProjectGraph graph, GraphQuery query)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfNegative(query.Depth);
        if (query.Operands.Count == 0 && query.Subroutines.Count == 0 && query.Displays.Count == 0)
        {
            return graph;
        }

        var contained = graph.Edges
            .Where(e => e.Kind == GraphEdgeKinds.Contains)
            .ToLookup(e => e.From, e => e.To, StringComparer.Ordinal);
        var containers = graph.Edges
            .Where(e => e.Kind == GraphEdgeKinds.Contains)
            .ToLookup(e => e.To, e => e.From, StringComparer.Ordinal);

        var distance = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var start in Starts(graph, query, contained))
        {
            distance.TryAdd(start, 0);
        }

        Expand(graph, query.Depth, distance);
        foreach (var id in distance.Keys.ToList())
        {
            foreach (var container in containers[id])
            {
                // Containers are context only and are never expanded.
                distance.TryAdd(container, int.MaxValue);
            }
        }

        var selectedEdges = graph.Edges
            .Where(e => distance.TryGetValue(e.From, out var from)
                && distance.TryGetValue(e.To, out var to)
                && (e.Kind == GraphEdgeKinds.Contains || Math.Min(from, to) < query.Depth))
            .ToList();

        return new ProjectGraph(
            graph.Nodes.Where(n => distance.ContainsKey(n.Id)).ToList(),
            selectedEdges,
            graph.Unknown.Where(u => u.Node is null || distance.ContainsKey(u.Node)).ToList())
        {
            OperandKeys = graph.OperandKeys,
            IndirectBlocks = graph.IndirectBlocks.Where(b => distance.ContainsKey(b.Node)).ToList(),
        };
    }

    private static List<string> Starts(ProjectGraph graph, GraphQuery query, ILookup<string, string> contained)
    {
        var starts = new List<string>();
        foreach (var spec in query.Operands)
        {
            // [ERROR HANDLING AND EDGE CASES]
            // A range takes what exists; a single operand that does not exist is most likely a typo.
            var found = graph.OperandKeys
                .Where(k => k.Value.Type == spec.TypeCode && k.Value.Address >= spec.From && k.Value.Address <= spec.To)
                .Select(k => k.Key)
                .ToList();
            if (found.Count == 0 && spec.From == spec.To)
            {
                throw new ArgumentException(Msg.Format(GraphText.Graph_UnknownOperand, spec.Text));
            }

            starts.AddRange(found);
        }

        AddContainers(
            starts, graph, query.Subroutines, GraphNodeKinds.Subroutine, "subroutine:", GraphText.Graph_UnknownSubroutine, contained);
        AddContainers(starts, graph, query.Displays, GraphNodeKinds.Screen, "screen:", GraphText.Graph_UnknownDisplay, contained);
        return starts;
    }

    private static void AddContainers(
        List<string> starts,
        ProjectGraph graph,
        IReadOnlyList<string> requested,
        string kind,
        string prefix,
        string unknownMessage,
        ILookup<string, string> contained)
    {
        if (requested.Count == 0)
        {
            return;
        }

        var candidates = graph.Nodes.Where(n => n.Kind == kind).ToList();
        foreach (var value in requested)
        {
            var matches = candidates.FindAll(n => string.Equals(n.Name, value, StringComparison.OrdinalIgnoreCase));
            if (matches.Count == 0 && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                var id = prefix + number.ToString(CultureInfo.InvariantCulture);
                matches = candidates.FindAll(n => n.Id == id);
            }

            if (matches.Count == 0)
            {
                throw new ArgumentException(Msg.Format(unknownMessage, value));
            }

            foreach (var match in matches)
            {
                starts.Add(match.Id);
                starts.AddRange(contained[match.Id]);
            }
        }
    }

    private static void Expand(ProjectGraph graph, int depth, Dictionary<string, int> distance)
    {
        var neighbors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var edge in graph.Edges)
        {
            if (edge.Kind != GraphEdgeKinds.Contains)
            {
                Link(neighbors, edge.From, edge.To);
                Link(neighbors, edge.To, edge.From);
            }
        }

        var queue = new Queue<string>(distance.Keys);
        while (queue.TryDequeue(out var id))
        {
            var next = distance[id] + 1;
            if (next > depth || !neighbors.TryGetValue(id, out var linked))
            {
                continue;
            }

            foreach (var other in linked)
            {
                if (distance.TryAdd(other, next))
                {
                    queue.Enqueue(other);
                }
            }
        }
    }

    private static void Link(Dictionary<string, List<string>> neighbors, string from, string to)
    {
        if (!neighbors.TryGetValue(from, out var linked))
        {
            linked = [];
            neighbors[from] = linked;
        }

        linked.Add(to);
    }
}
