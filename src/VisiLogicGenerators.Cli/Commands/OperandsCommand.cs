using System.Globalization;
using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.Operands;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary><c>vlgen operands --output file.csv [--input def.json] [--scan vlx|directory] [--auto-name] [--template template.csv]</c></summary>
internal static class OperandsCommand
{
    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var options = CliOptions.Parse(args, "--auto-name");
        var output = options.Require("--output");
        var result = new ToolResult("operands") { DryRun = context.DryRun };

        var template = options.Get("--template") ?? DefaultTemplateIfPresent(context);
        OperandsSheet sheet;
        if (template is null)
        {
            sheet = new OperandsSheet();
        }
        else
        {
            using var reader = new StreamReader(template, OperandsCsvFormat.FileEncoding);
            sheet = OperandsSheet.Load(reader);
        }

        // [INTENT AND RATIONALE]
        // Order: descriptions from JSON take precedence; the .vlx scan only fills empty fields (it does not overwrite non-empty ones).
        if (options.Get("--input") is { } input)
        {
            var applied = OperandsDefinition.Load(input).ApplyTo(sheet);
            result.Summary["descriptionsApplied"] = applied;
            result.Messages.Add(Msg.Format(CliText.Operands_Applied, Path.GetFileName(input), applied));
        }

        if (options.Get("--scan") is { } scan)
        {
            var summary = VlxOperandScanner.Scan(sheet, scan, context.Database, options.Has("--auto-name"));
            result.Summary["scannedFiles"] = summary.Files;
            result.Summary["descriptionsImported"] = summary.DescriptionsImported;
            result.Summary["autoNamed"] = summary.AutoNamed;
            result.Messages.Add(Msg.Format(CliText.Operands_Scan, summary.Files, summary.DescriptionsImported, summary.AutoNamed));
        }
        else if (options.Has("--auto-name"))
        {
            throw new UsageException(CliText.Operands_AutoNameNeedsScan);
        }

        var fullPath = Path.GetFullPath(output);
        result.Summary["addresses"] = OperandsCsvFormat.AddressCount;
        var count = OperandsCsvFormat.AddressCount.ToString(CultureInfo.InvariantCulture);
        if (context.DryRun)
        {
            // [INTENT AND RATIONALE]
            // Dry-run performs the whole validation and merging but does not write the output file.
            result.Messages.Add(Msg.Format(CliText.Operands_DryRun, count, fullPath));
        }
        else
        {
            sheet.Save(output);
            result.Outputs.Add(new ToolOutput(fullPath, "operands-csv"));
            result.Messages.Add(Msg.Format(CliText.Operands_Saved, count, fullPath));
        }

        return result;
    }

    private static string? DefaultTemplateIfPresent(CommandContext context)
    {
        var path = Path.Combine(context.TemplatesDirectory, "template_operands.csv");
        return File.Exists(path) ? path : null;
    }
}
