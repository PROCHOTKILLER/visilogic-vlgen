using System.Data.OleDb;
using System.Text.Json;
using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>Converts command exceptions into a result: the usual text on stderr or a JSON envelope with a finding code.</summary>
internal static class ErrorReporter
{
    /// <summary>Exceptions that end the process with a controlled exit code (the others are program bugs).</summary>
    /// <remarks>
    /// [ERROR HANDLING AND EDGE CASES]
    /// NotSupportedException covers a provider rejected from the configuration (other than Jet 4.0) and PlatformNotSupportedException.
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

        // [ERROR HANDLING AND EDGE CASES]
        // DefinitionException derives from Exception (InvalidDataException is sealed), so it has its own case.
        // Order matters: FileNotFoundException derives from IOException.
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
                result.Messages.Add(CliText.Error_ProviderHint);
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
                Console.Error.WriteLine(Msg.Format(CliText.Error_UseHelp, exception.Message));
                break;
            case CommandFailedException:
                Console.Error.WriteLine(exception.Message);
                break;
            case PlatformNotSupportedException:
                // A missing Jet 4.0 provider is fixed by running the x86 version, so the hint points to it.
                Console.Error.WriteLine(Msg.Format(CliText.Error_Prefix, exception.Message));
                Console.Error.WriteLine(CliText.Error_ProviderHint);
                break;
            default:
                Console.Error.WriteLine(Msg.Format(CliText.Error_Prefix, exception.Message));
                break;
        }
    }
}
