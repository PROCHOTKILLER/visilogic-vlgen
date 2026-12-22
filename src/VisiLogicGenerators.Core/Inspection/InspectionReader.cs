using System.Data;
using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Reads (SELECT only) the structure of a VisiLogic project Jet database into an <see cref="InspectionSnapshot"/>.</summary>
public static class InspectionReader
{
    private const string ExportPrefix = "expimp_";
    private const string FunctionsTable = "LdrFunctions";

    // HMI element columns read for --display; those missing in the schema (profile) are skipped in SELECT and the fields stay null.
    private static readonly string[] HmiElementDetailColumns =
    [
        "Type", "VarType", "Xs", "Ys", "Dx", "Dy", "OrderIndex", "Flat3D", "GUID", "FontNumber", "ColorFore", "ColorBack",
        "ColorForeTouch", "ColorBackTouch", "Text", "Binary", "VarOprndType", "VarOprndAddr", "VarKeyPadEntry", "TouchOprndAddr", "VisibleOpAddr",
    ];

    // For xref the element type and the keypad entry flag are enough (without the Binary blob).
    private static readonly string[] HmiElementRefColumns = ["Type", "VarKeyPadEntry"];

    // [INTENT AND RATIONALE]
    // Column operands that HMI_Operands does not reflect. No separate type column (TypeColumn null) means the constant type FixedType.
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

    /// <param name="includeLadder">Whether to additionally load rungs, elements and bindings with geometry (<c>ladder</c> section).</param>
    /// <param name="options">Optional more expensive reads (screen details, HMI column operands for xref).</param>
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

        // [WARNINGS AND CONSEQUENCES]
        // A subroutine export (.vlx) stores the ladder tables with the expimp_ prefix; HMI/HW/Trends tables have no prefix.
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
        var dataTables = ReadDataTables(connection, ctx);

        return new InspectionSnapshot
        {
            DataTables = dataTables,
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

    // [ERROR HANDLING AND EDGE CASES]
    // A project without PLC_DB_Blocks has no Data Tables section; an unreadable block is reported like any other section (INS004).
    private static IReadOnlyList<PlcDbTable>? ReadDataTables(OleDbConnection connection, Context ctx)
    {
        const string table = "PLC_DB_Blocks";
        if (!ctx.Exists(table))
        {
            return null;
        }

        if (ProjectDataTableRows.TryParse(ProjectDataTableRows.Read(connection), out _, out var design, out var problem))
        {
            return design!.Tables;
        }

        ctx.Errors.Add(Msg.Format(CoreText.Inspection_TableError, table, problem ?? string.Empty));
        return null;
    }

    // [ARCHITECTURE AND ADR]
    // SELECT is built from the columns that exist in the schema (profile from the same connection); column names come from constant lists,
    // never from input data. Missing columns give null fields, so schema families without e.g. OrderIndex are read without an error.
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

    // [ERROR HANDLING AND EDGE CASES]
    // The value -1 (or 0 with type 0) means no operand and is not a use. A table or column outside the schema is skipped
    // without an error because schema families differ in their column sets.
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

    // [ERROR HANDLING AND EDGE CASES]
    // .vld has no password, while .vlp/.vlx do; on an open error we try once the other way round, and when that fails too, the original exception is thrown.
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

    // [ARCHITECTURE AND ADR]
    // Table list from OleDbSchemaGuid.Tables (type TABLE), without MSysObjects (Jet grants no read permission to it).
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
                errors.Add(Msg.Format(CoreText.Inspection_TableError, name, ex.Message));
            }

            result.Add(new DatabaseTableInfo(name, rows));
        }

        return result;
    }

    // [ERROR HANDLING AND EDGE CASES]
    // A .vlx export may lack the FunctionType column: then type = 0 and the function list is still read.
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
            // No FunctionType column: the basic version below.
        }

        try
        {
            return ctx.Query(
                $"SELECT FuncID, FuncName FROM {table} ORDER BY FuncID",
                r => new LadderFunctionRow(ToInt(r[0]), ToText(r[1]) ?? string.Empty, 0));
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            ctx.Errors.Add(Msg.Format(CoreText.Inspection_TableError, table, ex.Message));
            return [];
        }
    }

    // [ERROR HANDLING AND EDGE CASES]
    // Older schemas (e.g. the Legacy family) may lack the PNP and ElementID columns: on a Jet error the basic version is read,
    // and the new snapshot fields stay null. A missing table goes to MissingTables as before.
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
            // No extended columns: the basic version below.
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
            // No extended columns: the basic version below.
        }

        return ctx.Section(
            table,
            "SELECT HW_Elmnt_Oprnd_Type, HW_Elmnt_Oprnd_Adrs FROM HW_Elements_Operands",
            r => new HwOperandRow(ToInt(r[0]), ToInt(r[1])));
    }

    // Power-up columns are sometimes absent in older schemas: then the version with 3 columns.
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
            // No power-up columns: we try the basic version below.
        }

        try
        {
            return ctx.Query(
                $"SELECT OprndType, OprndAddress, OprndDescription FROM {table}",
                r => new OperandRow(ToInt(r[0]), ToInt(r[1]), ToText(r[2]), null, false));
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            ctx.Errors.Add(Msg.Format(CoreText.Inspection_TableError, table, ex.Message));
            return [];
        }
    }

    // [ERROR HANDLING AND EDGE CASES]
    // The schema depends on the VisiLogic version: a Jet error or an unexpected value type in a column breaks only one section (INS004),
    // not the whole command.
    private static bool IsReadFailure(Exception ex) =>
        ex is OleDbException or FormatException or InvalidCastException or OverflowException;

    private static int ToInt(object? value) =>
        value is null or DBNull ? 0 : Convert.ToInt32(value, CultureInfo.InvariantCulture);

    private static int? ToNullableInt(object? value) =>
        value is null or DBNull ? null : Convert.ToInt32(value, CultureInfo.InvariantCulture);

    private static string? ToText(object? value) =>
        value is null or DBNull ? null : Convert.ToString(value, CultureInfo.InvariantCulture);

    // Jet returns a Yes/No field as bool, and some schemas as a number (-1/0).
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

        /// <summary>Section: missing table → <see cref="Missing"/>, Jet error → <see cref="Errors"/>, an empty list in both cases.</summary>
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
                Errors.Add(Msg.Format(CoreText.Inspection_TableError, table, ex.Message));
                return [];
            }
        }
    }
}
