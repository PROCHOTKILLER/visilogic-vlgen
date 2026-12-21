namespace VisiLogicGenerators.Cli.Commands;

/// <summary>Finding codes specific to the Cli (besides the general <c>ToolIssueCodes</c> from Core).</summary>
internal static class CliIssueCodes
{
    public const string ProviderCheckFailed = "PROVIDER_CHECK_FAILED";
    public const string UnsupportedArchitecture = "UNSUPPORTED_ARCHITECTURE";
}

/// <summary>
/// Command execution error with a ready message, a finding code and an exit code;
/// text mode prints <see cref="Exception.Message"/> unchanged, JSON mode maps it to a finding.
/// </summary>
internal sealed class CommandFailedException(string code, string message, int exitCode, string? location = null)
    : Exception(message)
{
    public string Code { get; } = code;

    public int ExitCode { get; } = exitCode;

    public string? Location { get; } = location;
}
