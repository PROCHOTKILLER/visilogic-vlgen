using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.DataTables;

/// <summary>Builds a table from a CSV file: the first row holds the column headers, the following ones the data.</summary>
public static partial class DataTableCsvImporter
{
    public const int DefaultStringSize = 16;

    [GeneratedRegex("time|duration|sec|total|count32|long", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LongHeader();

    [GeneratedRegex("name|desc|label|title|text|code", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StringHeader();

    [GeneratedRegex("flag|enable|active|bool", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BooleanHeader();

    public static DataTableSpec Load(string path, string tableName, int rows, bool partOfProject, bool readOnly)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return Parse(reader.ReadToEnd(), tableName, rows, partOfProject, readOnly, Path.GetFileName(path));
    }

    // [INTENT AND RATIONALE]
    // The column type follows from the header: explicitly ("Name:type" or "Name:string:20") or heuristically by keywords
    // (time/total -> Long, name/description -> String(16), flag -> Boolean, otherwise Integer).
    public static DataTableSpec Parse(string csv, string tableName, int rows, bool partOfProject, bool readOnly, string source = "csv")
    {
        ArgumentNullException.ThrowIfNull(csv);
        var errors = new DefinitionErrors();

        var records = ReadRecords(csv, out var delimiter);
        if (records.Count == 0)
        {
            errors.Add(source, CoreText.DataTables_CsvEmpty);
            errors.ThrowIfAny(source);
        }

        var columns = new List<DataTableColumnSpec>();
        for (var c = 0; c < records[0].Count; c++)
        {
            var column = ParseHeader(records[0][c], Msg.Format(CoreText.DataTables_Header, c + 1), errors);
            if (column is not null)
            {
                columns.Add(column);
            }
        }

        var dataRows = new List<IReadOnlyList<string?>>();
        for (var r = 1; r < records.Count; r++)
        {
            if (records[r].Count > columns.Count)
            {
                errors.Add(
                    Msg.Format(CoreText.DataTables_Row, r + 1),
                    Msg.Format(CoreText.DataTables_CsvCellCount, records[r].Count, columns.Count, delimiter));
            }

            dataRows.Add(records[r].Select(cell => (string?)cell).ToList());
        }

        var spec = new DataTableSpec(tableName.Trim(), Math.Max(rows, Math.Max(1, dataRows.Count)), partOfProject, readOnly, columns, dataRows);
        DataTableValidation.CheckSpec(spec, Msg.Format(CoreText.DataTables_Table, 1), errors);
        errors.ThrowIfAny(source);
        return spec;
    }

    private static DataTableColumnSpec? ParseHeader(string header, string location, DefinitionErrors errors)
    {
        var parts = header.Split(':');
        var name = parts[0].Trim();
        if (parts.Length == 1)
        {
            return Infer(name);
        }

        if (!DataTableTypes.TryParse(parts[1], out var type))
        {
            errors.Add(location, Msg.Format(CoreText.DataTables_HeaderBadType, parts[1].Trim(), header));
            return null;
        }

        var size = type == DataTableType.String ? DefaultStringSize : 1;
        if (parts.Length > 2 && !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out size))
        {
            errors.Add(location, Msg.Format(CoreText.DataTables_HeaderBadSize, parts[2].Trim(), header));
            return null;
        }

        return new DataTableColumnSpec(name, type, size);
    }

    private static DataTableColumnSpec Infer(string name)
    {
        if (LongHeader().IsMatch(name))
        {
            return new DataTableColumnSpec(name, DataTableType.Long, 1);
        }

        if (StringHeader().IsMatch(name))
        {
            return new DataTableColumnSpec(name, DataTableType.String, DefaultStringSize);
        }

        return BooleanHeader().IsMatch(name)
            ? new DataTableColumnSpec(name, DataTableType.Boolean, 1)
            : new DataTableColumnSpec(name, DataTableType.Integer, 1);
    }

    // [ALGORITHM AND MATH]
    // Minimal CSV parser (RFC 4180): quoted fields may contain the separator, a doubled quote ("")
    // and line breaks. The separator (';' or ',') is detected from the header row.
    private static List<List<string>> ReadRecords(string text, out char delimiter)
    {
        var firstLineEnd = text.IndexOfAny(['\r', '\n']);
        var firstLine = firstLineEnd < 0 ? text : text[..firstLineEnd];
        delimiter = firstLine.Contains(';') ? ';' : ',';

        var records = new List<List<string>>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (inQuotes)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (ch == '"')
                {
                    inQuotes = false;
                }
                else
                {
                    field.Append(ch);
                }

                continue;
            }

            if (ch == '"')
            {
                inQuotes = true;
            }
            else if (ch == delimiter)
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else if (ch is '\r' or '\n')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                FlushRecord(records, fields, field);
            }
            else
            {
                field.Append(ch);
            }
        }

        FlushRecord(records, fields, field);
        return records;
    }

    private static void FlushRecord(List<List<string>> records, List<string> fields, StringBuilder field)
    {
        if (fields.Count == 0 && field.Length == 0)
        {
            return;
        }

        fields.Add(field.ToString());
        field.Clear();
        records.Add([.. fields]);
        fields.Clear();
    }
}
