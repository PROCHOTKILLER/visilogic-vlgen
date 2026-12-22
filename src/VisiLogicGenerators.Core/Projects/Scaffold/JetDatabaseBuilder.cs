using System.Data.OleDb;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.CSharp.RuntimeBinder;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>Result of the database build: the path of the <c>.udb</c> file and warnings (e.g. DAO missing for non-enforced relations).</summary>
public sealed record JetBuildResult(string DatabasePath, IReadOnlyList<string> Warnings);

/// <summary>Builds the Jet 4.0 database of a VisiLogic project from scratch based on a model pack (ADOX, OleDb, DAO through COM; x86 process).</summary>
public static class JetDatabaseBuilder
{
    private const int EngineType = 5;
    private const int LocaleIdentifier = 1033;
    private const string DaoProgId = "DAO.DBEngine.36";
    private const int DaoDontEnforce = 2;

    // [ARCHITECTURE AND ADR]
    // The order of the steps follows from the limitations of Jet and ADOX:
    // 1) tables, columns, ALTER COLUMN corrections (WITH COMP, NOT NULL, BIT), column properties, indexes;
    // 2) data by a parameterized INSERT through OleDb (AutoNumber with explicit values), after ADOX is closed;
    // 3) AutoNumber Seed (after the data), foreign keys with an index (ADOX);
    // 4) non-enforced relations through DAO (ADOX closed), because ADOX and Jet SQL always create an enforced relation;
    // 5) views in dependency order.
    /// <summary>Creates the database in <paramref name="databasePath"/> (an existing file is replaced).</summary>
    public static JetBuildResult Build(ModelPack pack, string databasePath, VisiLogicDatabaseOptions database)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        ArgumentNullException.ThrowIfNull(database);

        var provider = database.ResolveProvider();
        var password = database.EffectivePassword;
        var fullPath = Path.GetFullPath(databasePath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        ValidateNames(pack);
        var lockPath = Path.ChangeExtension(fullPath, ".ldb");
        DeleteIfExists(fullPath);
        DeleteIfExists(lockPath);

        var warnings = new List<string>();
        var schema = pack.Schema;
        try
        {
            CreateStructure(provider, fullPath, password, schema, warnings);
            WaitForLockRelease(lockPath);
            InsertData(database, fullPath, pack);

            var nonEnforced = new List<(string Table, ModelPackKey Key)>();
            var daoAvailable = Type.GetTypeFromProgID(DaoProgId) is not null;
            ApplySeedsAndKeys(provider, fullPath, password, schema, daoAvailable, nonEnforced, warnings);
            if (nonEnforced.Count > 0)
            {
                CreateRelationsViaDao(fullPath, password, nonEnforced);
            }

            CreateViews(provider, fullPath, password, schema);
        }
        catch (Exception ex) when (ex is COMException or RuntimeBinderException)
        {
            throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_BuildFailed, Mask(ex.Message, password)), ex);
        }
        catch (OleDbException ex)
        {
            throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_DataWriteFailed, Mask(ex.Message, password)), ex);
        }
        finally
        {
            OleDbConnection.ReleaseObjectPool();
            CollectCom();
            WaitForLockRelease(lockPath);
        }

        return new JetBuildResult(fullPath, warnings);
    }

    private static void WaitForLockRelease(string lockPath)
    {
        for (var i = 0; i < 20 && File.Exists(lockPath); i++)
        {
            Thread.Sleep(250);
        }
    }

    // [ERROR HANDLING AND EDGE CASES]
    // A database created by ADOX Catalog.Create is opened in exclusive mode, and Jet releases it only after all COM objects
    // of the catalog are released (finalizers). The first opening through OleDb is therefore sometimes rejected with a message
    // about a database opened in exclusive mode (observed sporadically during model import). The opening is retried with a
    // growing delay; a persistent error after the last attempt is passed on unchanged.
    private static OleDbConnection OpenWithRetry(VisiLogicDatabaseOptions database, string path)
    {
        const int attempts = 8;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return database.OpenConnection(path, readOnly: false, usePassword: true);
            }
            catch (OleDbException) when (attempt < attempts)
            {
                OleDbConnection.ReleaseObjectPool();
                CollectCom();
                Thread.Sleep(250 * attempt);
            }
        }
    }

    // [ALGORITHM AND MATH]
    // Topological sort (Kahn) over the view names occurring in the command text of another view (as a whole word,
    // case-insensitive). In each round the first view in the list whose dependencies are already created is chosen, so
    // without dependencies the input order is preserved. A cycle is a pack error.
    /// <summary>Orders the views so that each one is created after the views it refers to.</summary>
    public static IReadOnlyList<ModelPackView> OrderViews(IReadOnlyList<ModelPackView> views)
    {
        ArgumentNullException.ThrowIfNull(views);
        var remaining = views.ToList();
        var dependencies = remaining.ToDictionary(
            v => v.Name,
            v => remaining
                .Where(other => !string.Equals(other.Name, v.Name, StringComparison.OrdinalIgnoreCase) && References(v.Command, other.Name))
                .Select(other => other.Name)
                .ToList(),
            StringComparer.OrdinalIgnoreCase);

        var created = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ordered = new List<ModelPackView>(remaining.Count);
        while (remaining.Count > 0)
        {
            var next = remaining.FirstOrDefault(v => dependencies[v.Name].All(name => created.Contains(name)));
            if (next is null)
            {
                throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_CyclicViews, string.Join(", ", remaining.Select(v => v.Name))));
            }

            ordered.Add(next);
            remaining.Remove(next);
            created.Add(next.Name);
        }

        return ordered;
    }

    private static bool References(string command, string viewName) =>
        Regex.IsMatch(command ?? string.Empty, @"(?<!\w)" + Regex.Escape(viewName) + @"(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // ---- step 1: structure ----------------------------------------------------------------------------------------

    private static void CreateStructure(string provider, string path, string password, ModelPackSchema schema, List<string> warnings)
    {
        object? catalogObject = null;
        object? connectionObject = null;
        try
        {
            dynamic catalog = CreateCom("ADOX.Catalog");
            catalogObject = catalog;
            dynamic connection = catalog.Create(BuildConnectionString(provider, path, password, forCreate: true));
            connectionObject = connection;

            foreach (var table in schema.Tables)
            {
                dynamic adoxTable = CreateCom("ADOX.Table");
                adoxTable.Name = table.Name;
                adoxTable.ParentCatalog = catalog;
                foreach (var column in table.Columns)
                {
                    dynamic adoxColumn = CreateCom("ADOX.Column");
                    adoxColumn.Name = column.Name;
                    adoxColumn.ParentCatalog = catalog;
                    adoxColumn.Type = column.Type;
                    if (column.Type is 202 or 204 or 200 or 201 or 130 or 128)
                    {
                        adoxColumn.DefinedSize = column.DefinedSize;
                    }

                    // [WARNINGS AND CONSEQUENCES]
                    // For AutoNumber, setting Attributes breaks Append (Jet assigns them itself); before Tables.Append only
                    // Autoincrement is set. Default, Zero Length and Compressed set earlier also break Append, so they come later.
                    if (column.Autoincrement)
                    {
                        adoxColumn.Properties.Item("Autoincrement").Value = true;
                    }
                    else
                    {
                        adoxColumn.Attributes = AttributesOf(column);
                    }

                    adoxTable.Columns.Append(adoxColumn);
                    Release((object?)adoxColumn);
                }

                try
                {
                    catalog.Tables.Append(adoxTable);
                }
                catch (Exception ex) when (ex is COMException or RuntimeBinderException)
                {
                    throw new InvalidDataException($"Tables.Append {table.Name}: {Mask(ex.Message, password)}", ex);
                }

                Release((object?)adoxTable);
            }

            AlterColumns(connection, schema, password);
            catalog.Tables.Refresh();
            SetColumnProperties(catalog, schema, warnings, password);
            CreateIndexes(catalog, schema, password);
        }
        finally
        {
            CloseCatalog(connectionObject, catalogObject);
        }
    }

    // [WARNINGS AND CONSEQUENCES]
    // ADOX does not allow setting Compressed UNICODE Strings (neither before nor after Append), and text columns are created
    // with compressed Unicode. BINARY(n) gives Fixed Length and no Zero Length, and BIT gives Nullable for bool: all of this
    // is corrected by Jet SQL ALTER COLUMN according to the pack.
    private static void AlterColumns(dynamic connection, ModelPackSchema schema, string password)
    {
        foreach (var table in schema.Tables)
        {
            foreach (var column in table.Columns)
            {
                var isNullableBit = column.Type == 11 && column.Nullable;
                if (column.Type is not (202 or 203 or 204) && !isNullableBit)
                {
                    continue;
                }

                var typeSql = column.Type switch
                {
                    202 => $"TEXT({column.DefinedSize})",
                    203 => "MEMO",
                    204 => $"BINARY({column.DefinedSize})",
                    _ => "BIT",
                };
                var compressed = column.Type is 202 or 203 && column.CompressedUnicode ? " WITH COMP" : string.Empty;
                var notNull = column.Nullable ? string.Empty : " NOT NULL";
                var sql = $"ALTER TABLE {ModelPackValues.Bracket(table.Name)} ALTER COLUMN {ModelPackValues.Bracket(column.Name)} {typeSql}{compressed}{notNull}";
                try
                {
                    connection.Execute(sql);
                }
                catch (Exception ex) when (ex is COMException or RuntimeBinderException)
                {
                    throw new InvalidDataException($"ALTER COLUMN {table.Name}.{column.Name}: {Mask(ex.Message, password)}", ex);
                }
            }
        }
    }

    private static void SetColumnProperties(dynamic catalog, ModelPackSchema schema, List<string> warnings, string password)
    {
        foreach (var table in schema.Tables)
        {
            dynamic adoxTable = catalog.Tables.Item(table.Name);
            foreach (var column in table.Columns)
            {
                dynamic adoxColumn = adoxTable.Columns.Item(column.Name);
                dynamic properties = adoxColumn.Properties;
                try
                {
                    if (!string.IsNullOrEmpty(column.Default))
                    {
                        properties.Item("Default").Value = column.Default;
                    }

                    if (!string.IsNullOrEmpty(column.Description))
                    {
                        properties.Item("Description").Value = column.Description;
                    }

                    Reconcile(properties, table.Name, column.Name, "Nullable", column.Nullable, warnings, password);
                    Reconcile(properties, table.Name, column.Name, "Fixed Length", column.FixedLength, warnings, password);
                    if (column.Type is 202 or 203 or 204)
                    {
                        Reconcile(properties, table.Name, column.Name, "Jet OLEDB:Allow Zero Length", column.AllowZeroLength, warnings, password);
                    }

                    if (column.Hyperlink)
                    {
                        properties.Item("Jet OLEDB:Hyperlink").Value = true;
                    }

                    if (column.OneBlobPerPage)
                    {
                        properties.Item("Jet OLEDB:One BLOB per Page").Value = true;
                    }

                    if (column.AutoGenerate)
                    {
                        properties.Item("Jet OLEDB:AutoGenerate").Value = true;
                    }

                    if (column.IisamNotLastColumn)
                    {
                        properties.Item("Jet OLEDB:IISAM Not Last Column").Value = true;
                    }

                    if (!string.IsNullOrEmpty(column.ValidationRule))
                    {
                        properties.Item("Jet OLEDB:Column Validation Rule").Value = column.ValidationRule;
                    }

                    if (!string.IsNullOrEmpty(column.ValidationText))
                    {
                        properties.Item("Jet OLEDB:Column Validation Text").Value = column.ValidationText;
                    }
                }
                catch (Exception ex) when (ex is COMException or RuntimeBinderException)
                {
                    throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_ColumnPropertyFailed, table.Name, column.Name, Mask(ex.Message, password)), ex);
                }
                finally
                {
                    Release((object?)adoxColumn);
                }
            }

            Release((object?)adoxTable);
        }
    }

    // [ERROR HANDLING AND EDGE CASES]
    // Default property values after creation by ADOX can differ from those in the pack; a failed reconciliation is a warning,
    // and the import self-check will catch the discrepancy.
    private static void Reconcile(dynamic properties, string table, string column, string name, bool wanted, List<string> warnings, string password)
    {
        dynamic property = properties.Item(name);
        var current = ReadBool((object?)property.Value);
        if (current == wanted)
        {
            return;
        }

        try
        {
            property.Value = wanted;
        }
        catch (Exception ex) when (ex is COMException or RuntimeBinderException)
        {
            warnings.Add(Msg.Format(ProjectText.Scaffold_ColumnPropertyNotSet, table, column, name, wanted, Mask(ex.Message, password)));
        }
    }

    private static void CreateIndexes(dynamic catalog, ModelPackSchema schema, string password)
    {
        foreach (var table in schema.Tables)
        {
            // [INTENT AND RATIONALE]
            // Indexes named after foreign keys are created by Keys.Append, so they are skipped here (otherwise a duplicate index).
            var foreignKeyNames = table.Keys
                .Where(k => k.Type == 2)
                .Select(k => k.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            dynamic adoxTable = catalog.Tables.Item(table.Name);
            var ordered = table.Indexes.Where(i => i.PrimaryKey).Concat(table.Indexes.Where(i => !i.PrimaryKey));
            foreach (var index in ordered)
            {
                if (foreignKeyNames.Contains(index.Name))
                {
                    continue;
                }

                dynamic adoxIndex = CreateCom("ADOX.Index");
                adoxIndex.Name = index.Name;
                adoxIndex.PrimaryKey = index.PrimaryKey;
                adoxIndex.Unique = index.Unique;
                adoxIndex.IndexNulls = index.IndexNulls;
                foreach (var indexColumn in index.Columns)
                {
                    adoxIndex.Columns.Append(indexColumn.Name);
                    dynamic columnItem = adoxIndex.Columns.Item(indexColumn.Name);
                    columnItem.SortOrder = indexColumn.Descending ? 2 : 1;
                }

                try
                {
                    adoxTable.Indexes.Append(adoxIndex);
                }
                catch (Exception ex) when (ex is COMException or RuntimeBinderException)
                {
                    throw new InvalidDataException($"Indexes.Append {table.Name}.{index.Name}: {Mask(ex.Message, password)}", ex);
                }

                Release((object?)adoxIndex);
            }

            Release((object?)adoxTable);
        }
    }

    // ---- step 2: data ---------------------------------------------------------------------------------------------

    private static void InsertData(VisiLogicDatabaseOptions database, string path, ModelPack pack)
    {
        var schemaTables = pack.Schema.Tables.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        using var connection = OpenWithRetry(database, path);
        foreach (var data in pack.Data.Tables)
        {
            if (data.Rows.Count == 0)
            {
                continue;
            }

            var tableSchema = schemaTables[data.Name];
            var columns = data.Columns
                .Select(name => tableSchema.Columns.First(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            // [WARNINGS AND CONSEQUENCES]
            // Table and column names come from the pack and are validated (no square brackets); values are passed only
            // through parameters.
            var sql = $"INSERT INTO {ModelPackValues.Bracket(data.Name)} ({string.Join(", ", columns.Select(c => ModelPackValues.Bracket(c.Name)))}) " +
                      $"VALUES ({string.Join(", ", columns.Select(_ => "?"))})";

            using var transaction = connection.BeginTransaction();
#pragma warning disable CA2100
            using var command = new OleDbCommand(sql, connection, transaction);
#pragma warning restore CA2100
            foreach (var column in columns)
            {
                var parameter = new OleDbParameter { OleDbType = MapOleDbType(column.Type) };
                if (column.Type == 131)
                {
                    parameter.Precision = (byte)Math.Clamp(column.Precision, 1, 28);
                    parameter.Scale = (byte)Math.Clamp(column.NumericScale, 0, 28);
                }

                command.Parameters.Add(parameter);
            }

            foreach (var row in data.Rows)
            {
                for (var i = 0; i < columns.Count; i++)
                {
                    command.Parameters[i].Value = row[i] ?? DBNull.Value;
                }

                command.ExecuteNonQuery();
            }

            transaction.Commit();
        }
    }

    // [ARCHITECTURE AND ADR]
    // Mapping of ADOX DataTypeEnum -> OleDbType: numbers and dates directly, Currency/Numeric as decimal, GUID, text
    // (Char/VarChar/WChar/VarWChar/memo) and binaries (Binary/VarBinary/LongVarBinary for an OLE field).
    private static OleDbType MapOleDbType(int adoxType) => adoxType switch
    {
        2 => OleDbType.SmallInt,
        3 => OleDbType.Integer,
        4 => OleDbType.Single,
        5 => OleDbType.Double,
        6 => OleDbType.Currency,
        7 or 135 => OleDbType.Date,
        11 => OleDbType.Boolean,
        17 => OleDbType.UnsignedTinyInt,
        20 => OleDbType.BigInt,
        72 => OleDbType.Guid,
        131 => OleDbType.Numeric,
        129 => OleDbType.Char,
        130 => OleDbType.WChar,
        200 => OleDbType.VarChar,
        201 => OleDbType.LongVarChar,
        202 => OleDbType.VarWChar,
        203 => OleDbType.LongVarWChar,
        128 => OleDbType.Binary,
        204 => OleDbType.VarBinary,
        205 => OleDbType.LongVarBinary,
        _ => throw new NotSupportedException(Msg.Format(ProjectText.Scaffold_AdoxTypeNotSupportedInInsert, adoxType)),
    };

    // ---- step 3: Seed and foreign keys ----------------------------------------------------------------------------

    private static void ApplySeedsAndKeys(
        string provider,
        string path,
        string password,
        ModelPackSchema schema,
        bool daoAvailable,
        List<(string Table, ModelPackKey Key)> nonEnforced,
        List<string> warnings)
    {
        object? catalogObject = null;
        object? connectionObject = null;
        try
        {
            dynamic catalog = OpenCatalog(provider, path, password);
            catalogObject = catalog;
            dynamic connection = catalog.ActiveConnection;
            connectionObject = connection;
            catalog.Tables.Refresh();

            foreach (var table in schema.Tables)
            {
                foreach (var column in table.Columns.Where(c => c.Autoincrement))
                {
                    ApplySeed(catalog, connection, table.Name, column, warnings, password);
                }
            }

            foreach (var table in schema.Tables)
            {
                foreach (var key in table.Keys.Where(k => k.Type == 2))
                {
                    if (!key.Enforced && daoAvailable)
                    {
                        nonEnforced.Add((table.Name, key));
                        continue;
                    }

                    if (!key.Enforced)
                    {
                        warnings.Add(Msg.Format(ProjectText.Scaffold_DaoUnavailableRelation, table.Name, key.Name, DaoProgId));
                    }

                    AppendKey(catalog, table.Name, key, warnings, password, tolerateFailure: !key.Enforced);
                }
            }
        }
        finally
        {
            CloseCatalog(connectionObject, catalogObject);
        }
    }

    private static void ApplySeed(dynamic catalog, dynamic connection, string table, ModelPackColumn column, List<string> warnings, string password)
    {
        var current = -1L;
        try
        {
            var raw = (object?)catalog.Tables.Item(table).Columns.Item(column.Name).Properties.Item("Seed").Value;
            if (raw is not null and not DBNull)
            {
                current = Convert.ToInt64(raw, CultureInfo.InvariantCulture);
            }
        }
        catch (Exception ex) when (ex is COMException or RuntimeBinderException)
        {
            current = -1;
        }

        if (current == column.Seed)
        {
            return;
        }

        try
        {
            // [WARNINGS AND CONSEQUENCES]
            // The Seed property is of type Long (VT_I4); an Int64 value would give a VT_I8 VARIANT, which Jet does not accept.
            dynamic seed = catalog.Tables.Item(table).Columns.Item(column.Name).Properties.Item("Seed");
            seed.Value = checked((int)column.Seed);
            return;
        }
        catch (Exception ex) when (ex is COMException or RuntimeBinderException)
        {
            // [ERROR HANDLING AND EDGE CASES]
            // Some Jet versions reject writing the Seed property; ALTER COLUMN COUNTER(seed, increment) is then used.
        }

        try
        {
            var sql = $"ALTER TABLE {ModelPackValues.Bracket(table)} ALTER COLUMN {ModelPackValues.Bracket(column.Name)} COUNTER({column.Seed}, {column.Increment})";
            connection.Execute(sql);
        }
        catch (Exception ex) when (ex is COMException or RuntimeBinderException)
        {
            warnings.Add(Msg.Format(ProjectText.Scaffold_SeedNotSet, table, column.Name, column.Seed, Mask(ex.Message, password)));
        }
    }

    private static void AppendKey(dynamic catalog, string table, ModelPackKey key, List<string> warnings, string password, bool tolerateFailure)
    {
        dynamic adoxKey = CreateCom("ADOX.Key");
        try
        {
            adoxKey.Name = key.Name;
            adoxKey.Type = 2;
            adoxKey.RelatedTable = key.RelatedTable;
            adoxKey.UpdateRule = key.UpdateRule;
            adoxKey.DeleteRule = key.DeleteRule;
            foreach (var column in key.Columns)
            {
                adoxKey.Columns.Append(column.Name);
                dynamic keyColumn = adoxKey.Columns.Item(column.Name);
                keyColumn.RelatedColumn = column.RelatedColumn;
            }

            dynamic adoxTable = catalog.Tables.Item(table);
            adoxTable.Keys.Append(adoxKey);
            Release((object?)adoxTable);
        }
        catch (Exception ex) when (ex is COMException or RuntimeBinderException)
        {
            if (!tolerateFailure)
            {
                throw new InvalidDataException($"Keys.Append {table}.{key.Name}: {Mask(ex.Message, password)}", ex);
            }

            warnings.Add(Msg.Format(ProjectText.Scaffold_RelationNotCreated, table, key.Name, Mask(ex.Message, password)));
        }
        finally
        {
            Release((object?)adoxKey);
        }
    }

    // ---- step 4: non-enforced relations (DAO) ---------------------------------------------------------------------

    private static void CreateRelationsViaDao(string path, string password, List<(string Table, ModelPackKey Key)> relations)
    {
        var type = Type.GetTypeFromProgID(DaoProgId)
            ?? throw new PlatformNotSupportedException(Msg.Format(ProjectText.Scaffold_ComClassUnavailable, DaoProgId));
        dynamic engine = Activator.CreateInstance(type)!;
        dynamic? daoDatabase = null;
        try
        {
            daoDatabase = engine.OpenDatabase(path, false, false, ";PWD=" + password);
            foreach (var (table, key) in relations)
            {
                dynamic relation = daoDatabase.CreateRelation(key.Name, key.RelatedTable, table, DaoDontEnforce);
                foreach (var column in key.Columns)
                {
                    dynamic field = relation.CreateField(column.RelatedColumn);
                    field.ForeignName = column.Name;
                    relation.Fields.Append(field);
                    Release((object?)field);
                }

                try
                {
                    daoDatabase.Relations.Append(relation);
                }
                catch (Exception ex) when (ex is COMException or RuntimeBinderException)
                {
                    throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_DaoRelationFailed, table, key.Name, Mask(ex.Message, password)), ex);
                }

                Release((object?)relation);
            }
        }
        finally
        {
            if (daoDatabase is not null)
            {
                try
                {
                    daoDatabase.Close();
                }
                catch (Exception ex) when (ex is COMException or RuntimeBinderException)
                {
                    // [ERROR HANDLING AND EDGE CASES]
                    // Closing the DAO database must not replace the original error.
                }

                Release((object?)daoDatabase);
            }

            Release((object?)engine);
            CollectCom();
        }
    }

    // ---- step 5: views --------------------------------------------------------------------------------------------

    private static void CreateViews(string provider, string path, string password, ModelPackSchema schema)
    {
        if (schema.Views.Count == 0)
        {
            return;
        }

        object? catalogObject = null;
        object? connectionObject = null;
        try
        {
            dynamic catalog = OpenCatalog(provider, path, password);
            catalogObject = catalog;
            connectionObject = catalog.ActiveConnection;
            foreach (var view in OrderViews(schema.Views))
            {
                dynamic command = CreateCom("ADODB.Command");
                try
                {
                    command.CommandText = view.Command;
                    catalog.Views.Append(view.Name, command);
                }
                catch (Exception ex) when (ex is COMException or RuntimeBinderException)
                {
                    throw new InvalidDataException($"Views.Append {view.Name}: {Mask(ex.Message, password)}", ex);
                }
                finally
                {
                    Release((object?)command);
                }
            }
        }
        finally
        {
            CloseCatalog(connectionObject, catalogObject);
        }
    }

    // ---- helpers --------------------------------------------------------------------------------------------------

    // [WARNINGS AND CONSEQUENCES]
    // ADOX attributes (adColFixed 1, adColNullable 2) do not always match the column properties: in all empty VisiLogic
    // projects BIT has the property Nullable = True without adColNullable, and BINARY(n) the property Fixed Length = True
    // without adColFixed. These flags cause a multiple-step OLE DB operation error at Tables.Append; the properties are
    // corrected later by ALTER COLUMN and the reconciliation in SetColumnProperties.
    internal static int AttributesOf(ModelPackColumn column) =>
        (column.FixedLength && column.Type != 204 ? 1 : 0) | (column.Nullable && column.Type != 11 ? 2 : 0);

    private static bool ReadBool(object? value) => value is bool flag && flag;

    private static string BuildConnectionString(string provider, string path, string password, bool forCreate)
    {
        var builder = new OleDbConnectionStringBuilder
        {
            Provider = provider,
            DataSource = path,
        };
        if (forCreate)
        {
            builder["Jet OLEDB:Engine Type"] = EngineType;
            builder["Locale Identifier"] = LocaleIdentifier;
            builder["Jet OLEDB:Encrypt Database"] = false;
        }

        builder["Jet OLEDB:Database Password"] = password;
        return builder.ConnectionString;
    }

    private static dynamic OpenCatalog(string provider, string path, string password)
    {
        dynamic catalog = CreateCom("ADOX.Catalog");
        try
        {
            catalog.ActiveConnection = BuildConnectionString(provider, path, password, forCreate: false);
        }
        catch
        {
            Release((object?)catalog);
            throw;
        }

        return catalog;
    }

    private static dynamic CreateCom(string progId)
    {
        var type = Type.GetTypeFromProgID(progId)
            ?? throw new PlatformNotSupportedException(Msg.Format(ProjectText.Scaffold_ComClassNotRegistered, progId));
        return Activator.CreateInstance(type)!;
    }

    private static void CloseCatalog(object? connection, object? catalog)
    {
        if (connection is not null)
        {
            try
            {
                ((dynamic)connection).Close();
            }
            catch (Exception ex) when (ex is COMException or RuntimeBinderException)
            {
                // [ERROR HANDLING AND EDGE CASES]
                // The connection may already have been closed; the COM objects are released below anyway.
            }
        }

        Release(connection);
        Release(catalog);
        CollectCom();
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
                // The object has already been released; the repeated release is safe to skip.
            }
        }
    }

    private static void CollectCom()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    // [WARNINGS AND CONSEQUENCES]
    // COM messages could contain fragments of the connection string; the password is removed from them before they are printed.
    private static string Mask(string message, string password) =>
        string.IsNullOrEmpty(password) ? message : message.Replace(password, "***", StringComparison.Ordinal);

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static void ValidateNames(ModelPack pack)
    {
        foreach (var table in pack.Schema.Tables)
        {
            _ = ModelPackValues.Bracket(table.Name);
            foreach (var column in table.Columns)
            {
                _ = ModelPackValues.Bracket(column.Name);
            }
        }

        foreach (var data in pack.Data.Tables)
        {
            _ = ModelPackValues.Bracket(data.Name);
            foreach (var name in data.Columns)
            {
                _ = ModelPackValues.Bracket(name);
            }
        }
    }
}
