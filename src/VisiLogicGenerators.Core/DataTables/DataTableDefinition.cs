using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.DataTables;

/// <summary>A column in the JSON file: name, type (name or number 1..9), size and format.</summary>
[Description("Table column: name, type, size and format.")]
public sealed class DataTableColumnDefinition
{
    [Description("Column name (required, unique within the table regardless of letter case, without control characters).")]
    public string? Name { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Column type: Byte (1), Integer (2), UInt16 (3), Long (4), UInt32 (5), Float (6), Boolean (7), String (8), Timer (9); name regardless of letter case or number 1..9.")]
    public string? Type { get; set; }

    [Description("Size: number of characters (String) or number of array elements (other types); 1..65535, default 1.")]
    public int? Size { get; set; }

    [Description("VisiLogic display format code of the column (integer 0..65535); default 1.")]
    public int? Format { get; set; }
}

/// <summary>A table in the JSON file; <c>data</c> is an array of rows and a row is an array of cells.</summary>
[Description("Data Table: name, number of rows, columns and data.")]
public sealed class DataTableTableDefinition
{
    [Description("Table name (required, unique within the file regardless of letter case, without control characters).")]
    public string? Name { get; set; }

    [Description("Number of table rows 1..65535; defaults to the number of rows in 'data' (min. 1). Must not be less than the number of rows given.")]
    public int? Rows { get; set; }

    [Description("Whether the table is part of the project; default false.")]
    public bool PartOfProject { get; set; }

    [Description("Whether the table is read-only; default false.")]
    public bool ReadOnly { get; set; }

    [Description("Non-empty list of columns.")]
    public List<DataTableColumnDefinition>? Columns { get; set; }

    [Description("Data rows: array of rows, a row is an array of cells (string, number, Boolean, null, or an array of such values for array columns, e.g. [1,2,3]). A row must not have more cells than there are columns.")]
    public List<List<JsonElement>>? Data { get; set; }
}

/// <summary>JSON input file of the Data Tables generator: <c>{"tables":[{"name":"Receptura","rows":10,"columns":[...],"data":[[...]]}]}</c>.</summary>
[Description("Input file of the Data Tables generator: list of recipe tables.")]
public sealed class DataTableDefinition
{
    [Description("Non-empty list of tables.")]
    public List<DataTableTableDefinition>? Tables { get; set; }

    public static DataTableDefinition Load(string path) => DefinitionJson.Load<DataTableDefinition>(path);

    public static DataTableDefinition Parse(string json) => DefinitionJson.Parse<DataTableDefinition>(json, "datatable");

    public IReadOnlyList<DataTableSpec> Resolve(string source = "datatable")
    {
        var errors = new DefinitionErrors();
        var specs = new List<DataTableSpec>();

        if (Tables is null || Tables.Count == 0)
        {
            errors.Add("tables", CoreText.DataTables_NoTables);
        }
        else
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var t = 0; t < Tables.Count; t++)
            {
                var spec = ResolveTable(Tables[t], Msg.Format(CoreText.DataTables_Table, t + 1), errors);
                if (spec is null)
                {
                    continue;
                }

                if (!names.Add(spec.Name))
                {
                    errors.Add(Msg.Format(CoreText.DataTables_Table, t + 1), Msg.Format(CoreText.DataTables_NameDuplicate, spec.Name));
                }

                specs.Add(spec);
            }
        }

        errors.ThrowIfAny(source);
        return specs;
    }

    private static DataTableSpec? ResolveTable(DataTableTableDefinition? table, string location, DefinitionErrors errors)
    {
        if (table is null)
        {
            errors.Add(location, CoreText.DataTables_TableEmpty);
            return null;
        }

        var name = table.Name?.Trim() ?? string.Empty;
        var columns = ResolveColumns(table.Columns, location, errors);
        var rows = ResolveRows(table.Data, location, errors);

        var numOfRows = table.Rows ?? Math.Max(1, rows.Count);
        if (rows.Count > numOfRows)
        {
            errors.Add(location, Msg.Format(CoreText.DataTables_RowCountMismatch, rows.Count, numOfRows));
        }

        var spec = new DataTableSpec(name, numOfRows, table.PartOfProject, table.ReadOnly, columns, rows);
        DataTableValidation.CheckSpec(spec, location, errors);
        return spec;
    }

    private static List<DataTableColumnSpec> ResolveColumns(List<DataTableColumnDefinition>? definitions, string location, DefinitionErrors errors)
    {
        var columns = new List<DataTableColumnSpec>();
        for (var c = 0; c < (definitions?.Count ?? 0); c++)
        {
            var place = Msg.Format(CoreText.DataTables_LocationColumn, location, c + 1);
            var column = definitions![c];
            if (column is null)
            {
                errors.Add(place, CoreText.DataTables_ColumnEmpty);
                continue;
            }

            if (!DataTableTypes.TryParse(column.Type, out var type))
            {
                errors.Add(place, Msg.Format(CoreText.DataTables_BadColumnType, column.Type, string.Join(", ", Enum.GetNames<DataTableType>())));
                continue;
            }

            columns.Add(new DataTableColumnSpec(column.Name?.Trim() ?? string.Empty, type, column.Size ?? 1, column.Format ?? 1));
        }

        return columns;
    }

    private static List<IReadOnlyList<string?>> ResolveRows(List<List<JsonElement>>? data, string location, DefinitionErrors errors)
    {
        var rows = new List<IReadOnlyList<string?>>();
        for (var r = 0; r < (data?.Count ?? 0); r++)
        {
            var cells = new List<string?>();
            var rowData = data![r] ?? [];
            for (var c = 0; c < rowData.Count; c++)
            {
                if (TryReadCell(rowData[c], out var text))
                {
                    cells.Add(text);
                }
                else
                {
                    errors.Add(Msg.Format(CoreText.DataTables_LocationCell, location, r + 1, c + 1), CoreText.DataTables_CellKind);
                    cells.Add(null);
                }
            }

            rows.Add(cells);
        }

        return rows;
    }

    // [INTENT AND RATIONALE]
    // An array cell [1,2,3] is stored as "1;2;3", the same format as a text cell with the ';' separator.
    private static bool TryReadCell(JsonElement element, out string? text)
    {
        text = null;
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                text = element.GetString();
                return true;
            case JsonValueKind.Number:
                text = element.GetRawText();
                return true;
            case JsonValueKind.True:
                text = "true";
                return true;
            case JsonValueKind.False:
                text = "false";
                return true;
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                return true;
            case JsonValueKind.Array:
                var parts = new List<string>();
                foreach (var item in element.EnumerateArray())
                {
                    if (item.ValueKind is JsonValueKind.Array or JsonValueKind.Object || !TryReadCell(item, out var part))
                    {
                        return false;
                    }

                    parts.Add(part ?? string.Empty);
                }

                text = string.Join(';', parts);
                return true;
            default:
                return false;
        }
    }
}

/// <summary>Shared table validation (JSON and CSV): names, limits and correctness of every cell.</summary>
public static class DataTableValidation
{
    // [WARNINGS AND CONSEQUENCES]
    // These limits are sanity bounds of the generator (protection against a gigantic file), not VisiLogic limits.
    public const int MaxRows = 65535;
    public const int MaxColumnSize = 65535;
    public const int MaxColumnBytes = 65535;
    public const int MaxFormat = 65535;
    public const long MaxTotalBytes = 16L * 1024 * 1024;

    public static void CheckSpec(DataTableSpec spec, string location, DefinitionErrors errors)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(errors);

        if (string.IsNullOrWhiteSpace(spec.Name) || spec.Name.Any(char.IsControl))
        {
            errors.Add(location, CoreText.DataTables_TableName);
        }

        if (spec.NumOfRows is < 1 or > MaxRows)
        {
            errors.Add(location, Msg.Format(CoreText.DataTables_RowCountRange, spec.NumOfRows, MaxRows));
            return;
        }

        if (spec.Columns.Count == 0)
        {
            errors.Add(location, CoreText.DataTables_NoColumns);
            return;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sizesValid = true;
        for (var c = 0; c < spec.Columns.Count; c++)
        {
            var column = spec.Columns[c];
            var place = Msg.Format(CoreText.DataTables_LocationColumn, location, c + 1);
            if (string.IsNullOrWhiteSpace(column.Description) || column.Description.Any(char.IsControl))
            {
                errors.Add(place, CoreText.DataTables_ColumnName);
            }
            else if (!names.Add(column.Description))
            {
                errors.Add(place, Msg.Format(CoreText.DataTables_ColumnNameDuplicate, column.Description));
            }

            if (column.Size is < 1 or > MaxColumnSize)
            {
                errors.Add(place, Msg.Format(CoreText.DataTables_SizeRange, column.Size, MaxColumnSize));
                sizesValid = false;
            }
            else if (column.ByteWidth > MaxColumnBytes)
            {
                errors.Add(place, Msg.Format(CoreText.DataTables_ColumnBytes, column.ByteWidth, MaxColumnBytes));
                sizesValid = false;
            }

            if (column.Format is < 0 or > MaxFormat)
            {
                errors.Add(place, Msg.Format(CoreText.DataTables_FormatRange, column.Format, MaxFormat));
            }
        }

        if (!sizesValid)
        {
            return;
        }

        if ((long)spec.NumOfRows * spec.RowByteSize > MaxTotalBytes)
        {
            errors.Add(location, Msg.Format(CoreText.DataTables_ImageTooLarge, MaxTotalBytes));
            return;
        }

        CheckCells(spec, location, errors);
    }

    private static void CheckCells(DataTableSpec spec, string location, DefinitionErrors errors)
    {
        for (var r = 0; r < spec.Rows.Count; r++)
        {
            var row = spec.Rows[r];
            if (row.Count > spec.Columns.Count)
            {
                errors.Add(
                    Msg.Format(CoreText.DataTables_LocationRow, location, r + 1),
                    Msg.Format(CoreText.DataTables_CellCount, row.Count, spec.Columns.Count));
            }

            for (var c = 0; c < Math.Min(row.Count, spec.Columns.Count); c++)
            {
                try
                {
                    _ = DataTableEncoder.Encode(spec.Columns[c], row[c]);
                }
                catch (FormatException ex)
                {
                    errors.Add(Msg.Format(CoreText.DataTables_LocationColumnName, location, r + 1, spec.Columns[c].Description), ex.Message);
                }
            }
        }
    }
}
