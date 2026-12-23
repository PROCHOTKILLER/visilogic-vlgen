using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Core.Reporting;

/// <summary>Severity of a finding in a command result.</summary>
public enum ToolIssueSeverity
{
    Info,
    Warning,
    Error,
}

/// <summary>Finding in a command result: stable code, description and an optional location in the input file.</summary>
public sealed record ToolIssue(ToolIssueSeverity Severity, string Code, string Message, string? Location = null)
{
    /// <summary>Text format <c>[ERROR] CODE: message (location)</c>.</summary>
    public override string ToString() =>
        $"[{Severity.ToString().ToUpperInvariant()}] {Code}: {Message}{(string.IsNullOrEmpty(Location) ? string.Empty : $" ({Location})")}";
}

/// <summary>File actually written by a command: full path and kind (vlx, vld, datatable-xml, operands-csv).</summary>
public sealed record ToolOutput(string Path, string Kind);

/// <summary>Stable codes of general tool errors (verifiers use their own codes VLX*, VLD*, DT*, OP*).</summary>
public static class ToolIssueCodes
{
    public const string Usage = "USAGE";
    public const string InputInvalid = "INPUT_INVALID";
    public const string JsonInvalid = "JSON_INVALID";
    public const string FileNotFound = "FILE_NOT_FOUND";
    public const string IoError = "IO_ERROR";
    public const string AccessDenied = "ACCESS_DENIED";
    public const string ProviderMissing = "PROVIDER_MISSING";
    public const string DatabaseError = "DATABASE_ERROR";
    public const string InvalidData = "INVALID_DATA";
    public const string InvalidArgument = "INVALID_ARGUMENT";
    public const string UnknownCommand = "UNKNOWN_COMMAND";

    /// <summary>The Data Tables XML carries definitions only; cell values of the definition are not in it.</summary>
    public const string DataTableXmlNoData = "DATATABLE_XML_NO_DATA";

    /// <summary>VisiLogic imports non-ASCII characters of the Data Tables XML as '?'.</summary>
    public const string DataTableXmlNonAscii = "DATATABLE_XML_NON_ASCII";
}

/// <summary>
/// Result of a <c>vlgen</c> command, independent of the presentation (text, JSON).
/// </summary>
/// <remarks>
/// [ARCHITECTURE AND ADR]
/// The model lives in Core because the same contract will later serve an MCP server and is testable without the Cli project.
/// </remarks>
public sealed class ToolResult
{
    /// <summary>Version of the JSON envelope schema; increased on a breaking change.</summary>
    public const int SchemaVersion = 1;

    public ToolResult(string command)
    {
        ArgumentNullException.ThrowIfNull(command);
        Command = command;
    }

    public string Command { get; }

    /// <summary>Process exit code: 0 = success, 1 = usage error, 3 = execution or verification error.</summary>
    public int ExitCode { get; set; }

    public bool Ok => ExitCode == 0;

    public bool DryRun { get; set; }

    /// <summary>Language code (en, de, pl) of the human-readable texts in this result; written to the envelope as <c>language</c>.</summary>
    public string Language { get; set; } = UiLanguage.Current;

    /// <summary>Files actually written by the command.</summary>
    public IList<ToolOutput> Outputs { get; } = [];

    /// <summary>Counters and metadata of the result (names in camelCase).</summary>
    public IDictionary<string, object?> Summary { get; } = new Dictionary<string, object?>(StringComparer.Ordinal);

    public IList<ToolIssue> Issues { get; } = [];

    /// <summary>Text-mode lines (the same ones the command prints to stdout).</summary>
    public IList<string> Messages { get; } = [];

    /// <summary>Payload of the <c>capabilities</c> / <c>schema</c> commands.</summary>
    public JsonNode? Data { get; set; }

    /// <summary>
    /// Complete text output of a command whose stdout is consumed by another program (<c>textconv</c>, <c>graph --format mermaid|dot</c>).
    /// In text mode stdout holds only this text and all findings go to stderr; in JSON mode the same text is in <see cref="Data"/>.
    /// </summary>
    public string? RawText { get; set; }

    /// <summary>Appends the verifier report: findings, summary, exit code and the text line.</summary>
    public void AddVerification(VerificationReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        foreach (var issue in report.Issues)
        {
            Issues.Add(new ToolIssue(MapSeverity(issue.Severity), issue.Code, issue.Message, issue.Location));
        }

        Summary["target"] = report.Target;
        Summary["errors"] = report.ErrorCount;
        Summary["warnings"] = report.WarningCount;
        ExitCode = report.IsValid ? 0 : 3;
        var warnings = report.WarningCount.ToString(CultureInfo.InvariantCulture);
        Messages.Add(
            report.IsValid
                ? string.Format(CultureInfo.InvariantCulture, CoreText.Reporting_VerifyOk, warnings, report.Target)
                : string.Format(CultureInfo.InvariantCulture, CoreText.Reporting_VerifyFailed, report.ErrorCount.ToString(CultureInfo.InvariantCulture), warnings, report.Target));
    }

    /// <summary>Adds input validation errors as findings of severity Error with code <see cref="ToolIssueCodes.InputInvalid"/>.</summary>
    public void AddDefinitionIssues(IEnumerable<DefinitionIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);
        foreach (var issue in issues)
        {
            var location = string.IsNullOrEmpty(issue.Location) ? null : issue.Location;
            Issues.Add(new ToolIssue(ToolIssueSeverity.Error, ToolIssueCodes.InputInvalid, issue.Message, location));
        }
    }

    private static ToolIssueSeverity MapSeverity(VerificationSeverity severity) => severity switch
    {
        VerificationSeverity.Error => ToolIssueSeverity.Error,
        VerificationSeverity.Warning => ToolIssueSeverity.Warning,
        _ => ToolIssueSeverity.Info,
    };
}

/// <summary>Serialization of <see cref="ToolResult"/> to the JSON envelope (camelCase, indented).</summary>
public static class ToolResultJson
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    // [WARNINGS AND CONSEQUENCES]
    // The default System.Text.Json encoder is kept: non-ASCII characters are written as \uXXXX, so the output is pure ASCII
    // and does not depend on the console code page (Windows PowerShell 5.1 corrupts non-ASCII characters in UTF-8 stdout).
    public static string Serialize(ToolResult result, string toolVersion)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(toolVersion);

        var outputs = new JsonArray();
        foreach (var output in result.Outputs)
        {
            outputs.Add(new JsonObject { ["path"] = output.Path, ["kind"] = output.Kind });
        }

        var summary = new JsonObject();
        foreach (var (key, value) in result.Summary)
        {
            summary[key] = value is null ? null : JsonSerializer.SerializeToNode(value, value.GetType());
        }

        var issues = new JsonArray();
        foreach (var issue in result.Issues)
        {
            var node = new JsonObject
            {
                ["severity"] = issue.Severity.ToString().ToLowerInvariant(),
                ["code"] = issue.Code,
                ["message"] = issue.Message,
            };
            if (issue.Location is not null)
            {
                node["location"] = issue.Location;
            }

            issues.Add(node);
        }

        var messages = new JsonArray();
        foreach (var message in result.Messages)
        {
            messages.Add(message);
        }

        var root = new JsonObject
        {
            ["schemaVersion"] = ToolResult.SchemaVersion,
            ["tool"] = "vlgen",
            ["version"] = toolVersion,
            ["language"] = result.Language,
            ["command"] = result.Command,
            ["ok"] = result.Ok,
            ["exitCode"] = result.ExitCode,
            ["dryRun"] = result.DryRun,
            ["outputs"] = outputs,
            ["summary"] = summary,
            ["issues"] = issues,
            ["messages"] = messages,
        };
        if (result.Data is not null)
        {
            // [ERROR HANDLING AND EDGE CASES]
            // A JsonNode has a single parent; the clone prevents InvalidOperationException when the same result is serialized again.
            root["data"] = result.Data.DeepClone();
        }

        return root.ToJsonString(WriteOptions);
    }
}
