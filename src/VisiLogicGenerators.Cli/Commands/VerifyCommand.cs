using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary><c>vlgen verify vlx|datatable|display|operands|project --file file [--max-jumps n] [--screen WIDTHxHEIGHT]</c></summary>
internal static class VerifyCommand
{
    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var options = CliOptions.Parse(args);
        if (options.Positional.Count != 1)
        {
            throw new UsageException(CliText.Verify_KindRequired);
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
            var other => throw new UsageException(Msg.Format(CliText.Verify_KindUnknown, other)),
        };

        // Verification writes no files, so --dry-run does not change its behavior.
        var result = new ToolResult("verify") { DryRun = context.DryRun };
        result.AddVerification(report);
        return result;
    }

    // [INTENT AND RATIONALE]
    // The hardware catalog enables the checks PRJ127 and PRJ130 and the module compatibility check in PRJ131. Problems of the catalog
    // itself (HWC002 onwards) do not reach the project verification result: the hardware command describes them; a catalog with
    // error HWC001 ends with the information PRJ132.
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
            : throw new ArgumentException(Msg.Format(CliText.Verify_ResolutionUnknown, value, HmiScreen.KnownText));
    }
}
