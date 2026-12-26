using System.Globalization;
using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>Writing and reading of a model pack: JSON (UTF-8) compressed with GZip.</summary>
public static class ModelPackSerializer
{
    /// <summary>Supported pack format version.</summary>
    public const int CurrentFormatVersion = 1;

    // [ERROR HANDLING AND EDGE CASES]
    // Model packs are at most a few MB after decompression; the limit stops a crafted GZip (decompression bomb) before
    // JsonDocument builds it in memory. `model list` loads every pack in the directory, so the limit applies there too.
    /// <summary>The maximum number of JSON bytes after decompressing a pack.</summary>
    public const long MaxDecompressedBytes = 256L * 1024 * 1024;

    private static readonly JsonSerializerOptions SchemaOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // [ARCHITECTURE AND ADR]
    // The header and the data are written by hand (Utf8JsonWriter), because column values depend on the column type in the
    // schema: numbers as JSON numbers, Currency/Numeric as invariant text, dates as ISO 8601, GUID as text, binaries as Base64.
    // The schema consists of ordinary records serialized by System.Text.Json.
    /// <summary>Writes the pack to a stream (GZip + JSON); the destination stream stays open.</summary>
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

    /// <summary>Reads a pack from a GZip stream; an invalid format gives an <see cref="InvalidDataException"/>.</summary>
    public static ModelPack Read(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        try
        {
            using var gzip = new GZipStream(source, CompressionMode.Decompress, leaveOpen: true);
            using var limited = new LimitedReadStream(gzip, MaxDecompressedBytes, ProjectText.Scaffold_ModelPackName);
            using var document = JsonDocument.Parse(limited);
            return ReadRoot(document.RootElement);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
        {
            // [ERROR HANDLING AND EDGE CASES]
            // A missing field, a wrong kind of JSON value or an out-of-range number means a damaged pack, not a program error.
            throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_InvalidPackFormat, ex.Message), ex);
        }
    }

    /// <summary>Saves the pack to a file (through a random work file and <see cref="File.Move(string, string, bool)"/>).</summary>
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

    /// <summary>Loads a pack from a file.</summary>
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
                throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_DataTableNotInSchema, table.Name));
            }

            var kinds = new ModelValueKind[table.Columns.Count];
            for (var i = 0; i < kinds.Length; i++)
            {
                var column = schema.Columns.FirstOrDefault(c => string.Equals(c.Name, table.Columns[i], StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_DataColumnNotInSchema, table.Name, table.Columns[i]));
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
                    throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_RowValueCount, table.Name, row.Length, kinds.Length));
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
                        // [INTENT AND RATIONALE]
                        // On .NET Framework WriteNumberValue writes more digits than on .NET 10 (12.3000002 instead of 12.3).
                        writer.WriteRawValue(RoundTripText.Format(number));
                    }
                    else
                    {
                        // [ERROR HANDLING AND EDGE CASES]
                        // JSON has no NaN or infinity: they are written as text and read back.
                        writer.WriteStringValue(number.ToString("R", inv));
                    }

                    break;
                }

            case ModelValueKind.Double:
                {
                    var number = (double)value;
                    if (double.IsFinite(number))
                    {
                        writer.WriteRawValue(RoundTripText.Format(number));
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
            throw new InvalidDataException(ProjectText.Scaffold_PackNotObject);
        }

        var formatVersion = root.GetProperty("formatVersion").GetInt32();
        if (formatVersion != CurrentFormatVersion)
        {
            throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_UnsupportedFormatVersion, formatVersion, CurrentFormatVersion));
        }

        var schema = root.GetProperty("schema").Deserialize<ModelPackSchema>(SchemaOptions)
            ?? throw new InvalidDataException(ProjectText.Scaffold_NoSchema);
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
                throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_DataTableNotInSchema, name));
            }

            var columns = table.GetProperty("columns").EnumerateArray().Select(c => c.GetString() ?? string.Empty).ToList();
            var kinds = columns
                .Select(c => ModelPackValues.KindOf((tableSchema.Columns.FirstOrDefault(s => string.Equals(s.Name, c, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_DataColumnNotInSchema, name, c))).Type))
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
                        throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_RowTooManyValues, name, kinds.Length));
                    }

                    row[index] = ReadValue(cell, kinds[index]);
                    index++;
                }

                if (index != kinds.Length)
                {
                    throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_RowValueCount, name, index, kinds.Length));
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
        OptionalString(element, name) ?? throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_PackFieldMissing, name));

    private static string? OptionalString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
