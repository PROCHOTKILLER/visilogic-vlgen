using System.Globalization;
using System.Security;
using System.Text;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.DataTables;

/// <summary>Writes tables to the <c>&lt;DataTables&gt;</c> XML file imported by VisiLogic.</summary>
public static class DataTableXmlWriter
{
    public static string Build(IReadOnlyList<DataTableSpec> tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        if (tables.Count == 0)
        {
            throw new InvalidDataException(CoreText.DataTables_NoTableDefined);
        }

        var xml = new StringBuilder();
        xml.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        xml.AppendLine("<DataTables Version=\"1.0.0\">");

        foreach (var table in tables)
        {
            xml.AppendLine("  <DataTable>");
            xml.AppendLine(CultureInfo.InvariantCulture, $"    <Name>{SecurityElement.Escape(table.Name)}</Name>");
            xml.AppendLine(CultureInfo.InvariantCulture, $"    <NumOfRows>{table.NumOfRows}</NumOfRows>");
            xml.AppendLine(CultureInfo.InvariantCulture, $"    <PartOfProject>{(table.PartOfProject ? 1 : 0)}</PartOfProject>");
            xml.AppendLine("    <CreateOperands>0</CreateOperands>");
            xml.AppendLine(CultureInfo.InvariantCulture, $"    <ReadOnly>{(table.ReadOnly ? 1 : 0)}</ReadOnly>");
            xml.AppendLine("    <Columns>");

            foreach (var column in table.Columns)
            {
                xml.AppendLine("      <Column>");
                xml.AppendLine(CultureInfo.InvariantCulture, $"        <Description>{SecurityElement.Escape(column.Description)}</Description>");
                xml.AppendLine(CultureInfo.InvariantCulture, $"        <DataType>{(int)column.Type}</DataType>");
                xml.AppendLine(CultureInfo.InvariantCulture, $"        <Size>{column.Size}</Size>");
                xml.AppendLine(CultureInfo.InvariantCulture, $"        <Format>{column.Format}</Format>");
                xml.AppendLine("      </Column>");
            }

            xml.AppendLine("    </Columns>");
            xml.AppendLine(CultureInfo.InvariantCulture, $"    <CellsData>{Convert.ToBase64String(table.BuildCellsData())}</CellsData>");
            xml.AppendLine("    <Rows>");

            for (var r = 0; r < table.NumOfRows; r++)
            {
                xml.AppendLine("      <Row>");
                for (var c = 0; c < table.Columns.Count; c++)
                {
                    var value = r < table.Rows.Count && c < table.Rows[r].Count ? table.Rows[r][c] : null;
                    var cellText = table.Columns[c].Type == DataTableType.String
                        ? value ?? string.Empty
                        : string.IsNullOrEmpty(value) ? "0" : value;
                    xml.AppendLine(CultureInfo.InvariantCulture, $"        <Cell>{SecurityElement.Escape(cellText)}</Cell>");
                }

                xml.AppendLine("      </Row>");
            }

            xml.AppendLine("    </Rows>");
            xml.AppendLine("  </DataTable>");
        }

        xml.AppendLine("</DataTables>");
        return xml.ToString();
    }

    public static void Save(string path, IReadOnlyList<DataTableSpec> tables)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, Build(tables), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
