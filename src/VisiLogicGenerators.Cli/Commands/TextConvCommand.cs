using System.Text.Json.Nodes;
using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.Diff;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>
/// <c>vlgen textconv &lt;file&gt;</c> (read-only): a stable text form of a project, used by git as
/// <c>git config diff.vlp.textconv "vlgen textconv"</c> (git appends the file path as the last argument).
/// </summary>
internal static class TextConvCommand
{
    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(context);

        var options = CliOptions.Parse(args);
        var named = options.Get("--file");
        var total = options.Positional.Count + (named is null ? 0 : 1);
        if (total != 1)
        {
            throw new UsageException(CliText.TextConv_FileRequired);
        }

        var converted = ProjectTextConverter.Convert(context.Database, named ?? options.Positional[0]);
        var result = new ToolResult("textconv")
        {
            DryRun = context.DryRun,
            RawText = converted.Text,
            Data = new JsonObject
            {
                ["format"] = "textconv",
                ["version"] = 1,
                ["text"] = converted.Text,
            },
        };

        foreach (var issue in converted.Issues)
        {
            result.Issues.Add(issue);
        }

        result.Summary["lines"] = converted.Text.Count(c => c == '\n');
        return result;
    }
}
