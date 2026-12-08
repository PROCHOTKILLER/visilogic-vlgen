using System.Globalization;
using VisiLogicGenerators.Core.Operands;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary><c>vlgen operands --output plik.csv [--input def.json] [--scan vlx|katalog] [--auto-name] [--template szablon.csv]</c></summary>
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

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Kolejność: opisy z JSON mają pierwszeństwo, skan .vlx uzupełnia tylko puste pola (nie nadpisuje niepustych).
        if (options.Get("--input") is { } input)
        {
            var applied = OperandsDefinition.Load(input).ApplyTo(sheet);
            result.Summary["descriptionsApplied"] = applied;
            result.Messages.Add($"Zastosowano opisów z {Path.GetFileName(input)}: {applied}.");
        }

        if (options.Get("--scan") is { } scan)
        {
            var summary = VlxOperandScanner.Scan(sheet, scan, context.Database, options.Has("--auto-name"));
            result.Summary["scannedFiles"] = summary.Files;
            result.Summary["descriptionsImported"] = summary.DescriptionsImported;
            result.Summary["autoNamed"] = summary.AutoNamed;
            result.Messages.Add(
                $"Skan .vlx: plików {summary.Files}, zaimportowano opisów {summary.DescriptionsImported}, nazw automatycznych {summary.AutoNamed}.");
        }
        else if (options.Has("--auto-name"))
        {
            throw new UsageException("Opcja --auto-name wymaga --scan.");
        }

        var fullPath = Path.GetFullPath(output);
        result.Summary["addresses"] = OperandsCsvFormat.AddressCount;
        var count = OperandsCsvFormat.AddressCount.ToString(CultureInfo.InvariantCulture);
        if (context.DryRun)
        {
            // [INTENCJA I POWÓD DZIAŁANIA]
            // Dry-run wykonuje całą walidację i scalanie, ale nie zapisuje pliku wynikowego.
            result.Messages.Add($"Dry-run: nie zapisano {count} adresów: {fullPath}");
        }
        else
        {
            sheet.Save(output);
            result.Outputs.Add(new ToolOutput(fullPath, "operands-csv"));
            result.Messages.Add($"Zapisano {count} adresów: {fullPath}");
        }

        return result;
    }

    private static string? DefaultTemplateIfPresent(CommandContext context)
    {
        var path = Path.Combine(context.TemplatesDirectory, "template_operands.csv");
        return File.Exists(path) ? path : null;
    }
}
