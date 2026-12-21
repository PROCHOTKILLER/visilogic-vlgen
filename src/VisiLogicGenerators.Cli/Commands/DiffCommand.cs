using System.Globalization;
using VisiLogicGenerators.Core.Diff;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>
/// <c>vlgen diff --base a.vlp --file b.vlp [--section operands,ladder,displays,hardware]</c> (tylko odczyt): różnice między dwoma
/// projektami. Różnice nie są błędem (kod 0); nieczytelny plik daje dotychczasowe kody błędów odczytu.
/// </summary>
internal static class DiffCommand
{
    private const int MaxMessagesPerGroup = 50;

    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(context);

        var options = CliOptions.Parse(args);
        var basePath = options.Require("--base");
        var file = options.Require("--file");

        DiffSections sections;
        try
        {
            sections = DiffSectionsParser.Parse(options.Get("--section"));
        }
        catch (ArgumentException ex)
        {
            throw new UsageException(ex.Message);
        }

        var diff = ProjectDiffer.Diff(context.Database, basePath, file, sections);
        var report = diff.Report;

        // Diff nie zapisuje plików, więc --dry-run nie zmienia jego działania.
        var result = new ToolResult("diff") { DryRun = context.DryRun, Data = ProjectDiffJson.ToJson(report) };
        foreach (var issue in diff.Issues)
        {
            result.Issues.Add(issue);
        }

        foreach (var (key, value) in ProjectDiffBuilder.Count(report))
        {
            result.Summary[key] = value;
        }

        FillMessages(result.Messages, report);
        return result;
    }

    private static void FillMessages(IList<string> messages, ProjectDiffReport report)
    {
        messages.Add($"Baza: {report.Base}");
        messages.Add($"Plik: {report.File}");
        if (report.Operands is { } operands)
        {
            AddOperands(messages, operands);
        }

        if (report.Ladder is { } ladder)
        {
            AddLadder(messages, ladder);
        }

        if (report.Displays is { } displays)
        {
            AddDisplays(messages, displays);
        }

        if (report.Hardware is { } hardware)
        {
            AddHardware(messages, hardware);
        }
    }

    private static string Fields(IReadOnlyList<DiffFieldChange> fields) =>
        string.Join("; ", fields.Select(f => $"{f.Field}: {f.Before ?? "-"} -> {f.After ?? "-"}"));

    private static void AddLimited<T>(IList<string> messages, IReadOnlyList<T> items, Func<T, string> format)
    {
        foreach (var item in items.Take(MaxMessagesPerGroup))
        {
            messages.Add(format(item));
        }

        if (items.Count > MaxMessagesPerGroup)
        {
            messages.Add(string.Create(CultureInfo.InvariantCulture, $"  ... i {items.Count - MaxMessagesPerGroup} kolejnych (pełna lista w JSON)"));
        }
    }

    private static void AddOperands(IList<string> messages, DiffOperands operands)
    {
        messages.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Operandy: dodane {operands.Added.Count}, usunięte {operands.Removed.Count}, zmienione {operands.Changed.Count}"));
        AddLimited(messages, operands.Added, o => string.Create(CultureInfo.InvariantCulture, $"  + {o.Type} {o.Address} {o.Description}").TrimEnd());
        AddLimited(messages, operands.Removed, o => string.Create(CultureInfo.InvariantCulture, $"  - {o.Type} {o.Address} {o.Description}").TrimEnd());
        AddLimited(messages, operands.Changed, o => string.Create(CultureInfo.InvariantCulture, $"  ~ {o.Type} {o.Address}: ") + Fields(o.Fields));
    }

    private static void AddLadder(IList<string> messages, DiffLadder ladder)
    {
        messages.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Drabinka: dodane podprogramy {ladder.AddedSubroutines.Count}, usunięte podprogramy {ladder.RemovedSubroutines.Count}, podprogramy ze zmianami {ladder.Subroutines.Count}, szczeble przeniesione między podprogramami {ladder.Transferred.Count}"));
        foreach (var sub in ladder.AddedSubroutines)
        {
            messages.Add(string.Create(CultureInfo.InvariantCulture, $"  + podprogram {sub.Name} (szczebli {sub.Rungs})"));
        }

        foreach (var sub in ladder.RemovedSubroutines)
        {
            messages.Add(string.Create(CultureInfo.InvariantCulture, $"  - podprogram {sub.Name} (szczebli {sub.Rungs})"));
        }

        AddLimited(messages, ladder.Transferred, t => string.Create(
            CultureInfo.InvariantCulture,
            $"  > szczebel stripId {t.StripId}: {t.FromSubroutine} ({t.FromNumber}) -> {t.ToSubroutine} ({t.ToNumber}){(t.Changed ? ", treść zmieniona" : string.Empty)}"));

        foreach (var sub in ladder.Subroutines)
        {
            messages.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"  {sub.Name}: dodane {sub.Added.Count}, usunięte {sub.Removed.Count}, zmienione {sub.Changed.Count}, komentarze {sub.CommentChanged.Count}, przesunięte {sub.Moved.Count}"));
            AddLimited(messages, sub.Added, r => string.Create(CultureInfo.InvariantCulture, $"    + szczebel {r.Number} stripId {r.StripId}"));
            AddLimited(messages, sub.Removed, r => string.Create(CultureInfo.InvariantCulture, $"    - szczebel {r.Number} stripId {r.StripId}"));
            AddLimited(messages, sub.Changed, r => string.Create(
                CultureInfo.InvariantCulture,
                $"    ~ szczebel {r.NumberBefore}->{r.NumberAfter} stripId {r.StripId} (linie +{r.LinesAdded.Count} -{r.LinesRemoved.Count})"));
        }
    }

    private static void AddDisplays(IList<string> messages, DiffDisplays displays)
    {
        messages.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Ekrany: dodane {displays.Added.Count}, usunięte {displays.Removed.Count}, zmieniona nazwa {displays.Renamed.Count}; elementy: dodane {displays.ElementsAdded.Count}, usunięte {displays.ElementsRemoved.Count}, zmienione {displays.ElementsChanged.Count}"));
        AddLimited(messages, displays.Added, d => string.Create(CultureInfo.InvariantCulture, $"  + ekran {d.Id} {d.Name}").TrimEnd());
        AddLimited(messages, displays.Removed, d => string.Create(CultureInfo.InvariantCulture, $"  - ekran {d.Id} {d.Name}").TrimEnd());
        AddLimited(messages, displays.Renamed, d => string.Create(CultureInfo.InvariantCulture, $"  ~ ekran {d.Id}: '{d.Before}' -> '{d.After}'"));
        AddLimited(messages, displays.ElementsAdded, e => string.Create(CultureInfo.InvariantCulture, $"  + element {e.Id} ekran {e.Screen} {e.TypeName}"));
        AddLimited(messages, displays.ElementsRemoved, e => string.Create(CultureInfo.InvariantCulture, $"  - element {e.Id} ekran {e.Screen} {e.TypeName}"));
        AddLimited(messages, displays.ElementsChanged, e => string.Create(CultureInfo.InvariantCulture, $"  ~ element {e.Id} ekran {e.Screen}: ") + Fields(e.Fields));
    }

    private static void AddHardware(IList<string> messages, DiffHardware hardware)
    {
        messages.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Sprzęt: elementy dodane {hardware.ElementsAdded.Count}, usunięte {hardware.ElementsRemoved.Count}, zmienione {hardware.ElementsChanged.Count}; przypisania dodane {hardware.AssignmentsAdded.Count}, usunięte {hardware.AssignmentsRemoved.Count}, zmienione {hardware.AssignmentsChanged.Count}"));
        if (hardware.PlcModel is { } plc)
        {
            messages.Add($"  ~ model sterownika: {plc.Before ?? "-"} -> {plc.After ?? "-"}");
        }

        AddLimited(messages, hardware.ElementsAdded, e => $"  + element {e.Key} {e.Model}");
        AddLimited(messages, hardware.ElementsRemoved, e => $"  - element {e.Key} {e.Model}");
        AddLimited(messages, hardware.ElementsChanged, e => $"  ~ element {e.Key}: " + Fields(e.Fields));
        AddLimited(messages, hardware.AssignmentsAdded, a => $"  + przypisanie {a.Key} {a.Mode} {a.Operands}".TrimEnd());
        AddLimited(messages, hardware.AssignmentsRemoved, a => $"  - przypisanie {a.Key} {a.Mode} {a.Operands}".TrimEnd());
        AddLimited(messages, hardware.AssignmentsChanged, a => $"  ~ przypisanie {a.Key}: " + Fields(a.Fields));
    }
}
