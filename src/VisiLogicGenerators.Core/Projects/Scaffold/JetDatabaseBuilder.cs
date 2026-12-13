using System.Data.OleDb;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.CSharp.RuntimeBinder;
using VisiLogicGenerators.Core.Database;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>Wynik budowy bazy: ścieżka pliku <c>.udb</c> i ostrzeżenia (np. brak DAO przy relacjach bez wymuszania).</summary>
public sealed record JetBuildResult(string DatabasePath, IReadOnlyList<string> Warnings);

/// <summary>Buduje od zera bazę Jet 4.0 projektu VisiLogic na podstawie paczki modelu (ADOX, OleDb, DAO przez COM; proces x86).</summary>
public static class JetDatabaseBuilder
{
    private const int EngineType = 5;
    private const int LocaleIdentifier = 1033;
    private const string DaoProgId = "DAO.DBEngine.36";
    private const int DaoDontEnforce = 2;

    // [ARCHITEKTURA I ADR]
    // Kolejność kroków wynika z ograniczeń Jet i ADOX:
    // 1) tabele, kolumny, poprawki ALTER COLUMN (WITH COMP, NOT NULL, BIT), właściwości kolumn, indeksy;
    // 2) dane parametryzowanym INSERT przez OleDb (AutoNumber z jawnymi wartościami), po zamknięciu ADOX;
    // 3) Seed AutoNumber (po danych), klucze obce z indeksem (ADOX);
    // 4) relacje bez wymuszania przez DAO (ADOX zamknięty), bo ADOX i Jet SQL zawsze tworzą relację wymuszaną;
    // 5) widoki w kolejności zależności.
    /// <summary>Tworzy bazę w <paramref name="databasePath"/> (istniejący plik jest zastępowany).</summary>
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
            throw new InvalidDataException("Budowa bazy Jet z paczki modelu nie powiodła się: " + Mask(ex.Message, password), ex);
        }
        catch (OleDbException ex)
        {
            throw new InvalidDataException("Zapis danych do bazy Jet z paczki modelu nie powiódł się: " + Mask(ex.Message, password), ex);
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

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Baza utworzona przez ADOX Catalog.Create jest otwarta w trybie wyłączności, a Jet zwalnia ją dopiero po zwolnieniu
    // wszystkich obiektów COM katalogu (finalizatory). Pierwsze otwarcie przez OleDb bywa więc odrzucane komunikatem
    // o bazie otwartej w trybie wyłączności (zaobserwowane sporadycznie przy imporcie modelu). Ponawiamy otwarcie
    // z narastającym odstępem; trwały błąd po ostatniej próbie przechodzi dalej bez zmian.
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

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Sortowanie topologiczne (Kahn) po nazwach widoków występujących w tekście polecenia innego widoku (jako całe słowo,
    // bez rozróżniania wielkości liter). W każdej rundzie wybierany jest pierwszy widok z listy, którego zależności są już
    // utworzone, więc przy braku zależności zachowana jest kolejność wejściowa. Cykl to błąd paczki.
    /// <summary>Porządkuje widoki tak, by każdy był utworzony po widokach, do których się odwołuje.</summary>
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
                throw new InvalidDataException("Widoki w paczce modelu zależą od siebie cyklicznie: " + string.Join(", ", remaining.Select(v => v.Name)));
            }

            ordered.Add(next);
            remaining.Remove(next);
            created.Add(next.Name);
        }

        return ordered;
    }

    private static bool References(string command, string viewName) =>
        Regex.IsMatch(command ?? string.Empty, @"(?<!\w)" + Regex.Escape(viewName) + @"(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // ---- krok 1: struktura ----------------------------------------------------------------------------------------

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

                    // [OSTRZEŻENIA I KONSEKWENCJE]
                    // Dla AutoNumber ustawienie Attributes psuje Append (Jet nadaje je sam); przed Tables.Append ustawiamy tylko
                    // Autoincrement. Default, Zero Length i Compressed ustawiane wcześniej też psują Append, więc idą później.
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

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // ADOX nie pozwala ustawić Compressed UNICODE Strings (ani przed, ani po Append), a kolumny tekstowe powstają ze
    // skompresowanym Unicode. BINARY(n) daje Fixed Length i brak Zero Length, a BIT daje Nullable dla bool: wszystko
    // koryguje Jet SQL ALTER COLUMN zgodnie z paczką.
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
                    throw new InvalidDataException($"Właściwość kolumny {table.Name}.{column.Name}: {Mask(ex.Message, password)}", ex);
                }
                finally
                {
                    Release((object?)adoxColumn);
                }
            }

            Release((object?)adoxTable);
        }
    }

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Domyślne wartości właściwości po utworzeniu przez ADOX bywają inne niż w paczce; nieudane uzgodnienie jest ostrzeżeniem,
    // a rozbieżność wychwyci samosprawdzenie importu.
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
            warnings.Add($"{table}.{column}: nie ustawiono właściwości '{name}' na {wanted}: {Mask(ex.Message, password)}");
        }
    }

    private static void CreateIndexes(dynamic catalog, ModelPackSchema schema, string password)
    {
        foreach (var table in schema.Tables)
        {
            // [INTENCJA I POWÓD DZIAŁANIA]
            // Indeksy o nazwach kluczy obcych powstają przy Keys.Append, więc tu są pomijane (inaczej duplikat indeksu).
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

    // ---- krok 2: dane ---------------------------------------------------------------------------------------------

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

            // [OSTRZEŻENIA I KONSEKWENCJE]
            // Nazwy tabel i kolumn pochodzą z paczki i są walidowane (bez nawiasów kwadratowych); wartości trafiają wyłącznie
            // przez parametry.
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

    // [ARCHITEKTURA I ADR]
    // Mapowanie ADOX DataTypeEnum -> OleDbType: liczby i daty wprost, Currency/Numeric jako decimal, GUID, tekst
    // (Char/VarChar/WChar/VarWChar/memo) oraz binaria (Binary/VarBinary/LongVarBinary dla pola OLE).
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
        _ => throw new NotSupportedException($"Typ kolumny ADOX {adoxType} nie jest obsługiwany przy wstawianiu danych."),
    };

    // ---- krok 3: Seed i klucze obce -------------------------------------------------------------------------------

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
                        warnings.Add($"{table.Name}.{key.Name}: DAO ({DaoProgId}) niedostępne, relacja bez wymuszania powstała jako wymuszana (ADOX).");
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
            // [OSTRZEŻENIA I KONSEKWENCJE]
            // Właściwość Seed jest typu Long (VT_I4); wartość Int64 dałaby VARIANT VT_I8, którego Jet nie przyjmuje.
            dynamic seed = catalog.Tables.Item(table).Columns.Item(column.Name).Properties.Item("Seed");
            seed.Value = checked((int)column.Seed);
            return;
        }
        catch (Exception ex) when (ex is COMException or RuntimeBinderException)
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Część wersji Jet odrzuca zapis właściwości Seed; wtedy zostaje ALTER COLUMN COUNTER(seed, increment).
        }

        try
        {
            var sql = $"ALTER TABLE {ModelPackValues.Bracket(table)} ALTER COLUMN {ModelPackValues.Bracket(column.Name)} COUNTER({column.Seed}, {column.Increment})";
            connection.Execute(sql);
        }
        catch (Exception ex) when (ex is COMException or RuntimeBinderException)
        {
            warnings.Add($"{table}.{column.Name}: nie ustawiono Seed={column.Seed}: {Mask(ex.Message, password)}");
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

            warnings.Add($"{table}.{key.Name}: nie utworzono relacji: {Mask(ex.Message, password)}");
        }
        finally
        {
            Release((object?)adoxKey);
        }
    }

    // ---- krok 4: relacje bez wymuszania (DAO) ---------------------------------------------------------------------

    private static void CreateRelationsViaDao(string path, string password, List<(string Table, ModelPackKey Key)> relations)
    {
        var type = Type.GetTypeFromProgID(DaoProgId)
            ?? throw new PlatformNotSupportedException($"Klasa COM {DaoProgId} jest niedostępna.");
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
                    throw new InvalidDataException($"DAO relacja {table}.{key.Name}: {Mask(ex.Message, password)}", ex);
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
                    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
                    // Zamknięcie bazy DAO nie może zastąpić pierwotnego błędu.
                }

                Release((object?)daoDatabase);
            }

            Release((object?)engine);
            CollectCom();
        }
    }

    // ---- krok 5: widoki -------------------------------------------------------------------------------------------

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

    // ---- pomocnicze -----------------------------------------------------------------------------------------------

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Atrybuty ADOX (adColFixed 1, adColNullable 2) nie zawsze odpowiadają właściwościom kolumny: we wszystkich pustych
    // projektach VisiLogic BIT ma właściwość Nullable = True bez adColNullable, a BINARY(n) właściwość Fixed Length = True
    // bez adColFixed. Te flagi przy Tables.Append dają błąd wielokrokowej operacji OLE DB; właściwości koryguje
    // później ALTER COLUMN i uzgodnienie w SetColumnProperties.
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
            ?? throw new PlatformNotSupportedException($"Klasa COM {progId} nie jest zarejestrowana (wymagany Jet/ADO w procesie x86).");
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
                // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
                // Połączenie mogło już zostać zamknięte; zwolnienie obiektów COM i tak następuje poniżej.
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
                // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
                // Obiekt został już zwolniony; ponowne zwolnienie jest bezpieczne do pominięcia.
            }
        }
    }

    private static void CollectCom()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Komunikaty COM mogłyby zawierać fragmenty connection stringu; hasło jest z nich usuwane przed wypisaniem.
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
