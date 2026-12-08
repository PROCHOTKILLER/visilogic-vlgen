using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Core.Reporting;

/// <summary>Waga ustalenia w wyniku polecenia.</summary>
public enum ToolIssueSeverity
{
    Info,
    Warning,
    Error,
}

/// <summary>Ustalenie w wyniku polecenia: stały kod, opis i opcjonalne miejsce w pliku wejściowym.</summary>
public sealed record ToolIssue(ToolIssueSeverity Severity, string Code, string Message, string? Location = null)
{
    /// <summary>Format tekstowy <c>[ERROR] KOD: komunikat (lokalizacja)</c>.</summary>
    public override string ToString() =>
        $"[{Severity.ToString().ToUpperInvariant()}] {Code}: {Message}{(string.IsNullOrEmpty(Location) ? string.Empty : $" ({Location})")}";
}

/// <summary>Plik faktycznie zapisany przez polecenie: ścieżka pełna i rodzaj (vlx, vld, datatable-xml, operands-csv).</summary>
public sealed record ToolOutput(string Path, string Kind);

/// <summary>Stałe kody ogólnych błędów narzędzia (weryfikatory używają własnych kodów VLX*, VLD*, DT*, OP*).</summary>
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
}

/// <summary>
/// Wynik polecenia <c>vlgen</c> niezależny od sposobu prezentacji (tekst, JSON).
/// </summary>
/// <remarks>
/// [ARCHITEKTURA I ADR]
/// Model jest w Core, bo ten sam kontrakt posłuży później serwerowi MCP i jest testowalny bez projektu Cli.
/// </remarks>
public sealed class ToolResult
{
    /// <summary>Wersja schematu koperty JSON; zwiększana przy zmianie niezgodnej wstecz.</summary>
    public const int SchemaVersion = 1;

    public ToolResult(string command)
    {
        ArgumentNullException.ThrowIfNull(command);
        Command = command;
    }

    public string Command { get; }

    /// <summary>Kod wyjścia procesu: 0 = sukces, 1 = błędne użycie, 3 = błąd wykonania lub weryfikacji.</summary>
    public int ExitCode { get; set; }

    public bool Ok => ExitCode == 0;

    public bool DryRun { get; set; }

    /// <summary>Pliki faktycznie zapisane przez polecenie.</summary>
    public IList<ToolOutput> Outputs { get; } = [];

    /// <summary>Liczniki i metadane wyniku (nazwy w camelCase).</summary>
    public IDictionary<string, object?> Summary { get; } = new Dictionary<string, object?>(StringComparer.Ordinal);

    public IList<ToolIssue> Issues { get; } = [];

    /// <summary>Linie trybu tekstowego (te same, które polecenie wypisuje na stdout).</summary>
    public IList<string> Messages { get; } = [];

    /// <summary>Ładunek polecenia <c>capabilities</c> / <c>schema</c>.</summary>
    public JsonNode? Data { get; set; }

    /// <summary>Dołącza raport weryfikatora: ustalenia, podsumowanie, kod wyjścia i dotychczasową linię tekstową.</summary>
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
        Messages.Add(
            report.IsValid
                ? $"Weryfikacja zakończona: brak błędów, ostrzeżeń: {report.WarningCount.ToString(CultureInfo.InvariantCulture)} ({report.Target})."
                : $"Weryfikacja nieudana: błędów {report.ErrorCount.ToString(CultureInfo.InvariantCulture)}, ostrzeżeń {report.WarningCount.ToString(CultureInfo.InvariantCulture)} ({report.Target}).");
    }

    /// <summary>Dodaje błędy walidacji wejścia jako ustalenia o wadze Error i kodzie <see cref="ToolIssueCodes.InputInvalid"/>.</summary>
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

/// <summary>Serializacja <see cref="ToolResult"/> do koperty JSON (camelCase, wcięcia).</summary>
public static class ToolResultJson
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Zostaje domyślny encoder System.Text.Json: znaki spoza ASCII trafiają jako \uXXXX, więc wynik jest czystym ASCII
    // i nie zależy od strony kodowej konsoli (Windows PowerShell 5.1 psuje polskie znaki w stdout UTF-8).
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
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // JsonNode ma jednego rodzica; klon chroni przed InvalidOperationException przy ponownej serializacji tego samego wyniku.
            root["data"] = result.Data.DeepClone();
        }

        return root.ToJsonString(WriteOptions);
    }
}
