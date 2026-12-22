using System.Data.OleDb;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <summary>Writes an <see cref="HmiPlan"/> to a copy of the .udb template and packs the result into a .vld archive.</summary>
public static class HmiVldWriter
{
    private const int PageColorDisabledGradient = 102;
    private const int PageColorDisabledText = 68;
    private const int PageColorFocusGradient = 98;
    private const int PageColorFocusText = 6;

    private static readonly string[] PagesColumns =
    [
        "Id", "Description", "ConstrID", "FuncID", "DestrID", "ModuleID", "[Lock]", "ColorBack", "PaletteID", "[GUID]",
        "DownLoadDirtyBit", "ColorDisabledGradient", "ColorDisabledText", "ColorFocusGradient", "ColorFocusText",
        "ColorMarkingGradient", "ColorMarkingText", "IsDisplayedOpType", "IsDisplayedOpAddress",
    ];

    private static readonly string[] ElementColumns =
    [
        "ID", "DisplayID", "GroupID", "[Type]", "Xs", "Ys", "Dx", "Dy", "ColorBack", "ColorFore", "ColorHatch", "Flat3D", "PenStyle",
        "PenWidth", "HatchStyle", "ImageCRC", "FontNumber", "DescriptionFontNumber", "[Text]", "Alignment", "[Binary]", "TouchOprndAddr",
        "VarType", "VarKeyPadEntry", "VarOprndType", "VarOprndAddr", "GlobalVarID", "DefaultDisplay", "[GUID]", "DownLoadDirtyBit",
        "EnabledOpAddr", "VisibleOpAddr", "HighlightOpAddr", "KeypadSuccessOpAddr", "TabIndex", "ColorBackTouch", "ColorForeTouch",
        "OrderIndex", "StorageText", "StorageLibNum", "StrStorageOprndType", "StrStorageOprndAddr", "StrStorageFont",
    ];

    // [ARCHITECTURE AND ADR]
    // Planning (HmiPlanner) is separated from writing: the writer only maps the plan to rows. Work is done on a copy
    // of the template in a private temporary directory, and the directory is removed in finally, also after an error.
    /// <summary>Generates a .vld file from the plan; <paramref name="templatesDirectory"/> contains the .udb template and property bag files.</summary>
    public static void Write(VisiLogicDatabaseOptions database, string templatesDirectory, string vldPath, HmiPlan plan)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(templatesDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(vldPath);
        ArgumentNullException.ThrowIfNull(plan);

        var templatePath = Path.Combine(templatesDirectory, "template_hmi_buffer.udb");
        if (!File.Exists(templatePath))
        {
            throw new FileNotFoundException(Msg.Format(CoreText.HmiDisplays_ScreenTemplateMissing, templatePath), templatePath);
        }

        var bags = new HmiTemplateBags(templatesDirectory);
        var workDirectory = HmiVldArchive.CreateWorkDirectory("vld_build");
        try
        {
            var workDatabase = Path.Combine(workDirectory, HmiVldArchive.DatabaseEntryName);
            File.Copy(templatePath, workDatabase, overwrite: true);
            WriteDatabase(database, workDatabase, plan, bags);
            HmiVldArchive.Pack(workDatabase, Path.GetFullPath(vldPath));
        }
        finally
        {
            HmiVldArchive.TryDeleteDirectory(workDirectory);
        }
    }

    private static void WriteDatabase(VisiLogicDatabaseOptions database, string path, HmiPlan plan, HmiTemplateBags bags)
    {
        // [INTENT AND RATIONALE]
        // The .udb template has no password (unlike .vlx).
        using var connection = database.OpenConnection(path, readOnly: false, usePassword: false);
        using var transaction = connection.BeginTransaction();

        foreach (var display in plan.Displays)
        {
            InsertPage(connection, transaction, "Pages", display);
            InsertPage(connection, transaction, "Pages_all", display);
            InsertNote(connection, transaction, display.Id);
        }

        foreach (var element in plan.Elements)
        {
            InsertElement(connection, transaction, element, bags);
        }

        foreach (var operand in plan.Operands)
        {
            using var command = new OleDbCommand(
                "INSERT INTO HMI_Operands (ElementID, OprndType, OprndAddr, OprndNetID, OprndPurpose) VALUES (?, ?, ?, ?, ?)",
                connection,
                transaction);
            Add(command, Int(operand.ElementId), Int(operand.Type), Int(operand.Address), Int(0), Int(operand.Purpose));
            command.ExecuteNonQuery();
        }

        foreach (var jump in plan.Jumps)
        {
            using var command = new OleDbCommand(
                "INSERT INTO HMIJumps (PageNum, JumpType, JumpOpType, JumpOpAddress, JumpOpNetID, DispOpType, DispOpAddress, DispOpNetID) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                connection,
                transaction);
            Add(command, Int(jump.PageNum), Int(jump.JumpType), Int(jump.JumpOpType), Int(jump.JumpOpAddress), Int(0), Int(jump.DispOpType), Int(jump.DispOpAddress), Int(0));
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static void InsertPage(OleDbConnection connection, OleDbTransaction transaction, string table, PlannedDisplay display)
    {
        // [WARNINGS AND CONSEQUENCES]
        // The table name comes only from the constant calls above (Pages / Pages_all).
#pragma warning disable CA2100
        using var command = new OleDbCommand(BuildInsert(table, PagesColumns), connection, transaction);
#pragma warning restore CA2100
        Add(
            command,
            Int(display.Id),
            Text(display.Name),
            Int(0),
            Int(0),
            Int(0),
            Int(display.ModuleId),
            Int(0),
            Int(display.ColorBack),
            Int(1),
            Int(display.Guid),
            Int(-1),
            Int(PageColorDisabledGradient),
            Int(PageColorDisabledText),
            Int(PageColorFocusGradient),
            Int(PageColorFocusText),
            Int(PageColorFocusGradient),
            Int(PageColorFocusText),
            Int(0),
            Int(0));
        command.ExecuteNonQuery();
    }

    private static void InsertNote(OleDbConnection connection, OleDbTransaction transaction, int displayId)
    {
        using var command = new OleDbCommand("INSERT INTO DisplayNote (PageID, NoteTxt) VALUES (?, ?)", connection, transaction);
        Add(command, Int(displayId), Binary(new byte[510]));
        command.ExecuteNonQuery();
    }

    private static void InsertElement(OleDbConnection connection, OleDbTransaction transaction, PlannedHmiElement planned, HmiTemplateBags bags)
    {
        var spec = planned.Spec;
        var binary = spec.Binary ?? (spec.Bag == HmiBagKind.None ? null : HmiPropertyBag.Rewrite(bags.Get(spec.Bag), spec.BagInts, spec.BagTexts));

        // [WARNINGS AND CONSEQUENCES]
        // The parameter order matches the order in ElementColumns; the table name is constant, values are passed as parameters.
#pragma warning disable CA2100
        using var command = new OleDbCommand(BuildInsert("HMI_Elements", ElementColumns), connection, transaction);
#pragma warning restore CA2100
        Add(
            command,
            Int(planned.Id),
            Int(planned.DisplayId),
            Int(-1),
            Int(spec.Type),
            Int(spec.Xs),
            Int(spec.Ys),
            Int(spec.Dx),
            Int(spec.Dy),
            Int(spec.ColorBack),
            Int(spec.ColorFore),
            Int(spec.ColorHatch),
            Int(spec.Flat3D),
            Int(0),
            Int(spec.PenWidth),
            Int(spec.HatchStyle),
            Int(0),
            Int(spec.FontNumber),
            Int(spec.DescriptionFontNumber),
            Text(spec.Text),
            Int(4),
            binary is null ? new OleDbParameter { OleDbType = OleDbType.VarBinary, Value = DBNull.Value } : Binary(binary),
            Int(spec.TouchOprndAddr),
            Int(spec.VarType),
            Int(spec.VarKeyPadEntry),
            Int(spec.VarOprndType),
            Int(spec.VarOprndAddr),
            Int(0),
            Int(spec.DefaultDisplay),
            Int(planned.Guid),
            Int(-1),
            Int(-1),
            Int(-1),
            Int(-1),
            Int(-1),
            Int(255),
            Int(spec.ColorBackTouch),
            Int(spec.ColorForeTouch),
            Int(planned.OrderIndex),
            new OleDbParameter { OleDbType = OleDbType.Boolean, Value = false },
            Int(0),
            Int(0),
            Int(spec.StrStorageOprndAddr),
            Int(spec.StrStorageFont));
        command.ExecuteNonQuery();
    }

    private static string BuildInsert(string table, string[] columns) =>
        $"INSERT INTO {table} ({string.Join(", ", columns)}) VALUES ({string.Join(", ", columns.Select(_ => "?"))})";

    // [WARNINGS AND CONSEQUENCES]
    // OLE DB parameters are positional ('?'): the argument order must match the column order in the command.
    private static void Add(OleDbCommand command, params OleDbParameter[] parameters)
    {
        foreach (var parameter in parameters)
        {
            command.Parameters.Add(parameter);
        }
    }

    private static OleDbParameter Int(int value) => new() { OleDbType = OleDbType.Integer, Value = value };

    private static OleDbParameter Text(string value) => new() { OleDbType = OleDbType.VarWChar, Value = value };

    private static OleDbParameter Binary(byte[] value) => new() { OleDbType = OleDbType.VarBinary, Value = value };
}
