using System.Text;
using System.Text.Json;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>Writes the command result: the JSON envelope (<c>--json</c>) or text, and returns the exit code.</summary>
internal static class ResultWriter
{
    private static readonly JsonSerializerOptions IndentedOptions = new() { WriteIndented = true };

    public static int Write(ToolResult result, bool json)
    {
        ArgumentNullException.ThrowIfNull(result);

        // [ARCHITECTURE AND ADR]
        // The envelope always states the language of its human-readable texts (field "language"); agents should rely on
        // the stable codes (issue codes, exit codes, JSON property names), not on the wording.
        result.Language = UiLanguage.Current;

        // [ARCHITECTURE AND ADR]
        // In JSON mode only the envelope goes to stdout: an AI agent parses the whole stream in a single call.
        if (json)
        {
            Console.Out.WriteLine(ToolResultJson.Serialize(result, ToolVersion.Current));
            return result.ExitCode;
        }

        if (result.RawText is { } raw)
        {
            WriteRaw(result, raw);
            return result.ExitCode;
        }

        // Same order as in verification so far: findings first (errors on stderr), then the summary line.
        foreach (var issue in result.Issues)
        {
            var writer = issue.Severity == ToolIssueSeverity.Error ? Console.Error : Console.Out;
            writer.WriteLine(issue.ToString());
        }

        foreach (var message in result.Messages)
        {
            Console.Out.WriteLine(message);
        }

        // Commands without their own messages (e.g. schema) print the payload only.
        if (result.Messages.Count == 0 && result.Data is not null)
        {
            Console.Out.WriteLine(result.Data.ToJsonString(IndentedOptions));
        }

        return result.ExitCode;
    }

    // [WARNINGS AND CONSEQUENCES]
    // The text is read by another program (git, Graphviz, a Mermaid renderer): UTF-8 without BOM regardless of the console code page,
    // and nothing else on stdout.
    private static void WriteRaw(ToolResult result, string text)
    {
        foreach (var issue in result.Issues)
        {
            Console.Error.WriteLine(issue.ToString());
        }

        Console.Out.Flush();
        using var stdout = Console.OpenStandardOutput();
        stdout.Write(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text));
        stdout.Flush();
    }
}
