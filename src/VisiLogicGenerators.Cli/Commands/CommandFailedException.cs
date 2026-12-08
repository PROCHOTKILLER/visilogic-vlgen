namespace VisiLogicGenerators.Cli.Commands;

/// <summary>Kody ustaleń specyficzne dla Cli (poza ogólnymi kodami <c>ToolIssueCodes</c> z Core).</summary>
internal static class CliIssueCodes
{
    public const string ProviderCheckFailed = "PROVIDER_CHECK_FAILED";
    public const string UnsupportedArchitecture = "UNSUPPORTED_ARCHITECTURE";
}

/// <summary>
/// Błąd wykonania polecenia z gotowym komunikatem, kodem ustalenia i kodem wyjścia;
/// tryb tekstowy wypisuje <see cref="Exception.Message"/> bez zmian, tryb JSON mapuje go na ustalenie.
/// </summary>
internal sealed class CommandFailedException(string code, string message, int exitCode, string? location = null)
    : Exception(message)
{
    public string Code { get; } = code;

    public int ExitCode { get; } = exitCode;

    public string? Location { get; } = location;
}
