using System.Data;
using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Projects;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Odczyt (tylko SELECT) struktury bazy Jet projektu VisiLogic do <see cref="InspectionSnapshot"/>.</summary>
public static class InspectionReader
{
    private const string ExportPrefix = "expimp_";
    private const string FunctionsTable = "LdrFunctions";

    // Kolumny elementu HMI czytane dla --display; brakujące w schemacie (profil) są pomijane w SELECT, a pola zostają null.
    private static readonly string[] HmiElementDetailColumns =
    [
        "Type", "VarType", "Xs", "Ys", "Dx", "Dy", "OrderIndex", "Flat3D", "GUID", "FontNumber", "ColorFore", "ColorBack",
        "ColorForeTouch", "ColorBackTouch", "Text", "Binary", "VarOprndType", "VarOprndAddr", "VarKeyPadEntry", "TouchOprndAddr", "VisibleOpAddr",
    ];

    // Dla xref wystarczy typ elementu i znacznik wpisu z klawiatury (bez bloba Binary).
    private static readonly string[] HmiElementRefColumns = ["Type", "VarKeyPadEntry"];

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Operandy kolumn, których nie odzwierciedla HMI_Operands. Brak osobnej kolumny typu (TypeColumn null) oznacza typ stały FixedType.
    private sealed record RefSpec(string Table, string Role, string IdColumn, string? PageColumn, string? TypeColumn, string AddressColumn, int FixedType, string Access);

    private static readonly RefSpec[] RefSpecs =
    [
        new("HMI_Elements", "enabled", "ID", "DisplayID", null, "EnabledOpAddr", OperandTypeCodes.Mb, "read"),
        new("HMI_Elements", "highlight", "ID", "DisplayID", null, "HighlightOpAddr", OperandTypeCodes.Mb, "read"),
        new("HMI_Elements", "keypadSuccess", "ID", "DisplayID", null, "KeypadSuccessOpAddr", OperandTypeCodes.Mb, "write"),
        new("HMI_Elements", "keypadActive", "ID", "DisplayID", null, "KeypadActiveOpAddr", OperandTypeCodes.Mb, "write"),
        new("HMI_Elements", "textStorage", "ID", "DisplayID", "StrStorageOprndType", "StrStorageOprndAddr", 0, "write"),
        new("Pages", "isDisplayed", "Id", "Id", "IsDisplayedOpType", "IsDisplayedOpAddress", 0, "write"),
        new("HMIJumps", "jump", "PageNum", "PageNum", "JumpOpType", "JumpOpAddress", 0, "read"),
        new("HMIJumps", "jumpDisplay", "PageNum", "PageNum", "DispOpType", "DispOpAddress", 0, "read"),
        new("Trends", "eraseHistory", "TrendID", null, null, "EraseHistoryOpAddress", OperandTypeCodes.Mb, "write"),
        new("Trends", "description", "TrendID", null, "DescriptionOperandType", "DescriptionOperandAddress", 0, "read"),
        new("Curves", "curveLink", "CurveID", null, null, "CurveLinkOpAddess", OperandTypeCodes.Mi, "read"),
        new("Curves", "storage", "CurveID", null, "StorageOprndType", "StorageOprndAddress", 0, "read"),
    ];

    /// <param name="includeLadder">Czy dodatkowo wczytać szczeble, elementy i powiązania z geometrią (sekcja <c>ladder</c>).</param>
    /// <param name="options">Opcjonalne droższe odczyty (szczegóły ekranów, operandy kolumn HMI dla xref).</param>
    public static InspectionSnapshot Read(
        VisiLogicDatabaseOptions database,
        string udbPath,
        VisiLogicFileKind kind,
        bool includeLadder = false,
        InspectionReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(udbPath);

        using var connection = OpenWithPasswordFallback(database, udbPath, kind != VisiLogicFileKind.Displays);
        var missing = new List<string>();
        var errors = new List<string>();

        var tables = ReadTables(connection, errors);
        var names = new HashSet<string>(tables.Select(t => t.Name), StringComparer.OrdinalIgnoreCase);

        // [OSTRZEŻENIA I KONSEKWENCJE]
        // Eksport podprogramu (.vlx) przechowuje tabele drabinki z prefiksem expimp_; tabele HMI/HW/Trends nie mają prefiksu.
        var p = names.Contains(ExportPrefix + FunctionsTable) ? ExportPrefix : string.Empty;

        var ctx = new Context(connection, names, missing, errors);
        var hwElements = ReadHwElements(ctx);
        var hwOperands = ReadHwOperands(ctx);
        var functions = ctx.Section(p + "LdrFunctions", $"SELECT FuncID, FuncName FROM {p}LdrFunctions ORDER BY FuncID",
            r => new FunctionRow(ToInt(r[0]), ToText(r[1]) ?? string.Empty));
        var strips = ctx.Section(p + "LdrStrips", $"SELECT StripID, FuncID, IsReturnStrip FROM {p}LdrStrips",
            r => new StripRow(ToInt(r[0]), ToInt(r[1]), ToBool(r[2])));
        var elements = ctx.Section(p + "LdrElements", $"SELECT ElmntID, StripID FROM {p}LdrElements",
            r => new ElementRow(ToInt(r[0]), ToInt(r[1])));
        var elementOperands = ctx.Section(p + "LdrElmsOprs", $"SELECT ElmntID, Elmnt_Oprnd_Type, Elmnt_Oprnd_Adrs FROM {p}LdrElmsOprs",
            r => new ElementOperandRow(ToInt(r[0]), ToInt(r[1]), ToInt(r[2])));
        var operands = ReadOperands(ctx, p + "LdrOperands");
        var detailed = options?.DisplayDetails == true;
        var withRefs = options?.OperandRefs == true;
        var profile = detailed || withRefs ? ProjectSchemaProfile.Read(connection) : null;

        var pages = detailed && profile is not null && profile.HasColumn("Pages", "GUID")
            ? ctx.Section("Pages", "SELECT Id, Description, [GUID] FROM Pages ORDER BY Id",
                r => new PageRow(ToInt(r[0]), ToText(r[1])) { Guid = ToNullableInt(r[2]) })
            : ctx.Section("Pages", "SELECT Id, Description FROM Pages ORDER BY Id",
                r => new PageRow(ToInt(r[0]), ToText(r[1])));
        var hmiElements = profile is not null
            ? ReadHmiElements(ctx, profile, detailed)
            : ctx.Section("HMI_Elements", "SELECT ID, DisplayID FROM HMI_Elements",
                r => new HmiElementRow(ToInt(r[0]), ToInt(r[1])));
        var hmiOperands = ctx.Section("HMI_Operands", "SELECT ElementID, OprndType, OprndAddr, OprndPurpose FROM HMI_Operands",
            r => new HmiOperandRow(ToInt(r[0]), ToInt(r[1]), ToInt(r[2]), ToInt(r[3])));
        var jumps = ctx.Section("HMIJumps", "SELECT PageNum FROM HMIJumps",
            r => new HmiJumpRow(ToInt(r[0])));
        var trends = ctx.Section("Trends", "SELECT TrendID, [Name], SamplingInterval, HistoryPoints FROM Trends",
            r => new TrendRow(ToInt(r[0]), ToText(r[1]), ToInt(r[2]), ToInt(r[3])));
        var curves = ctx.Section("Curves", "SELECT CurveID FROM Curves",
            r => new CurveRow(ToInt(r[0])));

        var ladderFunctions = new List<LadderFunctionRow>();
        var ladderStrips = new List<LadderStripRow>();
        var ladderElements = new List<LadderElementRow>();
        var ladderBindings = new List<LadderBindingRow>();
        if (includeLadder)
        {
            ladderFunctions = ReadLadderFunctions(ctx, p + FunctionsTable);
            ladderStrips = ctx.Section(
                p + "LdrStrips",
                $"SELECT StripID, FuncID, SeqNum, IsReturnStrip, [Comment], LblName, Height FROM {p}LdrStrips ORDER BY FuncID, SeqNum",
                r => new LadderStripRow(ToInt(r[0]), ToInt(r[1]), ToInt(r[2]), ToBool(r[3]), ToText(r[4]), ToText(r[5]), ToInt(r[6])));
            ladderElements = ctx.Section(
                p + "LdrElements",
                $"SELECT ElmntID, StripID, ElmntType, Xs, Ys, Dx, Dy, LineFlowDirection FROM {p}LdrElements ORDER BY StripID, ElmntID",
                r => new LadderElementRow(ToInt(r[0]), ToInt(r[1]), ToInt(r[2]), ToInt(r[3]), ToInt(r[4]), ToInt(r[5]), ToInt(r[6]), ToInt(r[7])));
            ladderBindings = ctx.Section(
                p + "LdrElmsOprs",
                $"SELECT ElmntID, Elmnt_Oprnd_Type, Elmnt_Oprnd_Adrs, OprndInIdx, OprndOutIdx FROM {p}LdrElmsOprs ORDER BY ElmntID, OprndInIdx, OprndOutIdx",
                r => new LadderBindingRow(ToInt(r[0]), ToInt(r[1]), ToInt(r[2]), ToInt(r[3]), ToInt(r[4])));
        }

        var operandRefs = withRefs && profile is not null ? ReadOperandRefs(ctx, profile) : [];

        return new InspectionSnapshot
        {
            OperandRefs = operandRefs,
            LadderFunctions = ladderFunctions,
            LadderStrips = ladderStrips,
            LadderElements = ladderElements,
            LadderBindings = ladderBindings,
            Tables = tables,
            HwElements = hwElements,
            HwOperands = hwOperands,
            Functions = functions,
            Strips = strips,
            Elements = elements,
            ElementOperands = elementOperands,
            Operands = operands,
            Pages = pages,
            HmiElements = hmiElements,
            HmiOperands = hmiOperands,
            HmiJumps = jumps,
            Trends = trends,
            Curves = curves,
            MissingTables = missing,
            ReadErrors = errors,
        };
    }

    // [ARCHITEKTURA I ADR]
    // SELECT budowany z kolumn, które istnieją w schemacie (profil z tego samego połączenia); nazwy kolumn pochodzą ze stałych list,
    // nigdy z danych wejściowych. Brakujące kolumny dają pola null, więc rodziny schematu bez np. OrderIndex czytają się bez błędu.
    private static List<HmiElementRow> ReadHmiElements(Context ctx, ProjectSchemaProfile profile, bool detailed)
    {
        const string table = "HMI_Elements";
        var columns = (detailed ? HmiElementDetailColumns : HmiElementRefColumns)
            .Where(c => profile.HasColumn(table, c))
            .ToList();
        var sql = "SELECT [ID], [DisplayID]" + string.Concat(columns.Select(c => $", [{c}]")) + " FROM HMI_Elements";
        return ctx.Section(table, sql, r =>
        {
            int? Int(string name) => IndexOf(columns, name) is var i and >= 0 ? ToNullableInt(r[2 + i]) : null;
            string? Str(string name) => IndexOf(columns, name) is var i and >= 0 ? ToText(r[2 + i]) : null;
            byte[]? Bytes(string name) => IndexOf(columns, name) is var i and >= 0 ? r[2 + i] as byte[] : null;
            return new HmiElementRow(ToInt(r[0]), ToInt(r[1]))
            {
                Type = Int("Type"),
                VarType = Int("VarType"),
                Xs = Int("Xs"),
                Ys = Int("Ys"),
                Dx = Int("Dx"),
                Dy = Int("Dy"),
                OrderIndex = Int("OrderIndex"),
                Flat3D = Int("Flat3D"),
                Guid = Int("GUID"),
                FontNumber = Int("FontNumber"),
                ColorFore = Int("ColorFore"),
                ColorBack = Int("ColorBack"),
                ColorForeTouch = Int("ColorForeTouch"),
                ColorBackTouch = Int("ColorBackTouch"),
                Text = Str("Text"),
                Binary = Bytes("Binary"),
                VarOprndType = Int("VarOprndType"),
                VarOprndAddr = Int("VarOprndAddr"),
                VarKeyPadEntry = Int("VarKeyPadEntry"),
                TouchOprndAddr = Int("TouchOprndAddr"),
                VisibleOpAddr = Int("VisibleOpAddr"),
            };
        });
    }

    private static int IndexOf(List<string> columns, string name) =>
        columns.FindIndex(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase));

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Wartość -1 (albo 0 przy typie 0) oznacza brak operandu i nie jest użyciem. Tabela lub kolumna spoza schematu jest pomijana
    // bez błędu, bo rodziny schematu różnią się zestawem kolumn.
    private static List<OperandRefRow> ReadOperandRefs(Context ctx, ProjectSchemaProfile profile)
    {
        var result = new List<OperandRefRow>();
        foreach (var spec in RefSpecs)
        {
            var columns = new List<string> { spec.IdColumn, spec.AddressColumn };
            if (spec.PageColumn is not null)
            {
                columns.Add(spec.PageColumn);
            }

            if (spec.TypeColumn is not null)
            {
                columns.Add(spec.TypeColumn);
            }

            if (!ctx.Exists(spec.Table) || !columns.All(c => profile.HasColumn(spec.Table, c)))
            {
                continue;
            }

            var sql = "SELECT " + string.Join(", ", columns.Select(c => $"[{c}]")) + $" FROM [{spec.Table}]";
            var hasPage = spec.PageColumn is not null;
            var typeIndex = spec.TypeColumn is null ? -1 : (hasPage ? 3 : 2);
            var rows = ctx.Section(spec.Table, sql, r => (
                Id: ToInt(r[0]),
                Address: ToInt(r[1]),
                Page: hasPage ? ToInt(r[2]) : (int?)null,
                Type: typeIndex >= 0 ? ToInt(r[typeIndex]) : spec.FixedType));
            foreach (var row in rows)
            {
                if (row.Address == -1 || (spec.TypeColumn is not null && OperandFormat.IsNone(row.Type, row.Address)))
                {
                    continue;
                }

                result.Add(new OperandRefRow(spec.Table, spec.Role, row.Id, row.Page, row.Type, row.Address, spec.Access));
            }
        }

        return result;
    }

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // .vld nie ma hasła, a .vlp/.vlx je mają; przy błędzie otwarcia próbujemy raz odwrotnie, a gdy i to zawiedzie, zgłaszamy pierwotny wyjątek.
    private static OleDbConnection OpenWithPasswordFallback(VisiLogicDatabaseOptions database, string udbPath, bool usePassword)
    {
        OleDbException? first = null;
        try
        {
            return database.OpenConnection(udbPath, readOnly: true, usePassword);
        }
        catch (OleDbException ex)
        {
            first = ex;
        }

        try
        {
            return database.OpenConnection(udbPath, readOnly: true, !usePassword);
        }
        catch (OleDbException)
        {
            throw first!;
        }
    }

    // [ARCHITEKTURA I ADR]
    // Lista tabel z OleDbSchemaGuid.Tables (typ TABLE), bez MSysObjects (Jet nie daje do niego uprawnień odczytu).
    private static List<DatabaseTableInfo> ReadTables(OleDbConnection connection, List<string> errors)
    {
        var result = new List<DatabaseTableInfo>();
        using var schema = connection.GetOleDbSchemaTable(OleDbSchemaGuid.Tables, new object?[] { null, null, null, "TABLE" });
        if (schema is null)
        {
            return result;
        }

        foreach (DataRow row in schema.Rows)
        {
            var name = Convert.ToString(row["TABLE_NAME"], CultureInfo.InvariantCulture);
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            var rows = 0;
            try
            {
                using var command = new OleDbCommand($"SELECT COUNT(*) FROM [{name.Replace("]", "]]", StringComparison.Ordinal)}]", connection);
                rows = ToInt(command.ExecuteScalar());
            }
            catch (Exception ex) when (IsReadFailure(ex))
            {
                errors.Add($"Tabela {name}: {ex.Message}");
            }

            result.Add(new DatabaseTableInfo(name, rows));
        }

        return result;
    }

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Eksport .vlx może nie mieć kolumny FunctionType: wtedy typ = 0, a lista funkcji nadal jest czytana.
    private static List<LadderFunctionRow> ReadLadderFunctions(Context ctx, string table)
    {
        if (!ctx.Exists(table))
        {
            return [];
        }

        try
        {
            return ctx.Query(
                $"SELECT FuncID, FuncName, FunctionType FROM {table} ORDER BY FuncID",
                r => new LadderFunctionRow(ToInt(r[0]), ToText(r[1]) ?? string.Empty, ToInt(r[2])));
        }
        catch (OleDbException)
        {
            // Brak kolumny FunctionType: wersja podstawowa poniżej.
        }

        try
        {
            return ctx.Query(
                $"SELECT FuncID, FuncName FROM {table} ORDER BY FuncID",
                r => new LadderFunctionRow(ToInt(r[0]), ToText(r[1]) ?? string.Empty, 0));
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            ctx.Errors.Add($"Tabela {table}: {ex.Message}");
            return [];
        }
    }

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Starsze schematy (np. rodzina Legacy) mogą nie mieć kolumn PNP i ElementID: przy błędzie Jet czytamy wersję podstawową,
    // a nowe pola snapshotu zostają null. Brak tabeli trafia do MissingTables tak jak dotąd.
    private static List<HwElementRow> ReadHwElements(Context ctx)
    {
        const string table = "HW_Elements";
        if (!ctx.Exists(table))
        {
            ctx.Missing.Add(table);
            return [];
        }

        try
        {
            return ctx.Query(
                "SELECT GeneralType, ElementModel, RailIndex, ElementPosition, ElementID, InputsPNPStatus, OutputsPNPstatus FROM HW_Elements ORDER BY ElementID",
                r => new HwElementRow(ToInt(r[0]), ToText(r[1]) ?? string.Empty, ToInt(r[2]), ToInt(r[3]))
                {
                    ElementId = ToInt(r[4]),
                    InputsPnp = ToText(r[5]),
                    OutputsPnp = ToText(r[6]),
                });
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            // Brak kolumn rozszerzonych: wersja podstawowa poniżej.
        }

        return ctx.Section(
            table,
            "SELECT GeneralType, ElementModel, RailIndex, ElementPosition FROM HW_Elements",
            r => new HwElementRow(ToInt(r[0]), ToText(r[1]) ?? string.Empty, ToInt(r[2]), ToInt(r[3])));
    }

    private static List<HwOperandRow> ReadHwOperands(Context ctx)
    {
        const string table = "HW_Elements_Operands";
        if (!ctx.Exists(table))
        {
            ctx.Missing.Add(table);
            return [];
        }

        try
        {
            return ctx.Query(
                "SELECT HW_Elmnt_Oprnd_Type, HW_Elmnt_Oprnd_Adrs, ElementID, IOID, IOGeneralType, IOType, IOgeneralIndex, OperandIndex, HW_Elmnt_Oprnd_NetworkId, FilterType, Units " +
                "FROM HW_Elements_Operands ORDER BY ElementID, IOID, OperandIndex, HW_Elmnt_Oprnd_Adrs",
                r => new HwOperandRow(ToInt(r[0]), ToInt(r[1]))
                {
                    ElementId = ToInt(r[2]),
                    IoId = ToInt(r[3]),
                    IoGeneralType = ToInt(r[4]),
                    IoType = ToInt(r[5]),
                    IoGeneralIndex = ToInt(r[6]),
                    OperandIndex = ToInt(r[7]),
                    NetworkId = ToInt(r[8]),
                    FilterType = ToInt(r[9]),
                    Units = ToInt(r[10]),
                });
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            // Brak kolumn rozszerzonych: wersja podstawowa poniżej.
        }

        return ctx.Section(
            table,
            "SELECT HW_Elmnt_Oprnd_Type, HW_Elmnt_Oprnd_Adrs FROM HW_Elements_Operands",
            r => new HwOperandRow(ToInt(r[0]), ToInt(r[1])));
    }

    // Kolumny power-up bywają nieobecne w starszych schematach: wtedy wersja z 3 kolumnami.
    private static List<OperandRow> ReadOperands(Context ctx, string table)
    {
        if (!ctx.Exists(table))
        {
            ctx.Missing.Add(table);
            return [];
        }

        try
        {
            return ctx.Query(
                $"SELECT OprndType, OprndAddress, OprndDescription, OprndPowerUp, OprndEnablePowerUp FROM {table}",
                r => new OperandRow(ToInt(r[0]), ToInt(r[1]), ToText(r[2]), ToText(r[3]), ToBool(r[4])));
        }
        catch (OleDbException)
        {
            // Brak kolumn power-up: próbujemy wersji podstawowej poniżej.
        }

        try
        {
            return ctx.Query(
                $"SELECT OprndType, OprndAddress, OprndDescription FROM {table}",
                r => new OperandRow(ToInt(r[0]), ToInt(r[1]), ToText(r[2]), null, false));
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            ctx.Errors.Add($"Tabela {table}: {ex.Message}");
            return [];
        }
    }

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Schemat zależy od wersji VisiLogic: błąd Jet albo nieoczekiwany typ wartości w kolumnie psuje tylko jedną sekcję (INS004),
    // a nie całe polecenie.
    private static bool IsReadFailure(Exception ex) =>
        ex is OleDbException or FormatException or InvalidCastException or OverflowException;

    private static int ToInt(object? value) =>
        value is null or DBNull ? 0 : Convert.ToInt32(value, CultureInfo.InvariantCulture);

    private static int? ToNullableInt(object? value) =>
        value is null or DBNull ? null : Convert.ToInt32(value, CultureInfo.InvariantCulture);

    private static string? ToText(object? value) =>
        value is null or DBNull ? null : Convert.ToString(value, CultureInfo.InvariantCulture);

    // Jet zwraca pole Yes/No jako bool, a część schematów jako liczbę (-1/0).
    private static bool ToBool(object? value) => value switch
    {
        null or DBNull => false,
        bool flag => flag,
        _ => Convert.ToDouble(value, CultureInfo.InvariantCulture) != 0,
    };

    private sealed class Context(OleDbConnection connection, HashSet<string> names, List<string> missing, List<string> errors)
    {
        public List<string> Missing { get; } = missing;

        public List<string> Errors { get; } = errors;

        public bool Exists(string table) => names.Contains(table);

        public List<T> Query<T>(string sql, Func<OleDbDataReader, T> map)
        {
            var list = new List<T>();
            using var command = new OleDbCommand(sql, connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                list.Add(map(reader));
            }

            return list;
        }

        /// <summary>Sekcja: brak tabeli → <see cref="Missing"/>, błąd Jet → <see cref="Errors"/>, w obu przypadkach pusta lista.</summary>
        public List<T> Section<T>(string table, string sql, Func<OleDbDataReader, T> map)
        {
            if (!Exists(table))
            {
                Missing.Add(table);
                return [];
            }

            try
            {
                return Query(sql, map);
            }
            catch (Exception ex) when (IsReadFailure(ex))
            {
                Errors.Add($"Tabela {table}: {ex.Message}");
                return [];
            }
        }
    }
}
