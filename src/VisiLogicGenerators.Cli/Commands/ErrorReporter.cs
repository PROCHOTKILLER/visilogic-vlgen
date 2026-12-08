using System.Data.OleDb;
using System.Text.Json;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>Zamiana wyjątków poleceń na wynik: dotychczasowy tekst na stderr albo koperta JSON z kodem ustalenia.</summary>
internal static class ErrorReporter
{
    private const string ProviderHint = "Podpowiedź: użyj vlgen x86 (vlgen-x86-portable\\vlgen.exe); Jet 4.0 istnieje tylko w procesie 32-bit.";

    /// <summary>Wyjątki, które kończą proces kontrolowanym kodem wyjścia (pozostałe są błędami programu).</summary>
    /// <remarks>
    /// [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    /// NotSupportedException obejmuje odrzucony provider z konfiguracji (inny niż Jet 4.0) oraz PlatformNotSupportedException.
    /// </remarks>
    public static bool IsHandled(Exception exception) =>
        exception is UsageException or CommandFailedException or DefinitionException or NotSupportedException
            or IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or OleDbException;

    public static int Report(string command, Exception exception, bool json)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (json)
        {
            return ResultWriter.Write(ToResult(command, exception), json: true);
        }

        WriteText(exception);
        return ExitCodeFor(exception);
    }

    public static ToolResult ToResult(string command, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var result = new ToolResult(command) { ExitCode = ExitCodeFor(exception) };

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // DefinitionException dziedziczy po Exception (InvalidDataException jest sealed), więc ma własny case.
        // Kolejność ma znaczenie: FileNotFoundException dziedziczy po IOException.
        switch (exception)
        {
            case UsageException:
                Add(result, ToolIssueCodes.Usage, exception.Message);
                break;
            case CommandFailedException failed:
                Add(result, failed.Code, failed.Message, failed.Location);
                break;
            case DefinitionException definition:
                result.AddDefinitionIssues(definition.Issues);
                break;
            case InvalidDataException when exception.InnerException is JsonException:
                Add(result, ToolIssueCodes.JsonInvalid, exception.Message);
                break;
            case InvalidDataException:
                Add(result, ToolIssueCodes.InvalidData, exception.Message);
                break;
            case FileNotFoundException notFound:
                Add(result, ToolIssueCodes.FileNotFound, notFound.Message, notFound.FileName);
                break;
            case IOException:
                Add(result, ToolIssueCodes.IoError, exception.Message);
                break;
            case UnauthorizedAccessException:
                Add(result, ToolIssueCodes.AccessDenied, exception.Message);
                break;
            case PlatformNotSupportedException:
                Add(result, ToolIssueCodes.ProviderMissing, exception.Message);
                result.Messages.Add(ProviderHint);
                break;
            case OleDbException:
                Add(result, ToolIssueCodes.DatabaseError, exception.Message);
                break;
            default:
                Add(result, ToolIssueCodes.InvalidArgument, exception.Message);
                break;
        }

        return result;
    }

    private static void Add(ToolResult result, string code, string message, string? location = null) =>
        result.Issues.Add(new ToolIssue(ToolIssueSeverity.Error, code, message, location));

    private static int ExitCodeFor(Exception exception) => exception switch
    {
        UsageException => ExitCodes.Usage,
        CommandFailedException failed => failed.ExitCode,
        _ => ExitCodes.Error,
    };

    private static void WriteText(Exception exception)
    {
        switch (exception)
        {
            case UsageException:
                Console.Error.WriteLine($"{exception.Message} Użyj: vlgen --help");
                break;
            case CommandFailedException:
                Console.Error.WriteLine(exception.Message);
                break;
            case PlatformNotSupportedException:
                // Brak providera Jet 4.0 naprawia uruchomienie wersji x86, więc wskazujemy ją w podpowiedzi.
                Console.Error.WriteLine($"Błąd: {exception.Message}");
                Console.Error.WriteLine(ProviderHint);
                break;
            default:
                Console.Error.WriteLine($"Błąd: {exception.Message}");
                break;
        }
    }
}
