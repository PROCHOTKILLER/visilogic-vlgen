using System.Globalization;
using System.Security;
using System.Text;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Operands;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.DataTables;

/// <summary>Writes table definitions to the <c>&lt;PLC_DB&gt;</c> XML file imported by the VisiLogic Data Tables editor.</summary>
public static class DataTableXmlWriter
{
    /// <summary>
    /// Builds the XML text (the file itself is Windows-1250). The XML carries definitions only, no cell values.
    /// Columns the VisiLogic XML import does not support (types, arrays) throw <see cref="DefinitionException"/>.
    /// </summary>
    public static string Build(IReadOnlyList<DataTableSpec> tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        if (tables.Count == 0)
        {
            throw new InvalidDataException(CoreText.DataTables_NoTableDefined);
        }

        CheckColumns(tables);

        var xml = new StringBuilder();
        xml.AppendLine("<?xml version=\"1.0\" encoding=\"windows-1250\"?>");
        xml.AppendLine("<PLC_DB>");

        for (var t = 0; t < tables.Count; t++)
        {
            var table = tables[t];
            var flag = table.PartOfProject ? "True" : "False";
            xml.AppendLine(CultureInfo.InvariantCulture, $"  <Table TABLE_ID=\"{t + 1}\">");
            xml.AppendLine(CultureInfo.InvariantCulture, $"    <FieldsCount>{table.Columns.Count}</FieldsCount>");
            xml.AppendLine(CultureInfo.InvariantCulture, $"    <RowsCount>{table.NumOfRows}</RowsCount>");
            xml.AppendLine(CultureInfo.InvariantCulture, $"    <Description>{SecurityElement.Escape(table.Name)}</Description>");

            for (var c = 0; c < table.Columns.Count; c++)
            {
                AppendColumn(xml, table.Columns[c], c + 1, flag);
            }

            xml.AppendLine("  </Table>");
        }

        xml.AppendLine("</PLC_DB>");
        return xml.ToString();
    }

    public static void Save(string path, IReadOnlyList<DataTableSpec> tables)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var bytes = Encode(Build(tables));
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllBytes(path, bytes);
    }

    /// <summary>Whether any cell holds a value (values are not transferred by the XML).</summary>
    public static bool HasCellData(IReadOnlyList<DataTableSpec> tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        return tables.Any(t => t.Rows.Any(r => r.Any(cell => !string.IsNullOrEmpty(cell))));
    }

    /// <summary>Whether a table or column name has non-ASCII characters (VisiLogic imports them as '?').</summary>
    public static bool HasNonAsciiNames(IReadOnlyList<DataTableSpec> tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        return tables.Any(t => !Ascii.IsValid(t.Name) || t.Columns.Any(c => !Ascii.IsValid(c.Description)));
    }

    // [ERROR HANDLING AND EDGE CASES]
    // The VisiLogic XML import accepts field types 1..6 only; Float and Timer columns are written by the project command.
    // An array column is imported without a message, but VisiLogic stores too few element texts and then cannot open the
    // tables of that project any more ("Subscript out of range"), so arrays are written by the project command only.
    private static void CheckColumns(IReadOnlyList<DataTableSpec> tables)
    {
        var errors = new DefinitionErrors();
        foreach (var table in tables)
        {
            foreach (var column in table.Columns)
            {
                if (DataTableTypes.FieldType(column.Type) is not (>= 1 and <= 6))
                {
                    errors.Add($"{table.Name}.{column.Description}", Msg.Format(CoreText.DataTables_XmlUnsupportedType, column.Type));
                }
                else if (column.Type != DataTableType.String && column.Size > 1)
                {
                    errors.Add($"{table.Name}.{column.Description}", CoreText.DataTables_XmlArrayColumn);
                }
            }
        }

        errors.ThrowIfAny("datatable");
    }

    private static void AppendColumn(StringBuilder xml, DataTableColumnSpec column, int key, string flag)
    {
        var isString = column.Type == DataTableType.String;
        var name = SecurityElement.Escape(column.Description);
        var (min, max) = DataTableTypes.Limits(column.Type);

        xml.AppendLine(CultureInfo.InvariantCulture, $"    <Column COL_ID=\"{name}\">");
        xml.AppendLine(CultureInfo.InvariantCulture, $"      <FieldType>{DataTableTypes.FieldType(column.Type)}</FieldType>");
        xml.AppendLine(CultureInfo.InvariantCulture, $"      <Size>{column.ByteWidth}</Size>");
        xml.AppendLine("      <ElementsCount>1</ElementsCount>");
        xml.AppendLine(CultureInfo.InvariantCulture, $"      <Key>{key}</Key>");
        xml.AppendLine(CultureInfo.InvariantCulture, $"      <StringLength>{(isString ? column.ByteWidth : 0)}</StringLength>");
        xml.AppendLine(CultureInfo.InvariantCulture, $"      <ReadOnly>{flag}</ReadOnly>");
        xml.AppendLine(CultureInfo.InvariantCulture, $"      <PartOfProject>{flag}</PartOfProject>");
        xml.AppendLine(CultureInfo.InvariantCulture, $"      <FormatView>{column.Format}</FormatView>");
        xml.AppendLine(CultureInfo.InvariantCulture, $"      <MinValue>{min}</MinValue>");
        xml.AppendLine(CultureInfo.InvariantCulture, $"      <MaxValue>{max}</MaxValue>");

        // [WARNINGS AND CONSEQUENCES]
        // FormatView is repeated on purpose: VisiLogic writes its own XML this way.
        xml.AppendLine(CultureInfo.InvariantCulture, $"      <FormatView>{column.Format}</FormatView>");
        xml.AppendLine(CultureInfo.InvariantCulture, $"      <Description>{name}</Description>");
        xml.AppendLine("      <ElementsDescriptions></ElementsDescriptions>");
        xml.AppendLine("    </Column>");
    }

    private static byte[] Encode(string xml)
    {
        _ = OperandsCsvFormat.FileEncoding;
        var encoding = Encoding.GetEncoding(1250, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
        try
        {
            return encoding.GetBytes(xml);
        }
        catch (EncoderFallbackException)
        {
            throw new InvalidDataException(CoreText.DataTables_TextNotCp1250);
        }
    }
}
