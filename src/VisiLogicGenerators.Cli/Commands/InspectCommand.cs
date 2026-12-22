using System.Globalization;
using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>
/// <c>vlgen inspect --file file [--section hardware,subroutines,operands,displays,trends,tables,ladder] [--subroutine name] [--display id|name[,...]]</c>
/// (read-only); the <c>ladder</c> section is not part of the default <c>all</c>, and <c>--display</c> requires the <c>displays</c> section.
/// </summary>
internal static class InspectCommand
{
    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var options = CliOptions.Parse(args);
        var file = options.Require("--file");

        InspectSections sections;
        try
        {
            sections = InspectSectionsParser.Parse(options.Get("--section"));
        }
        catch (ArgumentException ex)
        {
            throw new UsageException(ex.Message);
        }

        var subroutine = options.Get("--subroutine");
        if (subroutine is not null && !sections.HasFlag(InspectSections.Ladder))
        {
            throw new UsageException(CliText.Inspect_SubroutineNeedsLadder);
        }

        var displayOption = options.Get("--display");
        List<string>? displays = null;
        if (displayOption is not null)
        {
            if (!sections.HasFlag(InspectSections.Displays))
            {
                throw new UsageException(CliText.Inspect_DisplayNeedsDisplays);
            }

            displays = displayOption
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
            if (displays.Count == 0)
            {
                throw new UsageException(CliText.Inspect_DisplayNeedsOne);
            }
        }

        InspectionResult inspection;
        try
        {
            inspection = ProjectInspector.Inspect(context.Database, file, sections, subroutine, displays);
        }
        catch (DisplayNotFoundException ex)
        {
            throw new UsageException(ex.Message);
        }

        var report = inspection.Report;

        // Inspect writes no files, so --dry-run does not change its behavior.
        var result = new ToolResult("inspect") { DryRun = context.DryRun, Data = InspectionJson.ToJson(report) };
        foreach (var issue in inspection.Issues)
        {
            result.Issues.Add(issue);
        }

        FillSummary(result, report);
        FillMessages(result, report);
        return result;
    }

    private static void FillSummary(ToolResult result, InspectionReport report)
    {
        result.Summary["kind"] = report.Kind;
        if (report.Hardware?.PlcModel is { } model)
        {
            result.Summary["plcModel"] = model;
        }

        if (report.Subroutines is not null)
        {
            result.Summary["subroutines"] = report.Subroutines.Count;
            result.Summary["rungs"] = report.Subroutines.Sum(s => s.Rungs);
        }

        if (report.Operands is not null)
        {
            result.Summary["operands"] = report.Operands.Sum(o => o.Count);
        }

        if (report.Displays is not null)
        {
            result.Summary["displays"] = report.Displays.Count;
        }

        if (report.Trends is not null)
        {
            result.Summary["trends"] = report.Trends.Count;
        }

        if (report.Tables is not null)
        {
            result.Summary["tables"] = report.Tables.Count;
        }

        if (report.DataTables is not null)
        {
            result.Summary["dataTables"] = report.DataTables.Count;
        }

        if (report.Ladder is not null)
        {
            result.Summary["ladderSubroutines"] = report.Ladder.Count;
            result.Summary["ladderRungs"] = report.Ladder.Sum(s => s.Rungs.Count);
        }
    }

    private static void FillMessages(ToolResult result, InspectionReport report)
    {
        var messages = result.Messages;
        messages.Add(
            Msg.Format(
                CliText.Inspect_File,
                report.File,
                report.Kind,
                report.DatabaseEntry is null ? string.Empty : Msg.Format(CliText.Inspect_FileEntry, report.DatabaseEntry)));

        if (report.Hardware is { } hardware)
        {
            messages.Add(Msg.Format(CliText.Inspect_Controller, hardware.PlcModel ?? CliText.Inspect_Unknown, hardware.IoAssignments));
            foreach (var element in hardware.Elements)
            {
                AddHardwareElementMessages(messages, element);
            }
        }

        if (report.Subroutines is not null)
        {
            messages.Add(Msg.Format(CliText.Inspect_Subroutines, report.Subroutines.Count));
            foreach (var sub in report.Subroutines)
            {
                messages.Add(Msg.Format(CliText.Inspect_SubroutineRow, sub.Id, sub.Name, sub.Rungs));
            }
        }

        if (report.Operands is not null)
        {
            messages.Add(CliText.Inspect_Operands);
            foreach (var type in report.Operands)
            {
                messages.Add(Msg.Format(CliText.Inspect_OperandRow, type.Type, type.Count, type.Ranges));
            }
        }

        if (report.Displays is not null)
        {
            messages.Add(Msg.Format(CliText.Inspect_Displays, report.Displays.Count));
            foreach (var display in report.Displays)
            {
                messages.Add(Msg.Format(CliText.Inspect_DisplayRow, display.Id, display.Name, display.Elements));
                foreach (var detail in display.Details ?? [])
                {
                    messages.Add(FormatDisplayElement(detail));
                }
            }
        }

        if (report.Trends is not null)
        {
            messages.Add(Msg.Format(CliText.Inspect_Trends, report.Trends.Count));
            foreach (var trend in report.Trends)
            {
                messages.Add(Msg.Format(CliText.Inspect_TrendRow, trend.Id, trend.Name, trend.SamplingInterval, trend.HistoryPoints, trend.Curves));
            }
        }

        if (report.Tables is not null)
        {
            messages.Add(Msg.Format(CliText.Inspect_Tables, report.Tables.Count));
        }

        if (report.DataTables is { } dataTables)
        {
            messages.Add(Msg.Format(CliText.Inspect_DataTables, dataTables.Count));
            foreach (var table in dataTables)
            {
                var columns = string.Join(", ", table.Columns.Select(c => string.Create(
                    CultureInfo.InvariantCulture,
                    $"{c.Name} {c.Type}{(c.Elements > 1 ? $" x{c.Elements}" : string.Empty)}")));
                messages.Add(Msg.Format(CliText.Inspect_DataTableRow, table.Id, table.Name, table.Rows, columns));
            }
        }

        if (report.Ladder is not null)
        {
            AddLadderMessages(messages, report.Ladder);
        }
    }

    // [INTENT AND RATIONALE]
    // Rail modules (GeneralType 3) keep the existing line; other elements get a line only when they have I/O data.
    // Below it: ID and PNP with the input/output ranges, and one line per Memory Linked IO. The output is pure ASCII in the
    // generated parts (translated words may contain non-ASCII letters in text mode).
    private static void AddHardwareElementMessages(IList<string> messages, HardwareElementInfo element)
    {
        var hasDetails = element.Inputs is not null || element.Outputs is not null || element.MemoryLinked is not null
            || element.InputsPnp is not null || element.OutputsPnp is not null;
        if (element.GeneralType == 3)
        {
            messages.Add(Msg.Format(CliText.Inspect_Module, element.Model, element.Rail, element.Position));
        }
        else if (hasDetails)
        {
            messages.Add(Msg.Format(CliText.Inspect_ElementLine, element.Model, element.GeneralType));
        }

        if (!hasDetails)
        {
            return;
        }

        var parts = new List<string>();
        if (element.ElementId is { } id)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"ID {id}"));
        }

        if (element.InputsPnp is not null)
        {
            parts.Add(Msg.Format(CliText.Inspect_PnpIn, element.InputsPnp));
        }

        if (element.OutputsPnp is not null)
        {
            parts.Add(Msg.Format(CliText.Inspect_PnpOut, element.OutputsPnp));
        }

        if (element.Inputs is not null)
        {
            parts.Add("I " + FormatRangeList(element.Inputs));
        }

        if (element.Outputs is not null)
        {
            parts.Add("O " + FormatRangeList(element.Outputs));
        }

        if (parts.Count > 0)
        {
            messages.Add("    " + string.Join(", ", parts));
        }

        foreach (var linked in element.MemoryLinked ?? [])
        {
            messages.Add("    " + FormatMemoryLinked(linked));
        }
    }

    private static string FormatRangeList(IReadOnlyList<HardwareAddressRange> ranges) =>
        string.Join(',', ranges.Select(r => r.From == r.To
            ? r.From.ToString(CultureInfo.InvariantCulture)
            : string.Create(CultureInfo.InvariantCulture, $"{r.From}-{r.To}")));

    private static string FormatMemoryLinked(HardwareMemoryLinkedInfo linked)
    {
        var kind = linked.Kind switch
        {
            "AnalogInput" => "AI",
            "AnalogOutput" => "AO",
            "HighSpeedInput" => "HSC",
            "Temperature" => "TEMP",
            "CounterReload" => "Reload",
            "Pwm" => "PWM",
            "LoadCell" => "LoadCell",
            "FastOutput" => "FastOut",
            _ => string.Create(CultureInfo.InvariantCulture, $"GT{linked.IoGeneralType}"),
        };
        var text = string.Create(CultureInfo.InvariantCulture, $"{kind} #{linked.IoGeneralIndex} ")
            + (linked.Mode ?? Msg.Format(CliText.Inspect_MemoryLinkedType, linked.IoType));
        if (linked.Filter is not null)
        {
            text += Msg.Format(CliText.Inspect_Filter, linked.Filter);
        }

        if (linked.Fast == true)
        {
            text += " fast";
        }

        var operands = linked.Operands.Select(o => string.Create(
            CultureInfo.InvariantCulture,
            $"{o.Type} {o.Address}{(o.NetworkId is { } net ? $" (net {net})" : string.Empty)}"));
        return text + ": " + string.Join(", ", operands);
    }

    // One line per screen element: id, type, geometry, text and operands by purpose.
    private static string FormatDisplayElement(DisplayElementInfo element)
    {
        var line = Msg.Format(CliText.Inspect_DisplayElementHead, element.Id, element.TypeName);
        if (element.X is { } x && element.Y is { } y)
        {
            line += string.Create(CultureInfo.InvariantCulture, $" ({x},{y})");
        }

        if (element.W is { } w && element.H is { } h)
        {
            line += string.Create(CultureInfo.InvariantCulture, $" {w}x{h}");
        }

        if (element.VarTypeName is not null)
        {
            line += " " + element.VarTypeName;
        }

        var text = element.Txt1 ?? element.Text;
        if (text is not null)
        {
            line += $" '{text}'";
        }

        if (element.Operands is { Count: > 0 } operands)
        {
            line += " " + string.Join(", ", operands.Select(o => $"{o.Purpose}={o.Operand}"));
        }

        return line;
    }

    // [INTENT AND RATIONALE]
    // One line per element: the agent sees the rung number, the position, the type name (the same as in 'expect.type') and the operands on the pins.
    private static void AddLadderMessages(IList<string> messages, IReadOnlyList<LadderSubroutineInfo> ladder)
    {
        foreach (var sub in ladder)
        {
            messages.Add(Msg.Format(CliText.Inspect_LadderHead, sub.Name, sub.FuncId, sub.FunctionType, sub.Rungs.Count));
            foreach (var rung in sub.Rungs)
            {
                var head = Msg.Format(CliText.Inspect_RungHead, rung.Number);
                if (rung.StripId is { } stripId)
                {
                    head += string.Create(CultureInfo.InvariantCulture, $" stripId {stripId}");
                }

                if (rung.Fingerprint is not null)
                {
                    head += Msg.Format(CliText.Inspect_Fingerprint, rung.Fingerprint);
                }

                if (rung.IsReturn)
                {
                    head += " [Return]";
                }

                if (rung.Label is not null)
                {
                    head += Msg.Format(CliText.Inspect_RungLabel, rung.Label);
                }

                if (rung.Comment is not null)
                {
                    head += $" // {rung.Comment}";
                }

                messages.Add(head);
                foreach (var element in rung.Elements)
                {
                    var line = string.Create(CultureInfo.InvariantCulture, $"    ({element.X},{element.Y}) {element.Type}");
                    if (element.Dx is { } dx)
                    {
                        line += string.Create(CultureInfo.InvariantCulture, $" dx={dx}");
                    }

                    if (element.Dy is { } dy)
                    {
                        line += string.Create(CultureInfo.InvariantCulture, $" dy={dy}");
                    }

                    if (element.Flow is { } flow)
                    {
                        line += string.Create(CultureInfo.InvariantCulture, $" flow={flow}");
                    }

                    if (element.Operands.Count > 0)
                    {
                        line += " " + string.Join(", ", element.Operands.Select(o => $"{o.Pin}={o.Operand}"));
                    }

                    messages.Add(line);
                }
            }
        }
    }
}
