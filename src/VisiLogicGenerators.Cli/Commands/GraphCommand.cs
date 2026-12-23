using System.Text.Json.Nodes;
using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.Graph;
using VisiLogicGenerators.Core.Inspection.Xref;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>
/// <c>vlgen graph --file file [--operand ...] [--subroutine ...] [--display ...] [--depth n] [--format json|mermaid|dot]</c>
/// (read-only): the dependency graph of a project around the selected targets, or the whole project without a target.
/// </summary>
internal static class GraphCommand
{
    private const int MaxMessages = 50;

    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(context);

        var operandTexts = new List<string>();
        var subroutines = new List<string>();
        var displays = new List<string>();
        var rest = CliOptions.TakeRepeated(args, "--operand", operandTexts);
        rest = CliOptions.TakeRepeated(rest, "--subroutine", subroutines);
        rest = CliOptions.TakeRepeated(rest, "--display", displays);

        var options = CliOptions.Parse(rest);
        var file = options.Require("--file");
        var depth = options.GetInt("--depth", 1);
        var format = (options.Get("--format") ?? "json").ToLowerInvariant();
        if (format is not ("json" or "mermaid" or "dot"))
        {
            throw new UsageException(Msg.Format(CliText.Graph_FormatInvalid, format));
        }

        var graph = Read(context, file, new GraphQuery(ParseOperands(operandTexts), subroutines, displays, depth));
        var report = graph.Report;
        var diagram = format switch
        {
            "mermaid" => GraphRenderer.Mermaid(report),
            "dot" => GraphRenderer.Dot(report),
            _ => null,
        };

        var result = new ToolResult("graph")
        {
            DryRun = context.DryRun,
            RawText = diagram,
            Data = diagram is null
                ? GraphJson.ToJson(report)
                : new JsonObject { ["format"] = format, ["text"] = diagram },
        };
        foreach (var issue in graph.Issues)
        {
            result.Issues.Add(issue);
        }

        result.Summary["kind"] = report.Kind;
        result.Summary["nodes"] = report.Nodes.Count;
        result.Summary["edges"] = report.Edges.Count;
        result.Summary["unknown"] = report.Unknown.Count;

        result.Messages.Add(Msg.Format(CliText.Xref_File, report.File, report.Kind));
        result.Messages.Add(Msg.Format(CliText.Graph_Counts, report.Nodes.Count, report.Edges.Count, report.Unknown.Count));
        foreach (var edge in report.Edges.Take(MaxMessages))
        {
            result.Messages.Add($"  {edge.From} -{edge.Kind}-> {edge.To}");
        }

        if (report.Edges.Count > MaxMessages)
        {
            result.Messages.Add(Msg.Format(CliText.Diff_More, report.Edges.Count - MaxMessages));
        }

        return result;
    }

    private static List<XrefOperandSpec> ParseOperands(List<string> texts)
    {
        var operands = new List<XrefOperandSpec>();
        foreach (var text in texts)
        {
            if (!XrefOperandSpec.TryParse(text, out var spec, out var error))
            {
                throw new UsageException(Msg.Format(CliText.Xref_OperandError, error));
            }

            operands.Add(spec);
        }

        return operands;
    }

    // [ERROR HANDLING AND EDGE CASES]
    // Only a plain ArgumentException means a target that the project does not contain; the derived types are programming errors.
    private static GraphResult Read(CommandContext context, string file, GraphQuery query)
    {
        try
        {
            return ProjectGrapher.Graph(context.Database, file, query);
        }
        catch (ArgumentException ex) when (ex.GetType() == typeof(ArgumentException))
        {
            throw new UsageException(ex.Message);
        }
    }
}
