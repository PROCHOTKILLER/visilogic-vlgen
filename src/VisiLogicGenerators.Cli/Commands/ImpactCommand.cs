using System.Globalization;
using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.Git;
using VisiLogicGenerators.Core.Graph;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>
/// <c>vlgen impact (--base a.vlp | --ref &lt;ref&gt;) --file b.vlp [--depth n]</c> (read-only): what the differences between two
/// versions of a project affect: operands, screens and physical outputs. Findings are not an error (exit code 0).
/// </summary>
internal static class ImpactCommand
{
    private const int DefaultDepth = 2;
    private const int MaxMessagesPerGroup = 50;

    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(context);

        var options = CliOptions.Parse(args);
        var reference = options.Get("--ref");
        if (reference is not null && options.Has("--base"))
        {
            throw new UsageException(CliText.Diff_RefExcludesBase);
        }

        if (reference is null && !options.Has("--base"))
        {
            throw new UsageException(CliText.Impact_BaseOrRefRequired);
        }

        var file = options.Require("--file");
        var depth = options.GetInt("--depth", DefaultDepth);
        var result = new ToolResult("impact") { DryRun = context.DryRun };
        if (reference is null)
        {
            Fill(result, ProjectImpact.Analyze(context.Database, options.Require("--base"), file, depth));
            return result;
        }

        using var source = GitBaseFile.Open(GitClient.Create(), file, reference);
        result.Summary["ref"] = source.Reference;
        result.Summary["commit"] = source.Commit;
        result.Summary["path"] = source.RepoPath;
        result.Messages.Add(Msg.Format(CliText.Diff_Ref, source.Reference, source.Commit));
        Fill(result, ProjectImpact.Analyze(context.Database, source.TempPath, file, depth, source.DisplayName));
        return result;
    }

    private static void Fill(ToolResult result, ImpactResult impact)
    {
        var report = impact.Report;
        result.Data = ImpactJson.ToJson(report);
        foreach (var issue in impact.Issues)
        {
            result.Issues.Add(issue);
        }

        result.Summary["risk"] = report.Risk;
        result.Summary["changedRungs"] = report.Changes.Rungs.Count;
        result.Summary["commentOnlyRungs"] = report.Changes.CommentOnly;
        result.Summary["changedElements"] = report.Changes.Elements.Count;
        result.Summary["hardwareChanges"] = report.Changes.Hardware;
        result.Summary["operands"] = report.Operands.Count;
        result.Summary["screens"] = report.Screens.Count;
        result.Summary["outputs"] = report.Outputs.Count;
        result.Summary["outputsBeyondDepth"] = report.OutputsBeyondDepth;
        result.Summary["conflicts"] = report.Conflicts.Count;
        result.Summary["unknown"] = report.Unknown.Count;

        var messages = result.Messages;
        messages.Add(Msg.Format(CliText.Diff_Base, report.Base));
        messages.Add(Msg.Format(CliText.Diff_File, report.File));
        messages.Add(Msg.Format(CliText.Impact_Risk, report.Risk));

        messages.Add(Msg.Format(CliText.Impact_Rungs, report.Changes.Rungs.Count, report.Changes.CommentOnly));
        AddLimited(messages, report.Changes.Rungs, r => string.Create(
            CultureInfo.InvariantCulture,
            $"  rung:{r.StripId} {r.Subroutine} {Number(r.NumberBefore)} -> {Number(r.NumberAfter)} {r.Change}"));

        messages.Add(Msg.Format(CliText.Impact_Elements, report.Changes.Elements.Count, report.Changes.Hardware));
        AddLimited(messages, report.Changes.Elements, e => string.Create(
            CultureInfo.InvariantCulture, $"  element:{e.Id} screen:{e.Screen} {e.TypeName} {e.Change}"));

        messages.Add(Msg.Format(CliText.Impact_Screens, report.Screens.Count));
        AddLimited(messages, report.Screens, s => string.Create(
            CultureInfo.InvariantCulture, $"  screen:{s.Id} {s.Name}"));

        messages.Add(Msg.Format(CliText.Impact_Outputs, report.Outputs.Count, report.OutputsBeyondDepth));
        AddLimited(messages, report.Outputs, o => string.Create(
            CultureInfo.InvariantCulture, $"  {o.Operand} [{o.Distance}] {string.Join(" -> ", o.Via)}"));
    }

    private static string Number(int? number) => number?.ToString(CultureInfo.InvariantCulture) ?? "-";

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
}
