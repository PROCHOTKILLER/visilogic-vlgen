using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>A row of <c>PLC_DB_Blocks</c>.</summary>
internal sealed record PlcDbRow(int Key, byte[] Block, int Crc, byte[] Layout);

/// <summary>Reads the Data Tables rows (shared by the snapshot reader, the verifier and the inspection).</summary>
internal static class ProjectDataTableRows
{
    private const int RowCount = 4;

    public static List<PlcDbRow> Read(OleDbConnection connection) => ProjectDb.Query(
        connection,
        "SELECT [Key], DB_Block, DB_Block_CRC, DB_Block_Layout FROM PLC_DB_Blocks ORDER BY [Key]",
        r => new PlcDbRow(ProjectDb.ToInt(r[0]), r[1] as byte[] ?? [], ProjectDb.ToInt(r[2]), r[3] as byte[] ?? []),
        optional: true);

    /// <summary>The image and parsed definitions of the rows; false with a reason when they cannot be read.</summary>
    public static bool TryParse(IReadOnlyList<PlcDbRow> rows, out PlcDbImage? image, out PlcDbDesign? design, out string? problem)
    {
        ArgumentNullException.ThrowIfNull(rows);
        image = null;
        design = null;
        problem = null;
        if (rows.Count != RowCount || rows.Where((row, index) => row.Key != index + 1).Any())
        {
            problem = Msg.Format(CoreText.PlcDb_Rows, rows.Count);
            return false;
        }

        try
        {
            design = PlcDbBlock.Read(rows[0].Block);
        }
        catch (InvalidDataException ex)
        {
            problem = ex.Message;
            return false;
        }

        image = new PlcDbImage(rows[0].Block, rows[0].Crc, rows[0].Layout, rows[1].Block, rows[2].Block);
        return true;
    }
}

/// <summary>Shared read-only helpers for access to the Jet database of a project (snapshot reader and verifier).</summary>
internal static class ProjectDb
{
    // [ERROR HANDLING AND EDGE CASES]
    // The project database has the vendor password; when opening fails, we try once without a password (a copy from another source),
    // and when that fails too, we report the original exception.
    public static OleDbConnection OpenReadOnly(VisiLogicDatabaseOptions database, string path)
    {
        ArgumentNullException.ThrowIfNull(database);
        OleDbException? first = null;
        try
        {
            return database.OpenConnection(path, readOnly: true, usePassword: true);
        }
        catch (OleDbException ex)
        {
            first = ex;
        }

        try
        {
            return database.OpenConnection(path, readOnly: true, usePassword: false);
        }
        catch (OleDbException)
        {
            throw first!;
        }
    }

    public static int ToInt(object? value)
    {
        return value switch
        {
            null or DBNull => 0,
            bool flag => flag ? -1 : 0,
            _ => Convert.ToInt32(value, CultureInfo.InvariantCulture),
        };
    }

    public static decimal ToDecimal(object? value) =>
        value is null or DBNull ? 0m : Convert.ToDecimal(value, CultureInfo.InvariantCulture);

    public static string ToText(object? value) =>
        value is null or DBNull ? string.Empty : Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>Runs a SELECT and maps the rows; a provider error (e.g. a missing table) with <paramref name="optional"/> gives an empty list.</summary>
    public static List<T> Query<T>(OleDbConnection connection, string sql, Func<OleDbDataReader, T> map, bool optional = false)
    {
        var result = new List<T>();
        try
        {
            // [WARNINGS AND CONSEQUENCES]
            // The queries are constant texts of the callers; no input value is concatenated into SQL.
#pragma warning disable CA2100
            using var command = new OleDbCommand(sql, connection);
#pragma warning restore CA2100
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                result.Add(map(reader));
            }
        }
        catch (OleDbException) when (optional)
        {
            result.Clear();
        }

        return result;
    }

    /// <summary>Highest integer value of a <c>SELECT MAX(...)</c> query (no rows, or no table when optional = 0).</summary>
    public static int Max(OleDbConnection connection, string sql, bool optional = false) =>
        Query(connection, sql, r => ToInt(r[0]), optional).DefaultIfEmpty(0).Max();
}

/// <summary>Reads (SELECT only) the database of a .vlp project into a <see cref="ProjectSnapshot"/>.</summary>
public static class ProjectSnapshotReader
{
    /// <param name="includeLadder">Whether to load rungs, elements, bindings and edges (needed only by the <c>ladder</c> section of the manifest).</param>
    /// <param name="includeHmi">Whether to load HMI screen elements with property bags and operands (needed only by <c>displays.operations</c>).</param>
    public static ProjectSnapshot Read(VisiLogicDatabaseOptions database, string udbPath, bool includeLadder = true, bool includeHmi = false)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(udbPath);

        using var connection = ProjectDb.OpenReadOnly(database, udbPath);

        // [ARCHITECTURE AND ADR]
        // The schema profile is read first: the GUID queries (families V130 and legacy lack some of the columns)
        // and the feature restrictions checked by the planner (PRJ042) depend on it.
        var profile = ProjectSchemaProfile.Read(connection);

        var functions = ProjectDb.Query(
            connection,
            "SELECT FuncID, FuncName, FunctionType FROM LdrFunctions ORDER BY FuncID",
            r => new SnapshotFunction(ProjectDb.ToInt(r[0]), ProjectDb.ToText(r[1]), ProjectDb.ToInt(r[2])));

        var operandRows = ProjectDb.Query(
            connection,
            "SELECT OprndType, OprndAddress, OprndDescription, OprndPowerUp FROM LdrOperands",
            r => (Type: ProjectDb.ToInt(r[0]), Address: ProjectDb.ToInt(r[1]), Description: ProjectDb.ToText(r[2]), PowerUp: ProjectDb.ToDecimal(r[3])));

        // [INTENT AND RATIONALE]
        // The number of elements per page decides whether the empty startup screen of the template can be taken over (--template mode).
        var elementCounts = ProjectDb.Query(
            connection,
            "SELECT DisplayID, COUNT(*) FROM HMI_Elements GROUP BY DisplayID",
            r => (DisplayId: ProjectDb.ToInt(r[0]), Count: ProjectDb.ToInt(r[1])),
            optional: true)
            .ToDictionary(c => c.DisplayId, c => c.Count);

        // [ERROR HANDLING AND EDGE CASES]
        // The legacy family has no Pages.GUID column; the screen GUID is then 0, and the query does not name the missing column.
        var pages = ProjectDb.Query(
            connection,
            profile.HasPageGuids
                ? "SELECT Id, Description, [GUID], ModuleID FROM Pages ORDER BY Id"
                : "SELECT Id, Description, ModuleID FROM Pages ORDER BY Id",
            r => profile.HasPageGuids
                ? new SnapshotPage(ProjectDb.ToInt(r[0]), ProjectDb.ToText(r[1]), ProjectDb.ToInt(r[2]), ProjectDb.ToInt(r[3]))
                : new SnapshotPage(ProjectDb.ToInt(r[0]), ProjectDb.ToText(r[1]), 0, ProjectDb.ToInt(r[2])),
            optional: true)
            .Select(p => p with { ElementCount = elementCounts.GetValueOrDefault(p.Id) })
            .ToList();

        var trendRows = ProjectDb.Query(
            connection,
            "SELECT TrendID, [Name], HistoryPoints FROM Trends ORDER BY TrendID",
            r => (Id: ProjectDb.ToInt(r[0]), Name: ProjectDb.ToText(r[1]), History: ProjectDb.ToInt(r[2])),
            optional: true);

        // [ALGORITHM AND MATH]
        // Trend curves have CurveID = (TrendID - 1) * 8 + n, n = 1..8, so the trend of a curve is (CurveID - 1) / 8 + 1.
        var curveCounts = ProjectDb.Query(connection, "SELECT CurveID FROM Curves", r => ProjectDb.ToInt(r[0]), optional: true)
            .GroupBy(id => ((id - 1) / 8) + 1)
            .ToDictionary(g => g.Key, g => g.Count());

        var written = ProjectDb.Query(
            connection,
            "SELECT Elmnt_Oprnd_Type, Elmnt_Oprnd_Adrs FROM LdrElmsOprs WHERE OprndOutIdx > 0",
            r => (Type: ProjectDb.ToInt(r[0]), Address: ProjectDb.ToInt(r[1])));

        // [INTENT AND RATIONALE]
        // Hardware data (the hardware section of the manifest): HW elements and operands and the use of inputs/outputs (types 9 and 10)
        // in LAD and HMI. The queries are optional because not every schema has the HW_* tables; a missing table gives an empty list,
        // and the planner reports it only when the manifest has a hardware section.
        var hwElements = ProjectDb.Query(
            connection,
            "SELECT ElementID, GeneralType, ElementModel, RailIndex, ElementPosition FROM HW_Elements ORDER BY ElementID",
            r => new SnapshotHwElement(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToText(r[2]), ProjectDb.ToInt(r[3]), ProjectDb.ToInt(r[4])),
            optional: true);

        var hwOperands = ProjectDb.Query(
            connection,
            "SELECT ElementID, IOID, IOGeneralType, IOType, IOgeneralIndex, OperandIndex, HW_Elmnt_Oprnd_Type, HW_Elmnt_Oprnd_Adrs, " +
            "HW_Elmnt_Oprnd_NetworkId, FilterType, Units FROM HW_Elements_Operands ORDER BY ElementID, IOID, OperandIndex",
            r => new SnapshotHwOperand(
                ProjectDb.ToInt(r[0]),
                ProjectDb.ToInt(r[1]),
                ProjectDb.ToInt(r[2]),
                ProjectDb.ToInt(r[3]),
                ProjectDb.ToInt(r[4]),
                ProjectDb.ToInt(r[5]),
                ProjectDb.ToInt(r[6]),
                ProjectDb.ToInt(r[7]),
                ProjectDb.ToInt(r[8]),
                ProjectDb.ToInt(r[9]),
                ProjectDb.ToInt(r[10])),
            optional: true);

        var ioInLadder = ProjectDb.Query(
            connection,
            "SELECT Elmnt_Oprnd_Type, Elmnt_Oprnd_Adrs FROM LdrElmsOprs WHERE Elmnt_Oprnd_Type IN (9, 10)",
            r => (Type: ProjectDb.ToInt(r[0]), Address: ProjectDb.ToInt(r[1])),
            optional: true);

        var ioInHmi = ProjectDb.Query(
                connection,
                "SELECT OprndType, OprndAddr FROM HMI_Operands WHERE OprndType IN (9, 10)",
                r => (Type: ProjectDb.ToInt(r[0]), Address: ProjectDb.ToInt(r[1])),
                optional: true)
            .Concat(ProjectDb.Query(
                connection,
                "SELECT VarOprndType, VarOprndAddr FROM HMI_Elements WHERE VarOprndType IN (9, 10)",
                r => (Type: ProjectDb.ToInt(r[0]), Address: ProjectDb.ToInt(r[1])),
                optional: true))
            .ToList();

        // [WARNINGS AND CONSEQUENCES]
        // The value of ProjectTable 58 (signature) is not kept: only its length goes into the snapshot.
        var pt58Length = ProjectDb.Query(
            connection,
            "SELECT StringField FROM ProjectTable WHERE ID = 58",
            r => ProjectDb.ToText(r[0]).Length,
            optional: true).DefaultIfEmpty(0).First();

        // [ARCHITECTURE AND ADR]
        // The registry of object GUIDs is DownloadDLUs (contiguous 0..N-1 in projects saved by VisiLogic). The GUID of the HMI palette
        // (HMI_Palettes, 15 in empty V350) is a separate space: in K9 VisiLogic gave GUID 15 to subroutine code despite palette 15.
        // Counting the palette into MAX left a hole in the DLU (GUID 15) and warning PRJ117 in an empty template.
        // GUID queries run only for tables and columns present in the profile (families V130 and legacy have fewer of them).
        var maxGuid = new[]
        {
            profile.HasHmiElementGuids ? ProjectDb.Max(connection, "SELECT MAX([GUID]) FROM HMI_Elements", optional: true) : 0,
            profile.HasPageGuids ? ProjectDb.Max(connection, "SELECT MAX([GUID]) FROM Pages", optional: true) : 0,
            profile.HasDluRegistry ? ProjectDb.Max(connection, "SELECT MAX([GUID]) FROM DownloadDLUs", optional: true) : 0,
            profile.HasFunctionGuids ? ProjectDb.Max(connection, "SELECT MAX([GUID]) FROM LdrFunctions", optional: true) : 0,
            profile.HasFunctionGuids ? ProjectDb.Max(connection, "SELECT MAX(DataGuid) FROM LdrFunctions", optional: true) : 0,
        }.Max();

        var strips = includeLadder
            ? ProjectDb.Query(
                connection,
                "SELECT StripID, FuncID, SeqNum, IsReturnStrip, [Comment], LblName, Height FROM LdrStrips ORDER BY FuncID, SeqNum",
                r => new SnapshotStrip(
                    ProjectDb.ToInt(r[0]),
                    ProjectDb.ToInt(r[1]),
                    ProjectDb.ToInt(r[2]),
                    ProjectDb.ToInt(r[3]) != 0,
                    ProjectDb.ToText(r[4]),
                    ProjectDb.ToText(r[5]),
                    ProjectDb.ToInt(r[6])))
            : [];

        var elements = includeLadder
            ? ProjectDb.Query(
                connection,
                "SELECT ElmntID, StripID, ElmntType, Xs, Ys, Dx, Dy, LineFlowDirection FROM LdrElements ORDER BY StripID, ElmntID",
                r => new SnapshotElement(
                    ProjectDb.ToInt(r[0]),
                    ProjectDb.ToInt(r[1]),
                    ProjectDb.ToInt(r[2]),
                    ProjectDb.ToInt(r[3]),
                    ProjectDb.ToInt(r[4]),
                    ProjectDb.ToInt(r[5]),
                    ProjectDb.ToInt(r[6]),
                    ProjectDb.ToInt(r[7])))
            : [];

        var bindings = includeLadder
            ? ProjectDb.Query(
                connection,
                "SELECT ElmntID, Elmnt_Oprnd_Type, Elmnt_Oprnd_Adrs, OprndInIdx, OprndOutIdx FROM LdrElmsOprs ORDER BY ElmntID, OprndInIdx, OprndOutIdx",
                r => new SnapshotBinding(
                    ProjectDb.ToInt(r[0]),
                    ProjectDb.ToInt(r[1]),
                    ProjectDb.ToInt(r[2]),
                    ProjectDb.ToInt(r[3]),
                    ProjectDb.ToInt(r[4])))
            : [];

        var riseFalls = includeLadder
            ? ProjectDb.Query(
                connection,
                "SELECT RiseFallID, ElementID, StripID, [Index] FROM RiseFallTbl ORDER BY StripID, [Index]",
                r => new SnapshotRiseFall(
                    ProjectDb.ToInt(r[0]),
                    ProjectDb.ToInt(r[1]),
                    ProjectDb.ToInt(r[2]),
                    ProjectDb.ToInt(r[3])),
                optional: true)
            : [];

        // [ERROR HANDLING AND EDGE CASES]
        // HMI elements are read only when the schema has all the required columns; otherwise the lists stay empty,
        // and the planner reports PRJ042 based on the profile (a query for a missing column does not abort the snapshot read).
        var readHmi = includeHmi && ProjectHmiEditSchema.IsSupported(profile);
        var hmiElements = readHmi
            ? ProjectDb.Query(
                connection,
                "SELECT [ID], [DisplayID], [GUID], [Type], [VarType], [Xs], [Ys], [Dx], [Dy], [Text], [FontNumber], [ColorFore], [ColorBack], " +
                "[ColorForeTouch], [ColorBackTouch], [Flat3D], [TouchOprndAddr], [VisibleOpAddr], [VarOprndType], [VarOprndAddr], [Binary] " +
                "FROM HMI_Elements ORDER BY [DisplayID], [ID]",
                r => new SnapshotHmiElement(
                    ProjectDb.ToInt(r[0]),
                    ProjectDb.ToInt(r[1]),
                    ProjectDb.ToInt(r[2]),
                    ProjectDb.ToInt(r[3]),
                    ProjectDb.ToInt(r[4]),
                    ProjectDb.ToInt(r[5]),
                    ProjectDb.ToInt(r[6]),
                    ProjectDb.ToInt(r[7]),
                    ProjectDb.ToInt(r[8]),
                    ProjectDb.ToText(r[9]),
                    ProjectDb.ToInt(r[10]),
                    ProjectDb.ToInt(r[11]),
                    ProjectDb.ToInt(r[12]),
                    ProjectDb.ToInt(r[13]),
                    ProjectDb.ToInt(r[14]),
                    ProjectDb.ToInt(r[15]),
                    ProjectDb.ToInt(r[16]),
                    ProjectDb.ToInt(r[17]),
                    ProjectDb.ToInt(r[18]),
                    ProjectDb.ToInt(r[19]),
                    r[20] as byte[]))
            : [];

        var hmiOperands = readHmi
            ? ProjectDb.Query(
                connection,
                "SELECT ElementID, OprndType, OprndAddr, OprndPurpose FROM HMI_Operands ORDER BY ElementID, OprndPurpose",
                r => new SnapshotHmiOperand(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToInt(r[2]), ProjectDb.ToInt(r[3])))
            : [];

        var hasFreeDluSlot = readHmi
            && ProjectDb.Max(connection, "SELECT COUNT(*) FROM DownloadDLUs WHERE TopicType = -1 AND InUse = False", optional: true) > 0;

        // [ERROR HANDLING AND EDGE CASES]
        // Data Tables problems do not abort the read; the planner reports them only when the manifest adds tables.
        PlcDbImage? dataTables = null;
        var dataTablesProblem = CoreText.PlcDb_NoTable;
        if (profile.HasDataTables
            && !ProjectDataTableRows.TryParse(ProjectDataTableRows.Read(connection), out dataTables, out _, out var problem))
        {
            dataTablesProblem = problem;
        }

        var hmiFonts = ReadHmiFonts(connection, profile);

        return new ProjectSnapshot
        {
            HmiFonts = hmiFonts,
            DataTables = dataTables,
            DataTablesProblem = dataTables is null ? dataTablesProblem : null,
            HmiElements = hmiElements,
            HmiOperands = hmiOperands,
            HasFreeDluSlot = hasFreeDluSlot,
            Schema = profile,
            MaxStripId = ProjectDb.Max(connection, "SELECT MAX(StripID) FROM LdrStrips"),
            MaxElementId = ProjectDb.Max(connection, "SELECT MAX(ElmntID) FROM LdrElements"),
            MaxRiseFallId = ProjectDb.Max(connection, "SELECT MAX(RiseFallID) FROM RiseFallTbl", optional: true),
            MaxFuncId = functions.DefaultIfEmpty(new SnapshotFunction(0, string.Empty, 0)).Max(f => f.FuncId),
            MaxHmiElementId = ProjectDb.Max(connection, "SELECT MAX(ID) FROM HMI_Elements", optional: true),
            MaxPageId = pages.DefaultIfEmpty(new SnapshotPage(0, string.Empty, 0, 0)).Max(p => p.Id),
            MaxTrendId = trendRows.DefaultIfEmpty((Id: 0, Name: string.Empty, History: 0)).Max(t => t.Id),
            MaxGuid = maxGuid,
            Functions = functions,
            Operands = operandRows.Select(o => new SnapshotOperand(o.Type, o.Address, o.Description)).ToList(),
            Constants = operandRows.Where(o => o.Type == 37).Select(o => new SnapshotConstant(o.Address, o.PowerUp)).ToList(),
            Pages = pages,
            Trends = trendRows.Select(t => new SnapshotTrend(t.Id, t.Name, t.History, curveCounts.GetValueOrDefault(t.Id))).ToList(),
            Strips = strips,
            Elements = elements,
            Bindings = bindings,
            RiseFalls = riseFalls,
            WrittenOperands = new HashSet<(int Type, int Address)>(written.Select(w => (w.Type, w.Address))),
            HwElements = hwElements,
            HwOperands = hwOperands,
            IoUsedInLadder = new HashSet<(int Type, int Address)>(ioInLadder),
            IoUsedInHmi = new HashSet<(int Type, int Address)>(ioInHmi),
            Pt58Length = pt58Length,
        };
    }

    // [INTENT AND RATIONALE]
    // Monochrome panels use the fonts of the project; they are needed to check whether a text fits its element.
    private static Dictionary<int, byte[]> ReadHmiFonts(OleDbConnection connection, ProjectSchemaProfile profile)
    {
        var sql = profile.Family switch
        {
            ProjectSchemaFamily.Compact when profile.HasColumn("tblFonts", "FontCRC") && profile.HasColumn("tblFonts", "FontHeader")
                => "SELECT FontCRC, FontHeader FROM tblFonts",
            ProjectSchemaFamily.Legacy when profile.HasColumn("Fonts", "Id") && profile.HasColumn("Fonts", "FontBitmaps")
                => "SELECT Id, FontBitmaps FROM Fonts",
            _ => null,
        };

        var fonts = new Dictionary<int, byte[]>();
        if (sql is null)
        {
            return fonts;
        }

        foreach (var (id, data) in ProjectDb.Query(connection, sql, r => (Id: ProjectDb.ToInt(r[0]), Data: r[1] as byte[]), optional: true))
        {
            if (data is not null)
            {
                fonts[id] = data;
            }
        }

        return fonts;
    }
}

/// <summary>Schema columns required to edit existing HMI screens (<c>displays.operations</c>).</summary>
public static class ProjectHmiEditSchema
{
    // [ARCHITECTURE AND ADR]
    // Editing requires the full HMI of the current family: element columns (including GUID and dirty bit), screen GUID and dirty bit,
    // element operands and the DLU registry. Families V130 and legacy lack them, so the planner refuses the edit with PRJ042 instead of guessing.
    private static readonly (string Table, string Column)[] Required =
    [
        ("HMI_Elements", "ID"), ("HMI_Elements", "DisplayID"), ("HMI_Elements", "GUID"), ("HMI_Elements", "Type"),
        ("HMI_Elements", "VarType"), ("HMI_Elements", "Xs"), ("HMI_Elements", "Ys"), ("HMI_Elements", "Dx"),
        ("HMI_Elements", "Dy"), ("HMI_Elements", "Text"), ("HMI_Elements", "FontNumber"), ("HMI_Elements", "ColorFore"),
        ("HMI_Elements", "ColorBack"), ("HMI_Elements", "ColorForeTouch"), ("HMI_Elements", "ColorBackTouch"),
        ("HMI_Elements", "Flat3D"), ("HMI_Elements", "TouchOprndAddr"), ("HMI_Elements", "VisibleOpAddr"),
        ("HMI_Elements", "VarOprndType"), ("HMI_Elements", "VarOprndAddr"), ("HMI_Elements", "Binary"),
        ("HMI_Elements", "DownLoadDirtyBit"), ("HMI_Elements", "GroupID"),
        ("Pages", "Id"), ("Pages", "Description"), ("Pages", "GUID"), ("Pages", "DownLoadDirtyBit"),
        ("HMI_Operands", "ElementID"), ("HMI_Operands", "OprndType"), ("HMI_Operands", "OprndAddr"),
        ("HMI_Operands", "OprndNetID"), ("HMI_Operands", "OprndPurpose"),
        ("DownloadDLUs", "Guid"), ("DownloadDLUs", "TopicType"), ("DownloadDLUs", "InUse"),
        ("DownloadDLUs", "IsCompiled"), ("DownloadDLUs", "NeedToDownload"),
        ("LdrOperands", "OprndType"), ("LdrOperands", "OprndAddress"), ("LdrOperands", "OprndDescription"),
    ];

    /// <summary>Whether the schema has all the tables and columns needed to edit screens.</summary>
    public static bool IsSupported(ProjectSchemaProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return Required.All(r => profile.HasColumn(r.Table, r.Column));
    }
}
