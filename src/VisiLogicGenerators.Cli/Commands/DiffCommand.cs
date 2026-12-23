using System.Globalization;
using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.Diff;
using VisiLogicGenerators.Core.Git;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>
/// <c>vlgen diff --base a.vlp --file b.vlp [--section operands,ladder,displays,hardware]</c> (read-only): differences between two
/// projects. Differences are not an error (exit code 0); an unreadable file yields the existing read error codes.
/// <c>vlgen diff --ref &lt;ref&gt; [--file &lt;file&gt;]</c> takes the base side from git; without <c>--file</c> every changed tracked
/// file of the repository in the current folder is compared.
/// </summary>
internal static class DiffCommand
{
    private const int MaxMessagesPerGroup = 50;

    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(context);

        var options = CliOptions.Parse(args);
        var reference = options.Get("--ref");
        if (reference is not null)
        {
            if (options.Has("--base"))
            {
                throw new UsageException(CliText.Diff_RefExcludesBase);
            }

            var selected = ParseSections(options);
            return options.Get("--file") is { } target
                ? RunRefFile(context, reference, target, selected)
                : RunRefTree(context, reference, selected);
        }

        var basePath = options.Require("--base");
        var file = options.Require("--file");
        var sections = ParseSections(options);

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

    private static DiffSections ParseSections(CliOptions options)
    {
        try
        {
            return DiffSectionsParser.Parse(options.Get("--section"));
        }
        catch (ArgumentException ex)
        {
            throw new UsageException(ex.Message);
        }
    }

    private static ToolResult RunRefFile(CommandContext context, string reference, string file, DiffSections sections)
    {
        var diff = GitDiffer.DiffFile(GitClient.Create(), context.Database, file, reference, sections);
        var result = new ToolResult("diff") { DryRun = context.DryRun };
        foreach (var issue in diff.Issues)
        {
            result.Issues.Add(issue);
        }

        result.Summary["ref"] = diff.Reference;
        result.Summary["commit"] = diff.Commit;
        result.Summary["path"] = diff.Path;
        result.Messages.Add(Msg.Format(CliText.Diff_Ref, diff.Reference, diff.Commit));

        if (diff.Diff is { } report)
        {
            result.Data = ProjectDiffJson.ToJson(report);
            foreach (var (key, value) in ProjectDiffBuilder.Count(report))
            {
                result.Summary[key] = value;
            }

            FillMessages(result.Messages, report);
        }
        else if (diff.TextDiff is { } text)
        {
            result.Data = ProjectDiffJson.ToJson(text);
            result.Summary["linesAdded"] = text.LinesAdded;
            result.Summary["linesRemoved"] = text.LinesRemoved;
            result.Messages.Add(Msg.Format(CliText.Diff_Base, text.Base));
            result.Messages.Add(Msg.Format(CliText.Diff_File, text.File));
            AddText(result.Messages, text);
        }

        return result;
    }

    private static ToolResult RunRefTree(CommandContext context, string reference, DiffSections sections)
    {
        var tree = GitDiffer.DiffTree(GitClient.Create(), context.Database, Environment.CurrentDirectory, reference, sections);
        var result = new ToolResult("diff") { DryRun = context.DryRun, Data = ProjectDiffJson.ToJson(tree) };
        foreach (var issue in tree.Issues)
        {
            result.Issues.Add(issue);
        }

        var failed = tree.Files.Count(f => f.Error is not null);
        result.Summary["ref"] = tree.Reference;
        result.Summary["commit"] = tree.Commit;
        result.Summary["files"] = tree.Files.Count;
        result.Summary["semantic"] = tree.Files.Count(f => f.Kind == "semantic");
        result.Summary["text"] = tree.Files.Count(f => f.Kind == "text");
        result.Summary["skipped"] = tree.Files.Count(f => f.Kind == "skipped");
        result.Summary["failed"] = failed;
        if (failed > 0)
        {
            result.ExitCode = ExitCodes.Error;
        }

        result.Messages.Add(Msg.Format(CliText.Diff_Ref, tree.Reference, tree.Commit));
        result.Messages.Add(Msg.Format(CliText.Diff_TreeSummary, tree.Files.Count));
        foreach (var entry in tree.Files)
        {
            result.Messages.Add(FileLine(entry));
            if (entry.Diff is { } report)
            {
                FillMessages(result.Messages, report);
            }
            else if (entry.TextDiff is { } text)
            {
                AddText(result.Messages, text);
            }
        }

        return result;
    }

    // "status path (name=count, ...)"; the status and the count names are stable codes, not translated.
    private static string FileLine(GitTreeFileDiff entry)
    {
        var path = entry.OldPath is null ? entry.Path : entry.OldPath + " -> " + entry.Path;
        var line = entry.Status + " " + path;
        if (entry.Counts is null)
        {
            return line;
        }

        var counts = entry.Counts
            .Where(p => p.Value is int value && value != 0)
            .Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Key}={p.Value}"))
            .ToList();
        return counts.Count == 0 ? line : line + " (" + string.Join(", ", counts) + ")";
    }

    private static void AddText(IList<string> messages, TextDiffReport report)
    {
        messages.Add(Msg.Format(CliText.Diff_TextSummary, report.LinesAdded, report.LinesRemoved));

        var lines = new List<string>();
        foreach (var hunk in report.Hunks)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"@@ -{hunk.BaseStart} +{hunk.FileStart} @@"));
            lines.AddRange(hunk.Removed.Select(line => "- " + line));
            lines.AddRange(hunk.Added.Select(line => "+ " + line));
        }

        AddLimited(messages, lines, line => line);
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
