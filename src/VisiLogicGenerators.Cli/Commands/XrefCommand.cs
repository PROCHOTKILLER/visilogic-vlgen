using System.Globalization;
using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Inspection.Xref;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>
/// <c>vlgen xref --file file --operand "&lt;type&gt; &lt;address&gt;[-&lt;address&gt;]" [--operand ...]</c> (read-only): where an operand is used
/// in the ladder, HMI and trends, and whether it is assigned to hardware.
/// </summary>
internal static class XrefCommand
{
    private const string OperandOption = "--operand";

    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(context);

        // [ARCHITECTURE AND ADR]
        // CliOptions keeps a single value per key, while xref accepts several --operand options, so they are collected here
        // by scanning the arguments, and the rest (e.g. --file) is handed over to CliOptions.
        var operandTexts = new List<string>();
        var rest = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (!string.Equals(args[i], OperandOption, StringComparison.OrdinalIgnoreCase))
            {
                rest.Add(args[i]);
                continue;
            }

            if (i + 1 >= args.Length)
            {
                throw new UsageException(CliText.Xref_OperandNeedsValue);
            }

            operandTexts.Add(args[++i]);
        }

        var options = CliOptions.Parse([.. rest]);
        var file = options.Require("--file");
        if (operandTexts.Count == 0)
        {
            throw new UsageException(CliText.Xref_OperandMissing);
        }

        var queries = new List<XrefOperandSpec>();
        foreach (var text in operandTexts)
        {
            if (!XrefOperandSpec.TryParse(text, out var spec, out var error))
            {
                throw new UsageException(Msg.Format(CliText.Xref_OperandError, error));
            }

            queries.Add(spec);
        }

        var xref = ProjectInspector.CrossReference(context.Database, file, queries);
        var report = xref.Report;

        // Xref writes no files, so --dry-run does not change its behavior.
        var result = new ToolResult("xref") { DryRun = context.DryRun, Data = InspectionJson.ToJson(report) };
        foreach (var issue in xref.Issues)
        {
            result.Issues.Add(issue);
        }

        result.Summary["kind"] = report.Kind;
        result.Summary["queries"] = report.Queries.Count;
        result.Summary["ladderReads"] = report.Queries.Sum(q => q.Summary.Reads);
        result.Summary["ladderWrites"] = report.Queries.Sum(q => q.Summary.Writes);
        result.Summary["hmiUses"] = report.Queries.Sum(q => q.Summary.HmiUses);
        FillMessages(result, report);
        return result;
    }

    private static void FillMessages(ToolResult result, XrefReport report)
    {
        var messages = result.Messages;
        messages.Add(Msg.Format(CliText.Xref_File, report.File, report.Kind));
        foreach (var query in report.Queries)
        {
            messages.Add(Msg.Format(CliText.Xref_Query, query.Query, query.Summary.Reads, query.Summary.Writes, query.Summary.HmiUses, query.Items.Count));
            foreach (var item in query.Items)
            {
                var head = Msg.Format(CliText.Xref_Item, item.Operand, item.Summary.Reads, item.Summary.Writes, item.Summary.HmiUses);
                if (item.Description is not null)
                {
                    head += $" // {item.Description}";
                }

                if (item.PowerUp is not null)
                {
                    head += Msg.Format(CliText.Xref_PowerUp, item.PowerUp);
                }

                if (item.HardwareIo)
                {
                    head += CliText.Xref_HardwareIo;
                }

                messages.Add(head);
                foreach (var use in item.Ladder)
                {
                    messages.Add(
                        Msg.Format(
                            CliText.Xref_LadderUse,
                            use.Subroutine,
                            use.Rung,
                            use.X,
                            use.Y,
                            use.Element,
                            use.Pin,
                            use.Access,
                            use.Inferred == true ? CliText.Xref_Inferred : string.Empty));
                }

                foreach (var use in item.Hmi)
                {
                    var where = use.Screen is { } screen
                        ? Msg.Format(CliText.Xref_Screen, screen) + (use.ScreenName is null ? string.Empty : $" {use.ScreenName}")
                        : $"{use.Source} {use.OwnerId?.ToString(CultureInfo.InvariantCulture)}".TrimEnd();
                    messages.Add($"    HMI {where} {use.Purpose} {use.Access}");
                }
            }
        }
    }
}
