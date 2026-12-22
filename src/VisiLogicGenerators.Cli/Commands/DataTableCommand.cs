using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary><c>vlgen datatable --input def.json|data.csv --output file.xml [--name name] [--rows n] [--part-of-project] [--read-only]</c></summary>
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
            throw new UsageException(CliText.DataTable_InputExtension);
        }

        var result = new ToolResult("datatable") { DryRun = context.DryRun };
        var fullPath = Path.GetFullPath(output);
        var names = string.Join(", ", tables.Select(t => t.Name));
        result.Summary["tables"] = tables.Count;
        result.Summary["tableNames"] = tables.Select(t => t.Name).ToArray();

        // [INTENT AND RATIONALE]
        // The XML is built before the dry-run exit so that column types the VisiLogic import rejects fail in both modes.
        _ = DataTableXmlWriter.Build(tables);
        if (DataTableXmlWriter.HasCellData(tables))
        {
            result.Issues.Add(new ToolIssue(ToolIssueSeverity.Warning, ToolIssueCodes.DataTableXmlNoData, CliText.DataTable_XmlNoData));
        }

        if (DataTableXmlWriter.HasNonAsciiNames(tables))
        {
            result.Issues.Add(new ToolIssue(ToolIssueSeverity.Warning, ToolIssueCodes.DataTableXmlNonAscii, CliText.DataTable_XmlNonAscii));
        }

        // [INTENT AND RATIONALE]
        // Dry-run validates and resolves the definition (JSON/CSV) without writing the XML file.
        if (context.DryRun)
        {
            result.Messages.Add(Msg.Format(CliText.DataTable_DryRun, tables.Count, names, fullPath));
            return result;
        }

        DataTableXmlWriter.Save(output, tables);
        result.Outputs.Add(new ToolOutput(fullPath, "datatable-xml"));
        result.Messages.Add(Msg.Format(CliText.DataTable_Saved, tables.Count, names, fullPath));
        return result;
    }
}
