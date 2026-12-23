using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Graph;

/// <summary>Graph of a project file with the findings of reading it.</summary>
public sealed record GraphResult(GraphReport Report, IReadOnlyList<ToolIssue> Issues);

/// <summary>Facade of <c>vlgen graph</c>.</summary>
public static class ProjectGrapher
{
    private const int MaxListed = 10;

    public static GraphResult Graph(VisiLogicDatabaseOptions database, string path, GraphQuery query)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(query);

        // Displays are read for the element texts; operand references for HMI column operands.
        var reading = ProjectReading.Read(
            database, path, InspectSections.Ladder | InspectSections.Displays, operandRefs: true);
        var graph = GraphSelector.Select(ProjectGraphBuilder.Build(reading.Snapshot, reading.Report.Displays), query);
        var report = new GraphReport(reading.Report.File, reading.Report.Kind, graph.Nodes, graph.Edges, graph.Unknown);
        return new GraphResult(report, [.. reading.Issues, .. Findings(graph.Unknown)]);
    }

    /// <summary>One finding per code for everything the project file cannot prove.</summary>
    internal static List<ToolIssue> Findings(IReadOnlyList<GraphUnknown> unknown)
    {
        var findings = new List<ToolIssue>();
        foreach (var group in unknown.GroupBy(u => u.Code, StringComparer.Ordinal))
        {
            var entries = group.ToList();
            var positions = entries
                .Select(u => string.Join(' ', new[] { u.Node, u.Element, u.Operand }.Where(p => p is not null)))
                .Where(p => p.Length > 0)
                .ToList();
            var message = entries[0].Reason;
            if (positions.Count > 0)
            {
                var list = Msg.Format(GraphText.Graph_UnknownFinding, positions.Count, string.Join("; ", positions.Take(MaxListed)));

                // The GRF001 reason names one opcode only, so it cannot stand for the whole group.
                message = group.Key == GraphIssueCodes.UnknownElementCode ? list : message + " " + list;
            }

            findings.Add(new ToolIssue(ToolIssueSeverity.Info, group.Key, message));
        }

        return findings;
    }
}
