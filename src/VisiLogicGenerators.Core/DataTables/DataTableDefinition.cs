using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using VisiLogicGenerators.Core.Common;

namespace VisiLogicGenerators.Core.DataTables;

/// <summary>Kolumna w pliku JSON: nazwa, typ (nazwa lub numer 1..9), rozmiar i format.</summary>
[Description("Kolumna tabeli: nazwa, typ, rozmiar i format.")]
public sealed class DataTableColumnDefinition
{
    [Description("Nazwa kolumny (wymagana, unikalna w tabeli bez względu na wielkość liter, bez znaków sterujących).")]
    public string? Name { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Typ kolumny: Byte (1), Integer (2), UInt16 (3), Long (4), UInt32 (5), Float (6), Boolean (7), String (8), Timer (9); nazwa bez względu na wielkość liter albo numer 1..9.")]
    public string? Type { get; set; }

    [Description("Rozmiar: liczba znaków (String) albo liczba elementów tablicy (pozostałe typy); 1..65535, domyślnie 1.")]
    public int? Size { get; set; }

    [Description("Kod formatu kolumny zapisywany do pola Format w XML (liczba całkowita); domyślnie 0.")]
    public int? Format { get; set; }
}

/// <summary>Tabela w pliku JSON; <c>data</c> to tablica wierszy, a wiersz to tablica komórek.</summary>
[Description("Tabela Data Table: nazwa, liczba wierszy, kolumny i dane.")]
public sealed class DataTableTableDefinition
{
    [Description("Nazwa tabeli (wymagana, unikalna w pliku bez względu na wielkość liter, bez znaków sterujących).")]
    public string? Name { get; set; }

    [Description("Liczba wierszy tabeli 1..65535; domyślnie liczba wierszy w 'data' (min. 1). Nie może być mniejsza niż liczba podanych wierszy.")]
    public int? Rows { get; set; }

    [Description("Czy tabela jest częścią projektu; domyślnie false.")]
    public bool PartOfProject { get; set; }

    [Description("Czy tabela jest tylko do odczytu; domyślnie false.")]
    public bool ReadOnly { get; set; }

    [Description("Niepusta lista kolumn.")]
    public List<DataTableColumnDefinition>? Columns { get; set; }

    [Description("Wiersze danych: tablica wierszy, wiersz to tablica komórek (tekst, liczba, wartość logiczna, null albo tablica takich wartości dla kolumn tablicowych, np. [1,2,3]). Wiersz nie może mieć więcej komórek niż kolumn.")]
    public List<List<JsonElement>>? Data { get; set; }
}

/// <summary>Plik wejściowy JSON generatora Data Tables: <c>{"tables":[{"name":"Receptura","rows":10,"columns":[...],"data":[[...]]}]}</c>.</summary>
[Description("Plik wejściowy generatora Data Tables: lista tabel receptur.")]
public sealed class DataTableDefinition
{
    [Description("Niepusta lista tabel.")]
    public List<DataTableTableDefinition>? Tables { get; set; }

    public static DataTableDefinition Load(string path) => DefinitionJson.Load<DataTableDefinition>(path);

    public static DataTableDefinition Parse(string json) => DefinitionJson.Parse<DataTableDefinition>(json, "datatable");

    public IReadOnlyList<DataTableSpec> Resolve(string source = "datatable")
    {
        var errors = new DefinitionErrors();
        var specs = new List<DataTableSpec>();

        if (Tables is null || Tables.Count == 0)
        {
            errors.Add("tables", "brak tabel (oczekiwano niepustej tablicy 'tables')");
        }
        else
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var t = 0; t < Tables.Count; t++)
            {
                var spec = ResolveTable(Tables[t], $"tabela {t + 1}", errors);
                if (spec is null)
                {
                    continue;
                }

                if (!names.Add(spec.Name))
                {
                    errors.Add($"tabela {t + 1}", $"nazwa '{spec.Name}' powtarza się");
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
            errors.Add(location, "pusta tabela");
            return null;
        }

        var name = table.Name?.Trim() ?? string.Empty;
        var columns = ResolveColumns(table.Columns, location, errors);
        var rows = ResolveRows(table.Data, location, errors);

        var numOfRows = table.Rows ?? Math.Max(1, rows.Count);
        if (rows.Count > numOfRows)
        {
            errors.Add(location, $"podano {rows.Count} wierszy danych, a 'rows' wynosi {numOfRows}");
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
            var place = $"{location}, kolumna {c + 1}";
            var column = definitions![c];
            if (column is null)
            {
                errors.Add(place, "pusta kolumna");
                continue;
            }

            if (!DataTableTypes.TryParse(column.Type, out var type))
            {
                errors.Add(place, $"niepoprawny typ '{column.Type}' (dozwolone: {string.Join(", ", Enum.GetNames<DataTableType>())} lub 1..9)");
                continue;
            }

            columns.Add(new DataTableColumnSpec(column.Name?.Trim() ?? string.Empty, type, column.Size ?? 1, column.Format ?? 0));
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
                    errors.Add($"{location}, wiersz {r + 1}, komórka {c + 1}", "komórka musi być tekstem, liczbą, wartością logiczną, null albo tablicą takich wartości");
                    cells.Add(null);
                }
            }

            rows.Add(cells);
        }

        return rows;
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Komórka tablicowa [1,2,3] jest zapisywana jako "1;2;3" – ten sam format co w komórce tekstowej z separatorem ';'.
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

/// <summary>Wspólna walidacja tabeli (JSON i CSV): nazwy, limity i poprawność każdej komórki.</summary>
public static class DataTableValidation
{
    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Limity są ograniczeniami rozsądku generatora (ochrona przed gigantycznym plikiem), a nie limitami VisiLogic.
    public const int MaxRows = 65535;
    public const int MaxColumnSize = 65535;
    public const long MaxTotalBytes = 16L * 1024 * 1024;

    public static void CheckSpec(DataTableSpec spec, string location, DefinitionErrors errors)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(errors);

        if (string.IsNullOrWhiteSpace(spec.Name) || spec.Name.Any(char.IsControl))
        {
            errors.Add(location, "brak nazwy tabeli lub nazwa zawiera znaki sterujące");
        }

        if (spec.NumOfRows is < 1 or > MaxRows)
        {
            errors.Add(location, $"liczba wierszy {spec.NumOfRows} poza zakresem 1..{MaxRows}");
            return;
        }

        if (spec.Columns.Count == 0)
        {
            errors.Add(location, "tabela nie ma kolumn");
            return;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sizesValid = true;
        for (var c = 0; c < spec.Columns.Count; c++)
        {
            var column = spec.Columns[c];
            var place = $"{location}, kolumna {c + 1}";
            if (string.IsNullOrWhiteSpace(column.Description) || column.Description.Any(char.IsControl))
            {
                errors.Add(place, "brak nazwy kolumny lub nazwa zawiera znaki sterujące");
            }
            else if (!names.Add(column.Description))
            {
                errors.Add(place, $"nazwa kolumny '{column.Description}' powtarza się");
            }

            if (column.Size is < 1 or > MaxColumnSize)
            {
                errors.Add(place, $"rozmiar {column.Size} poza zakresem 1..{MaxColumnSize}");
                sizesValid = false;
            }
        }

        if (!sizesValid)
        {
            return;
        }

        if ((long)spec.NumOfRows * spec.RowByteSize > MaxTotalBytes)
        {
            errors.Add(location, $"obraz danych przekracza {MaxTotalBytes} bajtów");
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
                errors.Add($"{location}, wiersz {r + 1}", $"{row.Count} komórek przy {spec.Columns.Count} kolumnach");
            }

            for (var c = 0; c < Math.Min(row.Count, spec.Columns.Count); c++)
            {
                try
                {
                    _ = DataTableEncoder.Encode(spec.Columns[c], row[c]);
                }
                catch (FormatException ex)
                {
                    errors.Add($"{location}, wiersz {r + 1}, kolumna '{spec.Columns[c].Description}'", ex.Message);
                }
            }
        }
    }
}
