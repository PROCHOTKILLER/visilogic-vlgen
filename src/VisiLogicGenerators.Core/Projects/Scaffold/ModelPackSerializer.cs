using System.Globalization;
using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;
using VisiLogicGenerators.Core.Common;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>Zapis i odczyt paczki modelu: JSON (UTF-8) skompresowany GZip.</summary>
public static class ModelPackSerializer
{
    /// <summary>Obsługiwana wersja formatu paczki.</summary>
    public const int CurrentFormatVersion = 1;

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Paczki modeli mają po rozpakowaniu najwyżej kilka MB; limit zatrzymuje spreparowany GZip (bomba dekompresyjna),
    // zanim JsonDocument zbuduje go w pamięci. `model list` wczytuje każdą paczkę z katalogu, więc limit działa i tam.
    /// <summary>Najwięcej bajtów JSON po rozpakowaniu paczki.</summary>
    public const long MaxDecompressedBytes = 256L * 1024 * 1024;

    private static readonly JsonSerializerOptions SchemaOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // [ARCHITEKTURA I ADR]
    // Nagłówek i dane są pisane ręcznie (Utf8JsonWriter), bo wartości kolumn zależą od typu kolumny w schemacie:
    // liczby jako liczby JSON, Currency/Numeric jako tekst niezmienniczy, daty ISO 8601, GUID jako tekst, binaria Base64.
    // Schemat jest zwykłymi rekordami serializowanymi przez System.Text.Json.
    /// <summary>Zapisuje paczkę do strumienia (GZip + JSON); strumień docelowy pozostaje otwarty.</summary>
    public static void Write(ModelPack pack, Stream destination)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(destination);
        var inv = CultureInfo.InvariantCulture;

        using var gzip = new GZipStream(destination, CompressionLevel.Optimal, leaveOpen: true);
        using var writer = new Utf8JsonWriter(gzip, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

        writer.WriteStartObject();
        writer.WriteNumber("formatVersion", pack.FormatVersion);
        writer.WriteString("id", pack.Id);
        writer.WriteString("cpu", pack.Cpu);
        writer.WriteString("io", pack.Io);
        writer.WriteString("plcModel", pack.PlcModel);
        if (pack.DatabaseVersion is { } version)
        {
            writer.WriteNumber("databaseVersion", version);
        }
        else
        {
            writer.WriteNull("databaseVersion");
        }

        writer.WriteString("sourceFileName", pack.SourceFileName);
        writer.WriteString("sourceSha256", pack.SourceSha256);
        writer.WriteString("importedAtUtc", pack.ImportedAtUtc.ToUniversalTime().ToString("o", inv));
        writer.WriteString("vlgenVersion", pack.VlgenVersion);
        writer.WriteString("zipEntryName", pack.ZipEntryName);

        writer.WritePropertyName("schema");
        JsonSerializer.Serialize(writer, pack.Schema, SchemaOptions);

        writer.WritePropertyName("data");
        WriteData(writer, pack);

        writer.WriteEndObject();
        writer.Flush();
    }

    /// <summary>Odczytuje paczkę ze strumienia GZip; błędny format to <see cref="InvalidDataException"/>.</summary>
    public static ModelPack Read(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        try
        {
            using var gzip = new GZipStream(source, CompressionMode.Decompress, leaveOpen: true);
            using var limited = new LimitedReadStream(gzip, MaxDecompressedBytes, "Paczka modelu");
            using var document = JsonDocument.Parse(limited);
            return ReadRoot(document.RootElement);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Brakujące pole, zły rodzaj wartości JSON lub liczba spoza zakresu to uszkodzona paczka, nie błąd programu.
            throw new InvalidDataException("Paczka modelu ma niepoprawny format: " + ex.Message, ex);
        }
    }

    /// <summary>Zapisuje paczkę do pliku (przez losowy plik roboczy i <see cref="File.Move(string, string, bool)"/>).</summary>
    public static void Save(ModelPack pack, string path)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var (stream, tempPath) = TempFiles.CreateSibling(fullPath);
        try
        {
            using (stream)
            {
                Write(pack, stream);
            }

            File.Move(tempPath, fullPath, overwrite: true);
        }
        catch
        {
            TempFiles.TryDelete(tempPath);
            throw;
        }
    }

    /// <summary>Wczytuje paczkę z pliku.</summary>
    public static ModelPack Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Read(stream);
    }

    private static void WriteData(Utf8JsonWriter writer, ModelPack pack)
    {
        var schemaTables = pack.Schema.Tables.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        writer.WriteStartObject();
        writer.WritePropertyName("tables");
        writer.WriteStartArray();
        foreach (var table in pack.Data.Tables)
        {
            if (!schemaTables.TryGetValue(table.Name, out var schema))
            {
                throw new InvalidDataException($"Dane tabeli '{table.Name}' nie mają jej w schemacie paczki.");
            }

            var kinds = new ModelValueKind[table.Columns.Count];
            for (var i = 0; i < kinds.Length; i++)
            {
                var column = schema.Columns.FirstOrDefault(c => string.Equals(c.Name, table.Columns[i], StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException($"Kolumna '{table.Name}.{table.Columns[i]}' z danych nie istnieje w schemacie paczki.");
                kinds[i] = ModelPackValues.KindOf(column.Type);
            }

            writer.WriteStartObject();
            writer.WriteString("name", table.Name);
            writer.WritePropertyName("columns");
            writer.WriteStartArray();
            foreach (var name in table.Columns)
            {
                writer.WriteStringValue(name);
            }

            writer.WriteEndArray();
            writer.WritePropertyName("rows");
            writer.WriteStartArray();
            foreach (var row in table.Rows)
            {
                if (row.Length != kinds.Length)
                {
                    throw new InvalidDataException($"Wiersz tabeli '{table.Name}' ma {row.Length} wartości zamiast {kinds.Length}.");
                }

                writer.WriteStartArray();
                for (var i = 0; i < row.Length; i++)
                {
                    WriteValue(writer, kinds[i], row[i]);
                }

                writer.WriteEndArray();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteValue(Utf8JsonWriter writer, ModelValueKind kind, object? raw)
    {
        var inv = CultureInfo.InvariantCulture;
        var value = ModelPackValues.Normalize(kind, raw);
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        switch (kind)
        {
            case ModelValueKind.Int16:
                writer.WriteNumberValue((short)value);
                break;
            case ModelValueKind.Int32:
                writer.WriteNumberValue((int)value);
                break;
            case ModelValueKind.Int64:
                writer.WriteNumberValue((long)value);
                break;
            case ModelValueKind.Byte:
                writer.WriteNumberValue((byte)value);
                break;
            case ModelValueKind.Boolean:
                writer.WriteBooleanValue((bool)value);
                break;
            case ModelValueKind.Single:
                {
                    var number = (float)value;
                    if (float.IsFinite(number))
                    {
                        writer.WriteNumberValue(number);
                    }
                    else
                    {
                        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
                        // JSON nie ma NaN ani nieskończoności: zapisujemy je jako tekst i odczytujemy z powrotem.
                        writer.WriteStringValue(number.ToString("R", inv));
                    }

                    break;
                }

            case ModelValueKind.Double:
                {
                    var number = (double)value;
                    if (double.IsFinite(number))
                    {
                        writer.WriteNumberValue(number);
                    }
                    else
                    {
                        writer.WriteStringValue(number.ToString("R", inv));
                    }

                    break;
                }

            case ModelValueKind.DateTime:
                writer.WriteStringValue(((DateTime)value).ToString("o", inv));
                break;
            case ModelValueKind.Decimal:
                writer.WriteStringValue(((decimal)value).ToString(inv));
                break;
            case ModelValueKind.Guid:
                writer.WriteStringValue(((Guid)value).ToString("D", inv));
                break;
            case ModelValueKind.Text:
                writer.WriteStringValue((string)value);
                break;
            case ModelValueKind.Binary:
                writer.WriteBase64StringValue((byte[])value);
                break;
            default:
                throw new NotSupportedException(kind.ToString());
        }
    }

    private static ModelPack ReadRoot(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Paczka modelu musi być obiektem JSON.");
        }

        var formatVersion = root.GetProperty("formatVersion").GetInt32();
        if (formatVersion != CurrentFormatVersion)
        {
            throw new InvalidDataException($"Nieobsługiwana wersja formatu paczki modelu: {formatVersion} (obsługiwana: {CurrentFormatVersion}).");
        }

        var schema = root.GetProperty("schema").Deserialize<ModelPackSchema>(SchemaOptions)
            ?? throw new InvalidDataException("Paczka modelu nie zawiera schematu.");
        var data = ReadData(root.GetProperty("data"), schema);

        int? databaseVersion = null;
        if (root.TryGetProperty("databaseVersion", out var versionElement) && versionElement.ValueKind == JsonValueKind.Number)
        {
            databaseVersion = versionElement.GetInt32();
        }

        return new ModelPack(
            formatVersion,
            RequiredString(root, "id"),
            OptionalString(root, "cpu"),
            OptionalString(root, "io"),
            RequiredString(root, "plcModel"),
            databaseVersion,
            OptionalString(root, "sourceFileName") ?? string.Empty,
            OptionalString(root, "sourceSha256") ?? string.Empty,
            DateTime.Parse(RequiredString(root, "importedAtUtc"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime(),
            OptionalString(root, "vlgenVersion") ?? string.Empty,
            OptionalString(root, "zipEntryName") ?? VisiLogicContainerEntry,
            schema,
            data);
    }

    private const string VisiLogicContainerEntry = "Current_OPLC.udb";

    private static ModelPackData ReadData(JsonElement element, ModelPackSchema schema)
    {
        var schemaTables = schema.Tables.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        var tables = new List<ModelPackTableData>();
        foreach (var table in element.GetProperty("tables").EnumerateArray())
        {
            var name = RequiredString(table, "name");
            if (!schemaTables.TryGetValue(name, out var tableSchema))
            {
                throw new InvalidDataException($"Dane tabeli '{name}' nie mają jej w schemacie paczki.");
            }

            var columns = table.GetProperty("columns").EnumerateArray().Select(c => c.GetString() ?? string.Empty).ToList();
            var kinds = columns
                .Select(c => ModelPackValues.KindOf((tableSchema.Columns.FirstOrDefault(s => string.Equals(s.Name, c, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException($"Kolumna '{name}.{c}' z danych nie istnieje w schemacie paczki.")).Type))
                .ToArray();

            var rows = new List<object?[]>();
            foreach (var rowElement in table.GetProperty("rows").EnumerateArray())
            {
                var row = new object?[kinds.Length];
                var index = 0;
                foreach (var cell in rowElement.EnumerateArray())
                {
                    if (index >= kinds.Length)
                    {
                        throw new InvalidDataException($"Wiersz tabeli '{name}' ma więcej wartości niż kolumn ({kinds.Length}).");
                    }

                    row[index] = ReadValue(cell, kinds[index]);
                    index++;
                }

                if (index != kinds.Length)
                {
                    throw new InvalidDataException($"Wiersz tabeli '{name}' ma {index} wartości zamiast {kinds.Length}.");
                }

                rows.Add(row);
            }

            tables.Add(new ModelPackTableData(name, columns, rows));
        }

        return new ModelPackData(tables);
    }

    private static object? ReadValue(JsonElement cell, ModelValueKind kind)
    {
        if (cell.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        var inv = CultureInfo.InvariantCulture;
        return kind switch
        {
            ModelValueKind.Int16 => cell.GetInt16(),
            ModelValueKind.Int32 => cell.GetInt32(),
            ModelValueKind.Int64 => cell.GetInt64(),
            ModelValueKind.Byte => cell.GetByte(),
            ModelValueKind.Boolean => cell.GetBoolean(),
            ModelValueKind.Single => cell.ValueKind == JsonValueKind.String
                ? float.Parse(cell.GetString()!, NumberStyles.Float, inv)
                : cell.GetSingle(),
            ModelValueKind.Double => cell.ValueKind == JsonValueKind.String
                ? double.Parse(cell.GetString()!, NumberStyles.Float, inv)
                : cell.GetDouble(),
            ModelValueKind.DateTime => DateTime.Parse(cell.GetString()!, inv, DateTimeStyles.RoundtripKind),
            ModelValueKind.Decimal => decimal.Parse(cell.GetString()!, NumberStyles.Number, inv),
            ModelValueKind.Guid => Guid.Parse(cell.GetString()!),
            ModelValueKind.Text => cell.GetString(),
            ModelValueKind.Binary => cell.GetBytesFromBase64(),
            _ => throw new NotSupportedException(kind.ToString()),
        };
    }

    private static string RequiredString(JsonElement element, string name) =>
        OptionalString(element, name) ?? throw new InvalidDataException($"Paczka modelu nie zawiera pola '{name}'.");

    private static string? OptionalString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
