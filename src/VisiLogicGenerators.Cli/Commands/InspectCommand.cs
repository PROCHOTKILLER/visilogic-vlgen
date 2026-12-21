using System.Globalization;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>
/// <c>vlgen inspect --file plik [--section hardware,subroutines,operands,displays,trends,tables,ladder] [--subroutine nazwa] [--display id|nazwa[,...]]</c>
/// (tylko odczyt); sekcja <c>ladder</c> nie wchodzi do domyślnego <c>all</c>, a <c>--display</c> wymaga sekcji <c>displays</c>.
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
            throw new UsageException("Opcja --subroutine wymaga --section ladder.");
        }

        var displayOption = options.Get("--display");
        List<string>? displays = null;
        if (displayOption is not null)
        {
            if (!sections.HasFlag(InspectSections.Displays))
            {
                throw new UsageException("Opcja --display wymaga --section displays.");
            }

            displays = displayOption
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
            if (displays.Count == 0)
            {
                throw new UsageException("Opcja --display wymaga co najmniej jednego ekranu (Id albo nazwa, rozdzielone przecinkami).");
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
            foreach (var element in hardware.Elements)
            {
                AddHardwareElementMessages(messages, element);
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
                foreach (var detail in display.Details ?? [])
                {
                    messages.Add(FormatDisplayElement(detail));
                }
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
    // Moduły na szynie (GeneralType 3) zachowują dotychczasową linię; pozostałe elementy dostają linię tylko, gdy mają dane
    // o I/O. Pod spodem: ID i PNP z zakresami wejść/wyjść oraz po jednej linii na Memory Linked IO. Wynik czysty ASCII.
    private static void AddHardwareElementMessages(IList<string> messages, HardwareElementInfo element)
    {
        var hasDetails = element.Inputs is not null || element.Outputs is not null || element.MemoryLinked is not null
            || element.InputsPnp is not null || element.OutputsPnp is not null;
        if (element.GeneralType == 3)
        {
            messages.Add(string.Create(CultureInfo.InvariantCulture, $"  Moduł: {element.Model} (szyna {element.Rail}, pozycja {element.Position})"));
        }
        else if (hasDetails)
        {
            messages.Add(string.Create(CultureInfo.InvariantCulture, $"  Element: {element.Model} (typ {element.GeneralType})"));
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
            parts.Add("PNP we " + element.InputsPnp);
        }

        if (element.OutputsPnp is not null)
        {
            parts.Add("PNP wy " + element.OutputsPnp);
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
            + (linked.Mode ?? string.Create(CultureInfo.InvariantCulture, $"typ{linked.IoType}"));
        if (linked.Filter is not null)
        {
            text += " filtr " + linked.Filter;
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

    // Jedna linia na element ekranu: id, typ, geometria, tekst i operandy według celu.
    private static string FormatDisplayElement(DisplayElementInfo element)
    {
        var line = string.Create(CultureInfo.InvariantCulture, $"    Element {element.Id} {element.TypeName}");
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
                if (rung.StripId is { } stripId)
                {
                    head += string.Create(CultureInfo.InvariantCulture, $" stripId {stripId}");
                }

                if (rung.Fingerprint is not null)
                {
                    head += $" odcisk {rung.Fingerprint}";
                }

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
