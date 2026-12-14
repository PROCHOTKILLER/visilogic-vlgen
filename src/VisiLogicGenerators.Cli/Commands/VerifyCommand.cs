using VisiLogicGenerators.Core.Hardware;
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
            "project" => VerifyProject(context, file),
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

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Katalog sprzętu włącza kontrole PRJ127 i PRJ130 oraz zgodność modułów w PRJ131. Problemy samego katalogu (HWC002 i dalsze)
    // nie trafiają do wyniku weryfikacji projektu: opisuje je polecenie hardware; katalog z błędem HWC001 kończy się informacją PRJ132.
    private static VerificationReport VerifyProject(CommandContext context, string file)
    {
        var catalog = HardwareCatalog.Load(context.HardwareCatalogDirectory);
        return ProjectVerifier.VerifyFile(
            context.Database,
            file,
            new ProjectVerifyOptions(Hardware: catalog),
            ComFunctionTableCrc.IsAvailable ? new ComFunctionTableCrc() : null);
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
