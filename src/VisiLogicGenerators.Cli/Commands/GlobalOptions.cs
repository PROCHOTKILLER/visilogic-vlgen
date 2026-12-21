using VisiLogicGenerators.Cli.Resources;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>Global options recognized anywhere on the command line: <c>--json</c>, <c>--dry-run</c> and <c>--lang</c>.</summary>
/// <param name="Json">Result as a single JSON envelope on stdout.</param>
/// <param name="DryRun">Full validation and planning without writing output files.</param>
/// <param name="Language">Requested interface language (<c>--lang</c>); <c>null</c> when not given. Validated by the caller.</param>
internal sealed record GlobalOptions(bool Json, bool DryRun, string? Language = null)
{
    private const string JsonFlag = "--json";
    private const string DryRunFlag = "--dry-run";
    private const string LangOption = "--lang";
    private const string LangPrefix = "--lang=";

    /// <summary>Extracts the global options; <paramref name="rest"/> holds the remaining arguments in their original order.</summary>
    /// <exception cref="UsageException"><c>--lang</c> without a value.</exception>
    public static GlobalOptions Extract(string[] args, out string[] rest)
    {
        ArgumentNullException.ThrowIfNull(args);
        var json = false;
        var dryRun = false;
        string? language = null;
        var remaining = new List<string>(args.Length);
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (string.Equals(arg, JsonFlag, StringComparison.OrdinalIgnoreCase))
            {
                json = true;
            }
            else if (string.Equals(arg, DryRunFlag, StringComparison.OrdinalIgnoreCase))
            {
                dryRun = true;
            }
            else if (string.Equals(arg, LangOption, StringComparison.OrdinalIgnoreCase))
            {
                language = i + 1 < args.Length
                    ? args[++i]
                    : throw new UsageException(CliText.Error_LangMissingValue);
            }
            else if (arg.StartsWith(LangPrefix, StringComparison.OrdinalIgnoreCase))
            {
                language = arg[LangPrefix.Length..];
            }
            else
            {
                remaining.Add(arg);
            }
        }

        rest = remaining.ToArray();
        return new GlobalOptions(json, dryRun, language);
    }
}
