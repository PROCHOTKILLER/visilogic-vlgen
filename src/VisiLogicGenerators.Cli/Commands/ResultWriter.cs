using System.Text.Json;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>Wypisuje wynik polecenia: kopertę JSON (<c>--json</c>) albo tekst i zwraca kod wyjścia.</summary>
internal static class ResultWriter
{
    private static readonly JsonSerializerOptions IndentedOptions = new() { WriteIndented = true };

    public static int Write(ToolResult result, bool json)
    {
        ArgumentNullException.ThrowIfNull(result);

        // [ARCHITEKTURA I ADR]
        // W trybie JSON na stdout trafia wyłącznie koperta: agent AI parsuje cały strumień jednym wywołaniem.
        if (json)
        {
            Console.Out.WriteLine(ToolResultJson.Serialize(result, ToolVersion.Current));
            return result.ExitCode;
        }

        // Kolejność jak dotąd w weryfikacji: najpierw ustalenia (błędy na stderr), potem linia podsumowania.
        foreach (var issue in result.Issues)
        {
            var writer = issue.Severity == ToolIssueSeverity.Error ? Console.Error : Console.Out;
            writer.WriteLine(issue.ToString());
        }

        foreach (var message in result.Messages)
        {
            Console.Out.WriteLine(message);
        }

        // Polecenia bez własnych komunikatów (np. schema) wypisują sam ładunek.
        if (result.Messages.Count == 0 && result.Data is not null)
        {
            Console.Out.WriteLine(result.Data.ToJsonString(IndentedOptions));
        }

        return result.ExitCode;
    }
}
