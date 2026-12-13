using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary><c>vlgen verify vlx|datatable|display|operands|project --file plik [--max-jumps n] [--screen SZERxWYS]</c></summary>
internal static class VerifyCommand
{
    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var options = CliOptions.Parse(args);
        if (options.Positional.Count != 1)
        {
            throw new UsageException("Podaj rodzaj pliku: vlx, datatable, display, operands lub project.");
        }

        var file = options.Require("--file");
        var report = options.Positional[0].ToLowerInvariant() switch
        {
            "vlx" => VlxVerifier.VerifyFile(context.Database, file),
            "datatable" => DataTableVerifier.VerifyFile(file),
            "operands" => OperandsCsvVerifier.VerifyFile(file),
            "project" => ProjectVerifier.VerifyFile(context.Database, file, crc: ComFunctionTableCrc.IsAvailable ? new ComFunctionTableCrc() : null),
            "display" => HmiDisplayVerifier.VerifyFile(
                context.Database,
                file,
                new HmiVerifyOptions(options.GetInt("--max-jumps", HmiCodes.MaxJumpsPerDisplay), ParseScreen(options.Get("--screen")))),
            var other => throw new UsageException($"Nieznany rodzaj pliku '{other}' (vlx, datatable, display, operands, project)."),
        };

        // Weryfikacja nie zapisuje plików, więc --dry-run nie zmienia jej działania.
        var result = new ToolResult("verify") { DryRun = context.DryRun };
        result.AddVerification(report);
        return result;
    }

    private static HmiScreen? ParseScreen(string? value)
    {
        if (value is null)
        {
            return null;
        }

        return HmiScreen.TryParse(value, out var screen)
            ? screen
            : throw new ArgumentException($"Nieznana rozdzielczość '{value}' ({HmiScreen.KnownText}).");
    }
}
