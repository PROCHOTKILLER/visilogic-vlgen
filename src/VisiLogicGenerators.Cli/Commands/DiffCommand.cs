using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.Diff;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>
/// <c>vlgen diff --base a.vlp --file b.vlp [--section operands,ladder,displays,hardware]</c> (read-only): differences between two
/// projects. Differences are not an error (exit code 0); an unreadable file yields the existing read error codes.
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

        // Diff writes no files, so --dry-run does not change its behavior.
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
        messages.Add(Msg.Format(CliText.Diff_Base, report.Base));
        messages.Add(Msg.Format(CliText.Diff_File, report.File));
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
            messages.Add(Msg.Format(CliText.Diff_More, items.Count - MaxMessagesPerGroup));
        }
    }

    private static void AddOperands(IList<string> messages, DiffOperands operands)
    {
        messages.Add(Msg.Format(CliText.Diff_OperandsSummary, operands.Added.Count, operands.Removed.Count, operands.Changed.Count));
        AddLimited(messages, operands.Added, o => Msg.Format("  + {0} {1} {2}", o.Type, o.Address, o.Description).TrimEnd());
        AddLimited(messages, operands.Removed, o => Msg.Format("  - {0} {1} {2}", o.Type, o.Address, o.Description).TrimEnd());
        AddLimited(messages, operands.Changed, o => Msg.Format("  ~ {0} {1}: ", o.Type, o.Address) + Fields(o.Fields));
    }

    private static void AddLadder(IList<string> messages, DiffLadder ladder)
    {
        messages.Add(
            Msg.Format(
                CliText.Diff_LadderSummary,
                ladder.AddedSubroutines.Count,
                ladder.RemovedSubroutines.Count,
                ladder.Subroutines.Count,
                ladder.Transferred.Count));
        foreach (var sub in ladder.AddedSubroutines)
        {
            messages.Add(Msg.Format(CliText.Diff_SubroutineAdded, sub.Name, sub.Rungs));
        }

        foreach (var sub in ladder.RemovedSubroutines)
        {
            messages.Add(Msg.Format(CliText.Diff_SubroutineRemoved, sub.Name, sub.Rungs));
        }

        AddLimited(
            messages,
            ladder.Transferred,
            t => Msg.Format(
                CliText.Diff_RungTransferred,
                t.StripId,
                t.FromSubroutine,
                t.FromNumber,
                t.ToSubroutine,
                t.ToNumber,
                t.Changed ? CliText.Diff_ContentChanged : string.Empty));

        foreach (var sub in ladder.Subroutines)
        {
            messages.Add(Msg.Format(CliText.Diff_SubroutineSummary, sub.Name, sub.Added.Count, sub.Removed.Count, sub.Changed.Count, sub.CommentChanged.Count, sub.Moved.Count));
            AddLimited(messages, sub.Added, r => Msg.Format(CliText.Diff_RungAdded, r.Number, r.StripId));
            AddLimited(messages, sub.Removed, r => Msg.Format(CliText.Diff_RungRemoved, r.Number, r.StripId));
            AddLimited(
                messages,
                sub.Changed,
                r => Msg.Format(CliText.Diff_RungChanged, r.NumberBefore, r.NumberAfter, r.StripId, r.LinesAdded.Count, r.LinesRemoved.Count));
        }
    }

    private static void AddDisplays(IList<string> messages, DiffDisplays displays)
    {
        messages.Add(
            Msg.Format(
                CliText.Diff_DisplaysSummary,
                displays.Added.Count,
                displays.Removed.Count,
                displays.Renamed.Count,
                displays.ElementsAdded.Count,
                displays.ElementsRemoved.Count,
                displays.ElementsChanged.Count));
        AddLimited(messages, displays.Added, d => Msg.Format(CliText.Diff_ScreenAdded, d.Id, d.Name).TrimEnd());
        AddLimited(messages, displays.Removed, d => Msg.Format(CliText.Diff_ScreenRemoved, d.Id, d.Name).TrimEnd());
        AddLimited(messages, displays.Renamed, d => Msg.Format(CliText.Diff_ScreenRenamed, d.Id, d.Before, d.After));
        AddLimited(messages, displays.ElementsAdded, e => Msg.Format(CliText.Diff_ScreenElementAdded, e.Id, e.Screen, e.TypeName));
        AddLimited(messages, displays.ElementsRemoved, e => Msg.Format(CliText.Diff_ScreenElementRemoved, e.Id, e.Screen, e.TypeName));
        AddLimited(messages, displays.ElementsChanged, e => Msg.Format(CliText.Diff_ScreenElementChanged, e.Id, e.Screen) + Fields(e.Fields));
    }

    private static void AddHardware(IList<string> messages, DiffHardware hardware)
    {
        messages.Add(
            Msg.Format(
                CliText.Diff_HardwareSummary,
                hardware.ElementsAdded.Count,
                hardware.ElementsRemoved.Count,
                hardware.ElementsChanged.Count,
                hardware.AssignmentsAdded.Count,
                hardware.AssignmentsRemoved.Count,
                hardware.AssignmentsChanged.Count));
        if (hardware.PlcModel is { } plc)
        {
            messages.Add(Msg.Format(CliText.Diff_ControllerModel, plc.Before ?? "-", plc.After ?? "-"));
        }

        AddLimited(messages, hardware.ElementsAdded, e => Msg.Format(CliText.Diff_HwElementAdded, e.Key, e.Model));
        AddLimited(messages, hardware.ElementsRemoved, e => Msg.Format(CliText.Diff_HwElementRemoved, e.Key, e.Model));
        AddLimited(messages, hardware.ElementsChanged, e => Msg.Format(CliText.Diff_HwElementChanged, e.Key) + Fields(e.Fields));
        AddLimited(messages, hardware.AssignmentsAdded, a => Msg.Format(CliText.Diff_AssignmentAdded, a.Key, a.Mode, a.Operands).TrimEnd());
        AddLimited(messages, hardware.AssignmentsRemoved, a => Msg.Format(CliText.Diff_AssignmentRemoved, a.Key, a.Mode, a.Operands).TrimEnd());
        AddLimited(messages, hardware.AssignmentsChanged, a => Msg.Format(CliText.Diff_AssignmentChanged, a.Key) + Fields(a.Fields));
    }
}
