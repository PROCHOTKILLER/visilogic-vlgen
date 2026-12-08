using System.Globalization;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary><c>vlgen inspect --file plik [--section hardware,subroutines,operands,displays,trends,tables,ladder] [--subroutine nazwa]</c> (tylko odczyt); sekcja <c>ladder</c> nie wchodzi do domyślnego <c>all</c>.</summary>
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
            throw new UsageException("Opcja --subroutine wymaga --section ladder.");
        }

        var inspection = ProjectInspector.Inspect(context.Database, file, sections, subroutine);
        var report = inspection.Report;

        // Inspect nie zapisuje plików, więc --dry-run nie zmienia jego działania.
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

        if (report.Ladder is not null)
        {
            result.Summary["ladderSubroutines"] = report.Ladder.Count;
            result.Summary["ladderRungs"] = report.Ladder.Sum(s => s.Rungs.Count);
        }
    }

    private static void FillMessages(ToolResult result, InspectionReport report)
    {
        var messages = result.Messages;
        messages.Add($"Plik: {report.File} (rodzaj: {report.Kind}{(report.DatabaseEntry is null ? string.Empty : $", wpis: {report.DatabaseEntry}")})");

        if (report.Hardware is { } hardware)
        {
            messages.Add($"Sterownik: {hardware.PlcModel ?? "nieznany"}; przypisań I/O: {hardware.IoAssignments}");
            foreach (var element in hardware.Elements.Where(e => e.GeneralType == 3))
            {
                messages.Add($"  Moduł: {element.Model} (szyna {element.Rail}, pozycja {element.Position})");
            }
        }

        if (report.Subroutines is not null)
        {
            messages.Add($"Podprogramy: {report.Subroutines.Count}");
            foreach (var sub in report.Subroutines)
            {
                messages.Add($"  {sub.Id} {sub.Name} (rungi {sub.Rungs})");
            }
        }

        if (report.Operands is not null)
        {
            messages.Add("Operandy:");
            foreach (var type in report.Operands)
            {
                messages.Add($"  {type.Type}: {type.Count} adresów ({type.Ranges})");
            }
        }

        if (report.Displays is not null)
        {
            messages.Add($"Ekrany: {report.Displays.Count}");
            foreach (var display in report.Displays)
            {
                messages.Add($"  {display.Id} {display.Name} (elementy {display.Elements})");
            }
        }

        if (report.Trends is not null)
        {
            messages.Add($"Trendy: {report.Trends.Count}");
            foreach (var trend in report.Trends)
            {
                messages.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"  {trend.Id} {trend.Name} (próbkowanie {trend.SamplingInterval}, punkty {trend.HistoryPoints}, krzywe {trend.Curves})"));
            }
        }

        if (report.Tables is not null)
        {
            messages.Add($"Tabele: {report.Tables.Count}");
        }

        if (report.Ladder is not null)
        {
            AddLadderMessages(messages, report.Ladder);
        }
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Jedna linia na element: agent widzi numer szczebla, pozycję, nazwę typu (tę samą co w 'expect.type') i operandy na pinach.
    private static void AddLadderMessages(IList<string> messages, IReadOnlyList<LadderSubroutineInfo> ladder)
    {
        foreach (var sub in ladder)
        {
            messages.Add(string.Create(CultureInfo.InvariantCulture, $"Drabinka {sub.Name} (FuncID {sub.FuncId}, typ {sub.FunctionType}), szczebli: {sub.Rungs.Count}"));
            foreach (var rung in sub.Rungs)
            {
                var head = string.Create(CultureInfo.InvariantCulture, $"  Szczebel {rung.Number}");
                if (rung.IsReturn)
                {
                    head += " [Return]";
                }

                if (rung.Label is not null)
                {
                    head += $" etykieta '{rung.Label}'";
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
