using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using VisiLogicGenerators.Core.Common;

namespace VisiLogicGenerators.Core.DataTables;

/// <summary>Buduje tabelę z pliku CSV: pierwszy wiersz to nagłówki kolumn, kolejne to dane.</summary>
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

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Typ kolumny wynika z nagłówka: jawnie ("Nazwa:typ" lub "Nazwa:string:20") albo heurystycznie po słowach kluczowych
    // (czas/suma → Long, nazwa/opis → String(16), flaga → Boolean, reszta → Integer).
    public static DataTableSpec Parse(string csv, string tableName, int rows, bool partOfProject, bool readOnly, string source = "csv")
    {
        ArgumentNullException.ThrowIfNull(csv);
        var errors = new DefinitionErrors();

        var records = ReadRecords(csv, out var delimiter);
        if (records.Count == 0)
        {
            errors.Add(source, "plik CSV jest pusty (brak wiersza nagłówków)");
            errors.ThrowIfAny(source);
        }

        var columns = new List<DataTableColumnSpec>();
        for (var c = 0; c < records[0].Count; c++)
        {
            var column = ParseHeader(records[0][c], $"nagłówek {c + 1}", errors);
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
                errors.Add($"wiersz {r + 1}", $"{records[r].Count} komórek przy {columns.Count} kolumnach (separator '{delimiter}')");
            }

            dataRows.Add(records[r].Select(cell => (string?)cell).ToList());
        }

        var spec = new DataTableSpec(tableName.Trim(), Math.Max(rows, Math.Max(1, dataRows.Count)), partOfProject, readOnly, columns, dataRows);
        DataTableValidation.CheckSpec(spec, "tabela 1", errors);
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
            errors.Add(location, $"niepoprawny typ '{parts[1].Trim()}' w nagłówku '{header}'");
            return null;
        }

        var size = type == DataTableType.String ? DefaultStringSize : 1;
        if (parts.Length > 2 && !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out size))
        {
            errors.Add(location, $"niepoprawny rozmiar '{parts[2].Trim()}' w nagłówku '{header}'");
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

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Minimalny parser CSV (RFC 4180): pola w cudzysłowach mogą zawierać separator, cudzysłów podwojony ("")
    // i znaki nowej linii. Separator (';' lub ',') wykrywany z wiersza nagłówka.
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
