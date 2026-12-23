using System.Globalization;
using System.Text;

namespace VisiLogicGenerators.Core.Graph;

/// <summary>Text formats of the graph for diagram tools.</summary>
public static class GraphRenderer
{
    private const int MaxLabelLength = 60;

    /// <summary>Mermaid flowchart; node ids are neutral so that operand and screen names cannot break the syntax.</summary>
    public static string Mermaid(GraphReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var text = new StringBuilder("flowchart LR\n");
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var node in report.Nodes)
        {
            var id = "n" + (ids.Count + 1).ToString(CultureInfo.InvariantCulture);
            ids[node.Id] = id;
            text.Append("  ").Append(id).Append("[\"").Append(MermaidLabel(node.Label)).Append("\"]\n");
        }

        foreach (var edge in report.Edges)
        {
            if (ids.TryGetValue(edge.From, out var from) && ids.TryGetValue(edge.To, out var to))
            {
                text.Append("  ").Append(from).Append(" -->|").Append(edge.Kind).Append("| ").Append(to).Append('\n');
            }
        }

        for (var i = 0; i < report.Unknown.Count; i++)
        {
            var unknown = report.Unknown[i];
            var id = "u" + (i + 1).ToString(CultureInfo.InvariantCulture);
            text.Append("  ").Append(id).Append("[\"").Append(MermaidLabel(UnknownLabel(unknown))).Append("\"]:::unknown\n");
            if (unknown.Node is not null && ids.TryGetValue(unknown.Node, out var target))
            {
                text.Append("  ").Append(id).Append(" -.-> ").Append(target).Append('\n');
            }
        }

        if (report.Unknown.Count > 0)
        {
            text.Append("  classDef unknown stroke-dasharray: 5 5\n");
        }

        return text.ToString();
    }

    /// <summary>Graphviz digraph.</summary>
    public static string Dot(GraphReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var text = new StringBuilder("digraph vlgen {\n  rankdir=LR;\n  node [shape=box];\n");
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in report.Nodes)
        {
            known.Add(node.Id);
            text.Append("  ").Append(Quote(node.Id)).Append(" [label=").Append(Quote(node.Label)).Append("];\n");
        }

        foreach (var edge in report.Edges)
        {
            text.Append("  ").Append(Quote(edge.From)).Append(" -> ").Append(Quote(edge.To))
                .Append(" [label=").Append(Quote(edge.Kind)).Append("];\n");
        }

        for (var i = 0; i < report.Unknown.Count; i++)
        {
            var unknown = report.Unknown[i];
            var id = Quote("unknown:" + (i + 1).ToString(CultureInfo.InvariantCulture));
            text.Append("  ").Append(id).Append(" [label=").Append(Quote(UnknownLabel(unknown))).Append(", style=dashed];\n");
            if (unknown.Node is not null && known.Contains(unknown.Node))
            {
                text.Append("  ").Append(id).Append(" -> ").Append(Quote(unknown.Node)).Append(" [style=dashed];\n");
            }
        }

        return text.Append("}\n").ToString();
    }

    private static string UnknownLabel(GraphUnknown unknown)
    {
        var label = unknown.Code;
        if (unknown.Element is not null)
        {
            label += " " + unknown.Element;
        }

        if (unknown.Operand is not null)
        {
            label += " " + unknown.Operand;
        }

        return label + ": " + unknown.Reason;
    }

    private static string SingleLine(string value) => value.ReplaceLineEndings(" ");

    private static string MermaidLabel(string value)
    {
        var line = SingleLine(value);
        if (line.Length > MaxLabelLength)
        {
            line = line[..MaxLabelLength];
        }

        // [ALGORITHM AND MATH]
        // One pass over the characters, so the '#' of an entity produced here is never escaped a second time.
        var escaped = new StringBuilder(line.Length);
        foreach (var character in line)
        {
            _ = character switch
            {
                '"' => escaped.Append("#quot;"),
                '<' => escaped.Append("#lt;"),
                '>' => escaped.Append("#gt;"),
                '&' => escaped.Append("#amp;"),
                '#' => escaped.Append("#35;"),
                _ => escaped.Append(character),
            };
        }

        return escaped.ToString();
    }

    private static string Quote(string value) =>
        "\"" + SingleLine(value).Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
}
