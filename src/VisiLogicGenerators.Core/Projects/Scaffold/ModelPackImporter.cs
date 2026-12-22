using System.Data;
using System.Data.OleDb;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.CSharp.RuntimeBinder;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>Import of a model pack from an empty project (.vlp) or a raw database (.udb): schema through ADOX, data through OleDb.</summary>
public static class ModelPackImporter
{
    private const int GeneralTypeUnit = 1;
    private const int GeneralTypeIo = 2;

    // [WARNINGS AND CONSEQUENCES]
    // The source file is never modified: the database is copied to a work directory and opened read-only.
    // The password goes only into the connection string and is not stored in the pack or in messages.
    /// <summary>Loads a pack from <paramref name="sourcePath"/>; <paramref name="idOverride"/> replaces the computed identifier.</summary>
    public static ModelPack Import(string sourcePath, VisiLogicDatabaseOptions database, string? idOverride = null, string? vlgenVersion = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentNullException.ThrowIfNull(database);
        var fullSource = Path.GetFullPath(sourcePath);
        if (!File.Exists(fullSource))
        {
            throw new FileNotFoundException(Msg.Format(ProjectText.Scaffold_SourceMissing, fullSource), fullSource);
        }

        var sha256 = ComputeSha256(fullSource);
        var work = HmiVldArchive.CreateWorkDirectory("model_import");
        try
        {
            var extracted = VisiLogicContainer.Extract(fullSource, work);
            if (extracted.Kind is not (VisiLogicFileKind.Project or VisiLogicFileKind.Database))
            {
                throw new ArgumentException(Msg.Format(ProjectText.Scaffold_NotProjectOrDatabase, fullSource));
            }

            var (schema, rawData) = ReadDatabase(database, extracted.DatabasePath);
            // [WARNINGS AND CONSEQUENCES]
            // Packs go into a public repository: the project path (ProjectTable 24) is cleared and the build artifacts,
            // in which VisiLogic stores the path and the Windows account name, are removed.
            var data = ModelPackBuildArtifacts.Strip(ModelPackProjectName.Clear(rawData)).Data;
            var (cpu, io) = DetectModel(data);
            var id = !string.IsNullOrWhiteSpace(idOverride)
                ? idOverride.Trim()
                : cpu is null && io is null
                    ? throw new InvalidDataException(ProjectText.Scaffold_ModelNotDetected)
                    : ModelPackId.Compose(cpu, io);

            return new ModelPack(
                ModelPackSerializer.CurrentFormatVersion,
                id,
                cpu,
                io,
                cpu ?? io ?? id,
                DetectDatabaseVersion(data),
                Path.GetFileName(fullSource),
                sha256,
                DateTime.UtcNow,
                vlgenVersion ?? string.Empty,
                extracted.EntryName ?? VisiLogicContainer.ProjectEntryName,
                schema,
                data);
        }
        finally
        {
            OleDbConnection.ReleaseObjectPool();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            HmiVldArchive.TryDeleteDirectory(work);
        }
    }

    private static string ComputeSha256(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    // [INTENT AND RATIONALE]
    // GeneralType 1 is the unit (CPU or panel), GeneralType 2 is the I/O configuration (built-in or snap-in). With several
    // rows of a given kind, the first one in the table row order (primary key) is chosen.
    internal static (string? Cpu, string? Io) DetectModel(ModelPackData data)
    {
        var table = data.Tables.FirstOrDefault(t => string.Equals(t.Name, "HW_Elements", StringComparison.OrdinalIgnoreCase));
        if (table is null)
        {
            return (null, null);
        }

        var typeIndex = IndexOf(table.Columns, "GeneralType");
        var modelIndex = IndexOf(table.Columns, "ElementModel");
        if (typeIndex < 0 || modelIndex < 0)
        {
            return (null, null);
        }

        string? Pick(int generalType) => table.Rows
            .Where(r => r[typeIndex] is not null && Convert.ToInt32(r[typeIndex], CultureInfo.InvariantCulture) == generalType)
            .Select(r => (r[modelIndex] as string)?.Trim())
            .FirstOrDefault(m => !string.IsNullOrEmpty(m));

        return (Pick(GeneralTypeUnit), Pick(GeneralTypeIo));
    }

    internal static int? DetectDatabaseVersion(ModelPackData data)
    {
        var table = data.Tables.FirstOrDefault(t => string.Equals(t.Name, "ProjectTable", StringComparison.OrdinalIgnoreCase));
        if (table is null)
        {
            return null;
        }

        var idIndex = IndexOf(table.Columns, "ID");
        var valueIndex = IndexOf(table.Columns, "LongField");
        if (idIndex < 0 || valueIndex < 0)
        {
            return null;
        }

        foreach (var row in table.Rows)
        {
            if (row[idIndex] is not null && Convert.ToInt32(row[idIndex], CultureInfo.InvariantCulture) == 1 && row[valueIndex] is not null)
            {
                return Convert.ToInt32(row[valueIndex], CultureInfo.InvariantCulture);
            }
        }

        return null;
    }

    private static int IndexOf(IReadOnlyList<string> columns, string name)
    {
        for (var i = 0; i < columns.Count; i++)
        {
            if (string.Equals(columns[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    // ---- reading the database -------------------------------------------------------------------------------------

    private static (ModelPackSchema Schema, ModelPackData Data) ReadDatabase(VisiLogicDatabaseOptions database, string databasePath)
    {
        var provider = database.ResolveProvider();
        var password = database.EffectivePassword;
        object? catalogObject = null;
        OleDbConnection? oleConnection = null;
        try
        {
            var connectionString = OpenCatalog(provider, databasePath, password, out catalogObject);
            dynamic catalog = catalogObject!;

            oleConnection = new OleDbConnection(connectionString);
            oleConnection.Open();
            using var columnSchema = oleConnection.GetOleDbSchemaTable(OleDbSchemaGuid.Columns, [null, null, null, null])
                ?? throw new InvalidDataException(ProjectText.Scaffold_NoColumnSchema);

            var tables = new List<ModelPackTable>();
            int tableCount = catalog.Tables.Count;
            for (var i = 0; i < tableCount; i++)
            {
                dynamic table = catalog.Tables.Item(i);
                string name = table.Name;
                string kind = table.Type;
                if (name.StartsWith("MSys", StringComparison.OrdinalIgnoreCase) || name.StartsWith('~') || !string.Equals(kind, "TABLE", StringComparison.OrdinalIgnoreCase))
                {
                    Release((object?)table);
                    continue;
                }

                tables.Add(ReadTable((object)table, name, columnSchema));
                Release((object?)table);
            }

            var views = new List<ModelPackView>();
            int viewCount = catalog.Views.Count;
            for (var i = 0; i < viewCount; i++)
            {
                dynamic view = catalog.Views.Item(i);
                string viewName = view.Name;
                dynamic command = view.Command;
                string text = command.CommandText;
                views.Add(new ModelPackView(viewName, text));
                Release((object?)command);
                Release((object?)view);
            }

            tables.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            views.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            var schema = new ModelPackSchema(tables, views);
            var data = ReadData(oleConnection, schema);
            return (schema, data);
        }
        catch (Exception ex) when (ex is COMException or RuntimeBinderException)
        {
            throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_SchemaReadFailed, Mask(ex.Message, password)), ex);
        }
        finally
        {
            if (oleConnection is not null)
            {
                oleConnection.Close();
                oleConnection.Dispose();
            }

            if (catalogObject is not null)
            {
                try
                {
                    ((dynamic)catalogObject).ActiveConnection.Close();
                }
                catch (Exception ex) when (ex is COMException or RuntimeBinderException)
                {
                    // [ERROR HANDLING AND EDGE CASES]
                    // The ADOX connection may not have opened completely; the COM object is released below.
                }

                Release(catalogObject);
            }

            OleDbConnection.ReleaseObjectPool();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
    }

    // [ERROR HANDLING AND EDGE CASES]
    // Order of attempts: the vendor password with Read mode, then the same without the mode, then without a password (a copy
    // from another source). The connection string that worked is returned (also used by OleDb); it is not logged anywhere.
    private static string OpenCatalog(string provider, string path, string password, out object? catalogObject)
    {
        var notes = new List<string>();
        foreach (var candidatePassword in new[] { password, null })
        {
            foreach (var mode in new[] { "Read", null })
            {
                var builder = new OleDbConnectionStringBuilder { Provider = provider, DataSource = path };
                if (mode is not null)
                {
                    builder["Mode"] = mode;
                }

                if (candidatePassword is not null)
                {
                    builder["Jet OLEDB:Database Password"] = candidatePassword;
                }

                var connectionString = builder.ConnectionString;
                var type = Type.GetTypeFromProgID("ADOX.Catalog")
                    ?? throw new PlatformNotSupportedException(Msg.Format(ProjectText.Scaffold_ComClassNotRegistered, "ADOX.Catalog"));
                dynamic catalog = Activator.CreateInstance(type)!;
                try
                {
                    catalog.ActiveConnection = connectionString;
                    catalogObject = catalog;
                    return connectionString;
                }
                catch (Exception ex) when (ex is COMException or RuntimeBinderException)
                {
                    notes.Add(Mask(ex.Message, password));
                    Release((object?)catalog);
                }
            }
        }

        catalogObject = null;
        throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_AdoxOpenFailed, string.Join(" | ", notes.Distinct())));
    }

    private static ModelPackTable ReadTable(object tableObject, string name, DataTable columnSchema)
    {
        dynamic table = tableObject;
        var ordinals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (DataRow row in columnSchema.Rows)
        {
            if (string.Equals(Convert.ToString(row["TABLE_NAME"], CultureInfo.InvariantCulture), name, StringComparison.OrdinalIgnoreCase))
            {
                ordinals[Convert.ToString(row["COLUMN_NAME"], CultureInfo.InvariantCulture) ?? string.Empty] =
                    Convert.ToInt32(row["ORDINAL_POSITION"], CultureInfo.InvariantCulture);
            }
        }

        var columns = new List<(int Ordinal, ModelPackColumn Column)>();
        int columnCount = table.Columns.Count;
        for (var i = 0; i < columnCount; i++)
        {
            dynamic column = table.Columns.Item(i);
            string columnName = column.Name;
            var properties = ReadProperties((object?)column.Properties);
            var attributes = (int)column.Attributes;
            var type = (int)column.Type;
            var ordinal = ordinals.TryGetValue(columnName, out var position) ? position : int.MaxValue;
            columns.Add((ordinal, new ModelPackColumn(
                columnName,
                type,
                (int)column.DefinedSize,
                (int)column.Precision,
                (int)column.NumericScale,
                properties.TryGetValue("Nullable", out var nullable) ? AsBool(nullable) : (attributes & 2) != 0,
                AsBool(properties.GetValueOrDefault("Autoincrement")),
                AsLong(properties.GetValueOrDefault("Seed")),
                AsLong(properties.GetValueOrDefault("Increment")),
                AsText(properties.GetValueOrDefault("Default")),
                AsText(properties.GetValueOrDefault("Description")),
                AsBool(properties.GetValueOrDefault("Jet OLEDB:Allow Zero Length")),
                AsBool(properties.GetValueOrDefault("Jet OLEDB:Compressed UNICODE Strings")),
                properties.TryGetValue("Fixed Length", out var fixedLength) ? AsBool(fixedLength) : (attributes & 1) != 0,
                AsBool(properties.GetValueOrDefault("Jet OLEDB:Hyperlink")),
                AsBool(properties.GetValueOrDefault("Jet OLEDB:One BLOB per Page")),
                AsBool(properties.GetValueOrDefault("Jet OLEDB:AutoGenerate")),
                AsBool(properties.GetValueOrDefault("Jet OLEDB:IISAM Not Last Column")),
                AsText(properties.GetValueOrDefault("Jet OLEDB:Column Validation Rule")),
                AsText(properties.GetValueOrDefault("Jet OLEDB:Column Validation Text")))));
            Release((object?)column);
        }

        var sortedColumns = columns.OrderBy(c => c.Ordinal).Select(c => c.Column).ToList();

        var indexes = new List<ModelPackIndex>();
        int indexCount = table.Indexes.Count;
        for (var i = 0; i < indexCount; i++)
        {
            dynamic index = table.Indexes.Item(i);
            var indexColumns = new List<ModelPackIndexColumn>();
            int indexColumnCount = index.Columns.Count;
            for (var j = 0; j < indexColumnCount; j++)
            {
                dynamic indexColumn = index.Columns.Item(j);
                string indexColumnName = indexColumn.Name;
                indexColumns.Add(new ModelPackIndexColumn(indexColumnName, (int)indexColumn.SortOrder == 2));
                Release((object?)indexColumn);
            }

            string indexName = index.Name;
            indexes.Add(new ModelPackIndex(indexName, (bool)index.PrimaryKey, (bool)index.Unique, (int)index.IndexNulls, indexColumns));
            Release((object?)index);
        }

        indexes.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        var indexNames = indexes.Select(i => i.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var keys = new List<ModelPackKey>();
        int keyCount = table.Keys.Count;
        for (var i = 0; i < keyCount; i++)
        {
            dynamic key = table.Keys.Item(i);
            var keyColumns = new List<ModelPackKeyColumn>();
            int keyColumnCount = key.Columns.Count;
            for (var j = 0; j < keyColumnCount; j++)
            {
                dynamic keyColumn = key.Columns.Item(j);
                string keyColumnName = keyColumn.Name;
                keyColumns.Add(new ModelPackKeyColumn(keyColumnName, SafeText(() => (string?)keyColumn.RelatedColumn)));
                Release((object?)keyColumn);
            }

            string keyName = key.Name;
            var keyType = (int)key.Type;
            keys.Add(new ModelPackKey(
                keyName,
                keyType,
                SafeText(() => (string?)key.RelatedTable),
                (int)key.UpdateRule,
                (int)key.DeleteRule,
                keyType != 2 || indexNames.Contains(keyName),
                keyColumns));
            Release((object?)key);
        }

        keys.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        return new ModelPackTable(name, sortedColumns, indexes, keys);
    }

    // [ERROR HANDLING AND EDGE CASES]
    // Reading RelatedTable/RelatedColumn of primary keys may throw a COM exception; the value is then null, and so is empty text.
    private static string? SafeText(Func<string?> read)
    {
        try
        {
            var value = read();
            return string.IsNullOrEmpty(value) ? null : value;
        }
        catch (Exception ex) when (ex is COMException or RuntimeBinderException)
        {
            return null;
        }
    }

    // [WARNINGS AND CONSEQUENCES]
    // Properties whose name contains "Password" are skipped, so that the password does not get into the pack.
    private static Dictionary<string, object?> ReadProperties(object? propertiesObject)
    {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        if (propertiesObject is null)
        {
            return result;
        }

        dynamic properties = propertiesObject;
        int count = properties.Count;
        for (var i = 0; i < count; i++)
        {
            dynamic property = properties.Item(i);
            try
            {
                string name = property.Name;
                if (string.IsNullOrEmpty(name) || name.Contains("Password", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    result[name] = (object?)property.Value;
                }
                catch (Exception ex) when (ex is COMException or RuntimeBinderException)
                {
                    result[name] = null;
                }
            }
            finally
            {
                Release((object?)property);
            }
        }

        return result;
    }

    private static bool AsBool(object? value) => value is bool flag && flag;

    private static long AsLong(object? value) =>
        value is null or DBNull ? 0 : Convert.ToInt64(value, CultureInfo.InvariantCulture);

    private static string? AsText(object? value)
    {
        if (value is null or DBNull)
        {
            return null;
        }

        var text = Convert.ToString(value, CultureInfo.InvariantCulture);
        return string.IsNullOrEmpty(text) ? null : text;
    }

    // ---- reading the data -----------------------------------------------------------------------------------------

    private static ModelPackData ReadData(OleDbConnection connection, ModelPackSchema schema)
    {
        var tables = new List<ModelPackTableData>();
        foreach (var table in schema.Tables)
        {
            var columnNames = table.Columns.Select(c => c.Name).ToList();
            var kinds = table.Columns.Select(c => ModelPackValues.KindOf(c.Type)).ToArray();

            // [WARNINGS AND CONSEQUENCES]
            // The names come from the database schema and are validated (no square brackets); the query contains no input values.
            var sql = $"SELECT {string.Join(", ", columnNames.Select(n => ModelPackValues.Bracket(n)))} FROM {ModelPackValues.Bracket(table.Name)}";
            var rows = new List<object?[]>();
#pragma warning disable CA2100
            using (var command = new OleDbCommand(sql, connection))
#pragma warning restore CA2100
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    var row = new object?[kinds.Length];
                    for (var i = 0; i < kinds.Length; i++)
                    {
                        row[i] = ModelPackValues.Normalize(kinds[i], reader.GetValue(i));
                    }

                    rows.Add(row);
                }
            }

            tables.Add(new ModelPackTableData(table.Name, columnNames, ModelPackValues.SortRows(table, columnNames, rows)));
        }

        return new ModelPackData(tables);
    }

    private static void Release(object? comObject)
    {
        if (comObject is not null && Marshal.IsComObject(comObject))
        {
            try
            {
                Marshal.FinalReleaseComObject(comObject);
            }
            catch (ArgumentException)
            {
                // [ERROR HANDLING AND EDGE CASES]
                // The object has already been released; the repeated release can be skipped.
            }
        }
    }

    private static string Mask(string message, string password) =>
        string.IsNullOrEmpty(password) ? message : message.Replace(password, "***", StringComparison.Ordinal);
}
