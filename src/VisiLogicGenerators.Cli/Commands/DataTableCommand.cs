using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary><c>vlgen datatable --input def.json|dane.csv --output plik.xml [--name nazwa] [--rows n] [--part-of-project] [--read-only]</c></summary>
internal static class DataTableCommand
{
    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var options = CliOptions.Parse(args, "--part-of-project", "--read-only");
        var input = options.Require("--input");
        var output = options.Require("--output");

        IReadOnlyList<DataTableSpec> tables;
        var extension = Path.GetExtension(input);
        if (string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase))
        {
            var name = options.Get("--name") ?? Path.GetFileNameWithoutExtension(input);
            tables = [DataTableCsvImporter.Load(input, name, options.GetInt("--rows", 1), options.Has("--part-of-project"), options.Has("--read-only"))];
        }
        else if (string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase))
        {
            tables = DataTableDefinition.Load(input).Resolve(Path.GetFileName(input));
        }
        else
        {
            throw new UsageException("Wejście musi mieć rozszerzenie .json lub .csv.");
        }

        var result = new ToolResult("datatable") { DryRun = context.DryRun };
        var fullPath = Path.GetFullPath(output);
        var names = string.Join(", ", tables.Select(t => t.Name));
        result.Summary["tables"] = tables.Count;
        result.Summary["tableNames"] = tables.Select(t => t.Name).ToArray();

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Dry-run waliduje i rozwiązuje definicję (JSON/CSV) bez zapisu pliku XML.
        if (context.DryRun)
        {
            result.Messages.Add($"Dry-run: tabel: {tables.Count} ({names}); nie zapisano: {fullPath}");
            return result;
        }

        DataTableXmlWriter.Save(output, tables);
        result.Outputs.Add(new ToolOutput(fullPath, "datatable-xml"));
        result.Messages.Add($"Zapisano tabel: {tables.Count} ({names}): {fullPath}");
        return result;
    }
}
