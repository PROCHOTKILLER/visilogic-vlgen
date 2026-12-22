using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Writes a <see cref="ProjectPlan"/> to the extracted <c>Current_OPLC.udb</c> database of a .vlp project in one transaction.</summary>
public static partial class ProjectWriter
{
    // [ARCHITECTURE AND ADR]
    // The writer is the only place that writes to the project database. The planner supplies ready identifiers and the writer only maps
    // the plan to rows (no SQL concatenated from data: only '?' parameters, table and column names from constants).
    // Template rows (DLU, HMI page) are copied generically: columns and types come from the schema read from the database,
    // so the copy also keeps columns that the generator does not know.
    // [WARNINGS AND CONSEQUENCES]
    // The writer never writes the Pages_all or DisplayNote tables and does not touch LdrFunctions of existing functions.
    // The "Share Exclusive" connection mode requires that no other process holds the database.
    private const int TemporaryRenumberBase = 20000;
    private const int ReturnStripHeight = 14;
    private const int ReturnTokensAmount = 4;
    private const int TrendDlu = 24;
    private const int CurveDlu = 27;
    private const int DefaultMdlId = 1;
    private const int DefaultTreeId = 4;
    private const int TopicTypePage = 3;

    private const int PageColorDisabledGradient = 102;
    private const int PageColorDisabledText = 68;
    private const int PageColorFocusGradient = 98;
    private const int PageColorFocusText = 6;

    private static readonly byte[] SingleByteZero = [0x00];
    private static readonly byte[] TwoBytesZero = new byte[2];
    private static readonly byte[] FourBytesZero = new byte[4];

    private static readonly byte[] DefaultReturnTokensInfo = Convert.FromHexString("0000000400000008024500020100020701020000");

    private static readonly byte[] DefaultReturnStlViewInfo = Convert.FromHexString(
        "00000002000000010000000000000002010000000000000000000000000000000000000A000000000000002000000000000000000000000100000000");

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

    /// <summary>Writes the plan to the database <paramref name="databasePath"/> (an extracted <c>Current_OPLC.udb</c>, changed in place).</summary>
    /// <param name="templatesDirectory">Directory with the property bag templates of HMI elements (including the trend).</param>
    public static void Write(VisiLogicDatabaseOptions database, string databasePath, ProjectPlan plan, string templatesDirectory)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(templatesDirectory);

        if (plan.HasErrors)
        {
            throw new InvalidOperationException(ProjectText.Writer_PlanHasErrors);
        }

        var bags = new HmiTemplateBags(templatesDirectory);
        try
        {
            using var connection = database.OpenConnection(databasePath, readOnly: false, usePassword: true);

            // [ARCHITECTURE AND ADR]
            // The schema profile is read before the transaction and passed as a parameter to the writing of functions, ladder and trends: the
            // V130 and legacy families have no DLU registry, no function GUID columns, RiseFallTbl or RiseFallElementInfo (the writer is stateless).
            var profile = ProjectSchemaProfile.Read(connection);
            using var transaction = connection.BeginTransaction();

            WriteOperands(connection, transaction, plan);
            WriteFunctions(connection, transaction, plan, profile);
            WriteLadderEdits(connection, transaction, plan, profile);
            WriteHmiEdits(connection, transaction, plan, profile);
            WriteHmi(connection, transaction, plan, bags, profile);
            WriteTrends(connection, transaction, plan, profile);
            WriteDataTables(connection, transaction, plan);
            WriteHardware(connection, transaction, plan);

            transaction.Commit();
        }
        finally
        {
            // [ERROR HANDLING AND EDGE CASES]
            // The OLE DB connection pool keeps the .udb file open; releasing it is necessary before signing and packing the archive.
            OleDbConnection.ReleaseObjectPool();
        }
    }

    // ---------------------------------------------------------------- operands

    private static void WriteOperands(OleDbConnection connection, OleDbTransaction transaction, ProjectPlan plan)
    {
        const string insertSql =
            "INSERT INTO LdrOperands (OprndType, OprndAddress, NetworkID, AddressingType, OprndDescription, OprndPowerUp, " +
            "OprndEnablePowerUp, ReferenceCount, FormatView, ResetTimerOnPowerUp, TimerType) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

        foreach (var operand in plan.Operands)
        {
            if (operand.IsNew)
            {
                using var insert = new OleDbCommand(insertSql, connection, transaction);
                Add(
                    insert,
                    Int(operand.Type),
                    Int(operand.Address),
                    Int(0),
                    Int(operand.AddressingType),
                    Text(operand.Description ?? string.Empty),
                    new OleDbParameter { OleDbType = OleDbType.Currency, Value = operand.PowerUp ?? 0m },
                    Int(operand.EnablePowerUp),
                    Int(0),
                    Int(operand.FormatView),
                    Int(0),
                    Int(0));
                insert.ExecuteNonQuery();
                continue;
            }

            if (operand.Description is null && operand.PowerUp is null)
            {
                continue;
            }

            var assignments = new List<string>();
            var parameters = new List<OleDbParameter>();
            if (operand.Description is not null)
            {
                assignments.Add("OprndDescription = ?");
                parameters.Add(Text(operand.Description));
            }

            if (operand.PowerUp is not null)
            {
                assignments.Add("OprndPowerUp = ?");
                parameters.Add(new OleDbParameter { OleDbType = OleDbType.Currency, Value = operand.PowerUp.Value });
                assignments.Add("OprndEnablePowerUp = ?");
                parameters.Add(Int(operand.EnablePowerUp));
            }

            parameters.Add(Int(operand.Type));
            parameters.Add(Int(operand.Address));

            // [WARNINGS AND CONSEQUENCES]
            // The SET fragments come from the constants above; values go as parameters only.
#pragma warning disable CA2100
            using var update = new OleDbCommand(
                $"UPDATE LdrOperands SET {string.Join(", ", assignments)} WHERE OprndType = ? AND OprndAddress = ?",
                connection,
                transaction);
#pragma warning restore CA2100
            Add(update, [.. parameters]);
            update.ExecuteNonQuery();
        }
    }

    // ---------------------------------------------------------------- functions and rungs

    private static void WriteFunctions(OleDbConnection connection, OleDbTransaction transaction, ProjectPlan plan, ProjectSchemaProfile profile)
    {
        if (plan.Functions.Count == 0)
        {
            return;
        }

        var (returnTokens, returnStl) = ReadReturnBlobs(connection, transaction);
        var (moduleId, treeId) = plan.AddsFunction ? ReadModuleAndTree(connection, transaction) : (DefaultMdlId, DefaultTreeId);

        foreach (var function in plan.Functions)
        {
            if (function.IsNew)
            {
                InsertFunction(connection, transaction, function, moduleId, treeId, profile);
            }

            var removedStrips = function.RemovedStripIds ?? Array.Empty<int>();
            DeleteEmptyStrips(connection, transaction, function, removedStrips);

            foreach (var strip in function.Strips)
            {
                InsertStrip(connection, transaction, strip, returnTokens, returnStl, profile);
                foreach (var element in strip.Elements)
                {
                    InsertLdrElement(connection, transaction, element);
                }

                // [ERROR HANDLING AND EDGE CASES]
                // A schema without RiseFallTbl does not store edges; the planner then reports PRJ042, so the list is empty.
                if (profile.HasRiseFall)
                {
                    foreach (var riseFall in strip.RiseFalls)
                    {
                        InsertRiseFall(connection, transaction, riseFall);
                    }
                }
            }

            if (function.Strips.Count > 0 || removedStrips.Count > 0)
            {
                RenumberStrips(connection, transaction, function.FuncId);
            }
        }
    }

    // [INTENT AND RATIONALE]
    // Empty template rungs (--template mode) disappear before new ones are inserted; RenumberStrips closes the gaps in SeqNum.
    // [ERROR HANDLING AND EDGE CASES]
    // A rung with elements in the database means a state that does not match the plan: the exception rolls back the whole transaction, nothing is deleted silently.
    private static void DeleteEmptyStrips(OleDbConnection connection, OleDbTransaction transaction, PlannedFunction function, IReadOnlyList<int> stripIds)
    {
        foreach (var stripId in stripIds)
        {
            using (var count = new OleDbCommand("SELECT COUNT(*) FROM LdrElements WHERE StripID = ?", connection, transaction))
            {
                count.Parameters.Add(Int(stripId));
                if (ProjectDb.ToInt(count.ExecuteScalar()) > 0)
                {
                    throw new InvalidOperationException(
                        Msg.Format(ProjectText.Writer_RungNotEmpty, stripId, function.Name));
                }
            }

            using var delete = new OleDbCommand("DELETE FROM LdrStrips WHERE StripID = ?", connection, transaction);
            delete.Parameters.Add(Int(stripId));
            delete.ExecuteNonQuery();
        }
    }

    private static void InsertFunction(OleDbConnection connection, OleDbTransaction transaction, PlannedFunction function, int moduleId, int treeId, ProjectSchemaProfile profile)
    {
        // [INTENT AND RATIONALE]
        // The code DLU is a copy of the row of an existing function (_Start is always one) with a new Guid; the data DLU is a free slot.
        // [ERROR HANDLING AND EDGE CASES]
        // Families without the DownloadDLUs registry (legacy) have neither DLUs nor the Guid/DataGuid columns of functions.
        if (profile.HasDluRegistry)
        {
            var codeRow = ReadFirstRow(connection, transaction, "SELECT TOP 1 * FROM DownloadDLUs WHERE TopicType = 1 AND DLU_Type = 0")
                ?? throw new InvalidDataException(ProjectText.Writer_NoTemplateDlu);
            InsertRowCopy(
                connection,
                transaction,
                "DownloadDLUs",
                codeRow,
                new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Guid"] = function.Guid,
                    ["InUse"] = true,
                    ["IsCompiled"] = 0,
                    ["NeedToDownload"] = true,
                });

            InsertDlu(connection, transaction, function.DataGuid, topicType: -1, dluType: 1, inUse: false, needToDownload: false);
        }

        if (profile.HasFunctionGuids)
        {
            using var command = new OleDbCommand(
                "INSERT INTO LdrFunctions (FuncID, MdlID, TreeID, FuncName, VscrlPos, FunctionType, [Protected], [Guid], DataGuid) " +
                "VALUES (?, ?, ?, ?, 0, 3, 0, ?, ?)",
                connection,
                transaction);
            Add(command, Int(function.FuncId), Int(moduleId), Int(treeId), Text(function.Name), Int(function.Guid), Int(function.DataGuid));
            command.ExecuteNonQuery();
        }
        else
        {
            using var command = new OleDbCommand(
                "INSERT INTO LdrFunctions (FuncID, MdlID, TreeID, FuncName, VscrlPos, FunctionType, [Protected]) VALUES (?, ?, ?, ?, 0, 3, 0)",
                connection,
                transaction);
            Add(command, Int(function.FuncId), Int(moduleId), Int(treeId), Text(function.Name));
            command.ExecuteNonQuery();
        }
    }

    private static (int ModuleId, int TreeId) ReadModuleAndTree(OleDbConnection connection, OleDbTransaction transaction)
    {
        using (var command = new OleDbCommand("SELECT TOP 1 MdlID, TreeID FROM LdrFunctions WHERE FunctionType = 3", connection, transaction))
        using (var reader = command.ExecuteReader())
        {
            if (reader.Read())
            {
                return (ProjectDb.ToInt(reader[0]), ProjectDb.ToInt(reader[1]));
            }
        }

        // [ERROR HANDLING AND EDGE CASES]
        // No user subroutine: module = the smallest MdlID from LdrModules, tree = 4.
        // [ARCHITECTURE AND ADR]
        // TreeID is a constant for the type of project tree node (_Start -1, main routine 1, every subroutine 4), not a sequence number:
        // confirmed on projects saved by VisiLogic (K9 and empty V350 templates).
        using var fallback = new OleDbCommand("SELECT MIN(MdlID) FROM LdrModules", connection, transaction);
        var value = fallback.ExecuteScalar();
        return (value is null or DBNull ? DefaultMdlId : ProjectDb.ToInt(value), DefaultTreeId);
    }

    private static (byte[] Tokens, byte[] Stl) ReadReturnBlobs(OleDbConnection connection, OleDbTransaction transaction)
    {
        var row = ReadFirstRow(connection, transaction, "SELECT TOP 1 TokensInfo, StlViewInfo FROM LdrStrips WHERE IsReturnStrip <> 0");
        if (row is not null && row.Values[0] is byte[] tokens && row.Values[1] is byte[] stl)
        {
            return (tokens, stl);
        }

        return (DefaultReturnTokensInfo, DefaultReturnStlViewInfo);
    }

    private static void InsertStrip(OleDbConnection connection, OleDbTransaction transaction, PlannedProjectStrip strip, byte[] returnTokens, byte[] returnStl, ProjectSchemaProfile profile)
    {
        // [INTENT AND RATIONALE]
        // The RiseFallElementInfo column exists only in the schema of the current family and V130; legacy lacks it. Columns and parameters
        // are built from the same condition, so the number of '?' markers always matches the number of parameters.
        var withRiseFallElementInfo = profile.HasColumn("LdrStrips", "RiseFallElementInfo");

        // [WARNINGS AND CONSEQUENCES]
        // Both SQL fragments are constants; the condition selects between them, no input value reaches the command text.
        const string columnsHead =
            "INSERT INTO LdrStrips (StripID, FuncID, SeqNum, StrpType, ShowNum, Height, IsLoaded, IsSelected, IsCompilable, " +
            "IsReturnStrip, CompileDirtyBit, ShowPowerFlow, LblName, LbComment, StrpNote, Comment, TokensInfo, StlViewInfo, ProblemsInfo, " +
            "ProblemsType, JunctionsInfo, JumpsInfo, RiseFallInfo, TokensAmount, LdrBitsCount, IsCollapsed, OrgHeight, ";
        const string placeholdersHead = "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ";
        var sql = withRiseFallElementInfo
            ? columnsHead + "RiseFallElementInfo, ColorStrip) " + placeholdersHead + "?, ?)"
            : columnsHead + "ColorStrip) " + placeholdersHead + "?)";

#pragma warning disable CA2100
        using var command = new OleDbCommand(sql, connection, transaction);
#pragma warning restore CA2100
        Add(
            command,
            Int(strip.StripId),
            Int(strip.FuncId),
            Int(strip.SeqNum),
            Int(1),
            Int(strip.SeqNum),
            Int(strip.IsReturn ? ReturnStripHeight : strip.Height),
            Int(0),
            Int(0),
            Int(-1),
            Int(strip.IsReturn ? -1 : 0),
            Int(-1),
            Int(0),
            Text(string.Empty),
            Text(string.Empty),
            Text(string.Empty),
            Text(strip.Comment),
            Binary(strip.IsReturn ? returnTokens : SingleByteZero),
            Binary(strip.IsReturn ? returnStl : FourBytesZero),
            Binary(FourBytesZero),
            Int(0),
            Binary(TwoBytesZero),
            Binary(FourBytesZero),
            Binary(FourBytesZero),
            Int(strip.IsReturn ? ReturnTokensAmount : 0),
            Int(0),
            Int(0),
            Int(0));
        if (withRiseFallElementInfo)
        {
            command.Parameters.Add(Binary(FourBytesZero));
        }

        command.Parameters.Add(Int(0));
        command.ExecuteNonQuery();
    }

    private static void InsertLdrElement(OleDbConnection connection, OleDbTransaction transaction, PlannedElement element, int? flow = null)
    {
        const string elementSql =
            "INSERT INTO LdrElements (ElmntID, StripID, ElmntType, Xs, Ys, Dx, Dy, LineFlowDirection, NumberOfInputs, " +
            "NumberOfOutputs, MoreParamsStr, MoreParamsLng, MoreParamsBin, IsMissing) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

        using (var command = new OleDbCommand(elementSql, connection, transaction))
        {
            Add(
                command,
                Int(element.ElementId),
                Int(element.StripId),
                Int(element.ElementType),
                Int(element.Xs),
                Int(element.Ys),
                Int(element.Dx),
                Int(element.Dy),
                Int(flow ?? element.Flow),
                Int(0),
                Int(0),
                Text(element.MoreParamsText),
                Int(0),
                new OleDbParameter { OleDbType = OleDbType.VarBinary, Value = DBNull.Value },
                Int(0));
            command.ExecuteNonQuery();
        }

        const string bindingSql =
            "INSERT INTO LdrElmsOprs (ElmntID, Elmnt_Oprnd_Type, Elmnt_Oprnd_Adrs, Elmnt_Oprnd_NetworkId, OprndInIdx, OprndOutIdx) " +
            "VALUES (?, ?, ?, ?, ?, ?)";

        foreach (var binding in element.Bindings)
        {
            using var command = new OleDbCommand(bindingSql, connection, transaction);
            Add(command, Int(element.ElementId), Int(binding.TypeCode), Int(binding.Address), Int(0), Int(binding.InIndex), Int(binding.OutIndex));
            command.ExecuteNonQuery();
        }
    }

    // [ALGORITHM AND MATH]
    // New rungs come in with a temporary SeqNum (30000+k), and after insertion the whole function is numbered from 1:
    // ordinary rungs by their previous SeqNum, the Return Strip always last. Two phases (20000+i, then i+1) avoid
    // a possible unique index (FuncID, SeqNum). ShowNum equals SeqNum.
    private static void RenumberStrips(OleDbConnection connection, OleDbTransaction transaction, int funcId)
    {
        var rows = new List<(int StripId, int SeqNum, bool IsReturn)>();
        using (var select = new OleDbCommand("SELECT StripID, SeqNum, IsReturnStrip FROM LdrStrips WHERE FuncID = ?", connection, transaction))
        {
            select.Parameters.Add(Int(funcId));
            using var reader = select.ExecuteReader();
            while (reader.Read())
            {
                rows.Add((ProjectDb.ToInt(reader[0]), ProjectDb.ToInt(reader[1]), ProjectDb.ToInt(reader[2]) != 0));
            }
        }

        var ordered = rows.OrderBy(r => r.IsReturn).ThenBy(r => r.SeqNum).ThenBy(r => r.StripId).ToList();

        for (var phase = 0; phase < 2; phase++)
        {
            for (var i = 0; i < ordered.Count; i++)
            {
                var value = phase == 0 ? TemporaryRenumberBase + i : i + 1;
                using var update = new OleDbCommand("UPDATE LdrStrips SET SeqNum = ?, ShowNum = ? WHERE StripID = ?", connection, transaction);
                Add(update, Int(value), Int(value), Int(ordered[i].StripId));
                update.ExecuteNonQuery();
            }
        }
    }

    // ---------------------------------------------------------------- HMI

    private static void WriteHmi(
        OleDbConnection connection,
        OleDbTransaction transaction,
        ProjectPlan plan,
        HmiTemplateBags bags,
        ProjectSchemaProfile profile)
    {
        // [ERROR HANDLING AND EDGE CASES] The legacy family has no DLU registry and no page GUIDs.
        var hasDlu = profile.HasDluRegistry && profile.HasPageGuids;

        if (plan.Displays.Count > 0)
        {
            var source = ReadSourcePage(connection, transaction);
            var sourceDlu = source is null || !hasDlu
                ? null
                : ReadFirstRow(
                    connection,
                    transaction,
                    "SELECT TOP 1 * FROM DownloadDLUs WHERE TopicType = 3 AND [GUID] = ?",
                    Int(ProjectDb.ToInt(source.Get("GUID"))));

            foreach (var display in plan.Displays)
            {
                if (display.ReplacesExisting)
                {
                    TakeOverPage(connection, transaction, display, profile, hasDlu);
                    continue;
                }

                InsertPage(connection, transaction, display, source, profile);
                if (!hasDlu)
                {
                    continue;
                }

                if (sourceDlu is not null)
                {
                    InsertRowCopy(
                        connection,
                        transaction,
                        "DownloadDLUs",
                        sourceDlu,
                        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                        {
                            ["Guid"] = display.Guid,
                            ["InUse"] = true,
                            ["IsCompiled"] = 0,
                            ["NeedToDownload"] = true,
                        });
                }
                else
                {
                    InsertDlu(connection, transaction, display.Guid, topicType: 3, dluType: 1, inUse: true, needToDownload: true);
                }
            }
        }

        if (plan.Elements.Count > 0)
        {
            var elementDlu = hasDlu ? ReadFirstRow(connection, transaction, "SELECT TOP 1 * FROM DownloadDLUs WHERE TopicType = 8") : null;
            foreach (var element in plan.Elements)
            {
                InsertHmiElement(connection, transaction, element, bags, profile);
                if (!hasDlu)
                {
                    continue;
                }

                if (elementDlu is not null)
                {
                    InsertRowCopy(
                        connection,
                        transaction,
                        "DownloadDLUs",
                        elementDlu,
                        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                        {
                            ["Guid"] = element.Guid,
                            ["InUse"] = true,
                            ["IsCompiled"] = 0,
                            ["NeedToDownload"] = true,
                        });
                }
                else
                {
                    InsertDlu(connection, transaction, element.Guid, topicType: 8, dluType: 1, inUse: true, needToDownload: true);
                }
            }
        }

        foreach (var operand in plan.HmiOperands)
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
    }

    // [INTENT AND RATIONALE]
    // Taking over the empty startup page of the template: the name from the manifest and a DLU in the state VisiLogic gives a compiled page
    // (TopicType 3, DLU_Type 1). No new Pages or DownloadDLUs row is created, so the page Id and Guid remain.
    // [WARNINGS AND CONSEQUENCES]
    // All parameter values go through '?'; Boolean columns (InUse, NeedToDownload) as in InsertDlu, IsCompiled is an Integer.
    private static void TakeOverPage(
        OleDbConnection connection,
        OleDbTransaction transaction,
        PlannedDisplay display,
        ProjectSchemaProfile profile,
        bool hasDlu)
    {
        if (profile.HasColumn("Pages", "DownLoadDirtyBit"))
        {
            using var page = new OleDbCommand("UPDATE Pages SET Description = ?, DownLoadDirtyBit = ? WHERE Id = ?", connection, transaction);
            Add(page, Text(display.Name), Int(-1), Int(display.Id));
            page.ExecuteNonQuery();
        }
        else
        {
            using var page = new OleDbCommand("UPDATE Pages SET Description = ? WHERE Id = ?", connection, transaction);
            Add(page, Text(display.Name), Int(display.Id));
            page.ExecuteNonQuery();
        }

        if (!hasDlu)
        {
            return;
        }

        using var dlu = new OleDbCommand(
            "UPDATE DownloadDLUs SET TopicType = ?, DLU_Type = ?, InUse = ?, IsCompiled = ?, NeedToDownload = ? WHERE [Guid] = ?",
            connection,
            transaction);
        Add(
            dlu,
            Int(TopicTypePage),
            new OleDbParameter { OleDbType = OleDbType.SmallInt, Value = (short)1 },
            new OleDbParameter { OleDbType = OleDbType.Boolean, Value = true },
            Int(0),
            new OleDbParameter { OleDbType = OleDbType.Boolean, Value = true },
            Int(display.Guid));
        dlu.ExecuteNonQuery();
    }

    // [INTENT AND RATIONALE]
    // Template page: preferably one with ModuleID 2 (user screens), otherwise the page with the highest Id.
    private static RowData? ReadSourcePage(OleDbConnection connection, OleDbTransaction transaction) =>
        ReadFirstRow(connection, transaction, "SELECT TOP 1 * FROM Pages WHERE ModuleID = 2 ORDER BY Id DESC")
        ?? ReadFirstRow(connection, transaction, "SELECT TOP 1 * FROM Pages ORDER BY Id DESC");

    private static void InsertPage(
        OleDbConnection connection,
        OleDbTransaction transaction,
        PlannedDisplay display,
        RowData? source,
        ProjectSchemaProfile profile)
    {
        var compact = profile.Family == ProjectSchemaFamily.Compact;
        if (source is not null)
        {
            var overrides = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["Id"] = display.Id,
                ["Description"] = display.Name,
                ["GUID"] = display.Guid,
                ["DownLoadDirtyBit"] = -1,
            };
            if (compact)
            {
                overrides["ColorDisabledGradient"] = 0;
                overrides["ColorDisabledText"] = 0;
                overrides["ColorFocusGradient"] = 0;
                overrides["ColorFocusText"] = 0;
            }

            InsertRowCopy(connection, transaction, "Pages", source, overrides);
            return;
        }

        // [ERROR HANDLING AND EDGE CASES]
        // A project without any page: the row is built from the values used by the .vld file generator.
        // [TODO]
        // Confirm in VisiLogic that a project in which the page was created without a template opens.
        var values = new List<OleDbParameter>
        {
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
            Int(compact ? 0 : PageColorDisabledGradient),
            Int(compact ? 0 : PageColorDisabledText),
            Int(compact ? 0 : PageColorFocusGradient),
            Int(compact ? 0 : PageColorFocusText),
            Int(PageColorFocusGradient),
            Int(PageColorFocusText),
            Int(0),
            Int(0),
        };

        var columns = new List<string>(PagesColumns);
        if (IsMonochromeFamily(profile))
        {
            for (var i = columns.Count - 1; i >= 0; i--)
            {
                if (!profile.HasColumn("Pages", columns[i].Trim('[', ']')))
                {
                    columns.RemoveAt(i);
                    values.RemoveAt(i);
                }
            }
        }

#pragma warning disable CA2100
        using var command = new OleDbCommand(BuildInsert("Pages", [.. columns]), connection, transaction);
#pragma warning restore CA2100
        Add(command, [.. values]);
        command.ExecuteNonQuery();
    }

    private static void InsertHmiElement(
        OleDbConnection connection,
        OleDbTransaction transaction,
        PlannedHmiElement planned,
        HmiTemplateBags bags,
        ProjectSchemaProfile profile)
    {
        var spec = planned.Spec;
        var binary = spec.Binary ?? (spec.Bag == HmiBagKind.None ? null : HmiPropertyBag.Rewrite(bags.Get(spec.Bag), spec.BagInts, spec.BagTexts));

        // [WARNINGS AND CONSEQUENCES]
        // The parameter order matches the order in ElementColumns; the table name is constant, values go as parameters.
        using var command = new OleDbCommand();
        var values = new List<OleDbParameter>
        {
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
            Int(spec.StrStorageFont),
        };

        var columns = new List<string>(ElementColumns);
        if (profile.Family == ProjectSchemaFamily.Compact)
        {
            columns.Add("KeypadActiveOpAddr");
            values.Add(Int(spec.KeypadActiveOprndAddr));
        }

        // [ARCHITECTURE AND ADR]
        // Compact and legacy HMI_Elements have only a part of the columns; the current family always writes the full list.
        if (IsMonochromeFamily(profile))
        {
            for (var i = columns.Count - 1; i >= 0; i--)
            {
                if (!profile.HasColumn("HMI_Elements", columns[i].Trim('[', ']')))
                {
                    columns.RemoveAt(i);
                    values.RemoveAt(i);
                }
            }
        }

#pragma warning disable CA2100
        command.CommandText = BuildInsert("HMI_Elements", [.. columns]);
#pragma warning restore CA2100
        command.Connection = connection;
        command.Transaction = transaction;
        Add(command, [.. values]);
        command.ExecuteNonQuery();
    }

    private static bool IsMonochromeFamily(ProjectSchemaProfile profile) =>
        profile.Family is ProjectSchemaFamily.Compact or ProjectSchemaFamily.Legacy;

    // ---------------------------------------------------------------- trends

    private static void WriteTrends(OleDbConnection connection, OleDbTransaction transaction, ProjectPlan plan, ProjectSchemaProfile profile)
    {
        if (plan.Trends.Count == 0)
        {
            return;
        }

        foreach (var trend in plan.Trends)
        {
            using (var command = new OleDbCommand(
                "INSERT INTO Trends (TrendID, SamplingInterval, HistoryPoints, EraseHistoryOpAddress, [Name], DescriptionOperandType, DescriptionOperandAddress) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?)",
                connection,
                transaction))
            {
                Add(command, Int(trend.TrendId), Int(trend.SamplingInterval), Int(trend.HistoryPoints), Int(trend.EraseHistoryAddress), Text(trend.Name), Int(trend.DescriptionOperandType), Int(trend.DescriptionOperandAddress));
                command.ExecuteNonQuery();
            }

            foreach (var curve in trend.Curves)
            {
                // [WARNINGS AND CONSEQUENCES]
                // CurveLinkOpAddess (typo) is the original column name in the VisiLogic database; the constants apply to V350.
                using var command = new OleDbCommand(
                    "INSERT INTO Curves (CurveID, CurveLinkOpAddess, MinValue, MaxValue, [Name], DefaultColor, DecimalBefore, StorageOprndType, " +
                    "StorageOprndAddress, StorageText, StorageFont, MinOprndType, MaxOprndType) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    connection,
                    transaction);
                Add(
                    command,
                    Int(curve.CurveId),
                    Int(curve.LinkAddress),
                    Int(curve.Min),
                    Int(curve.Max),
                    Text(curve.Name),
                    Int(curve.Color),
                    Int(4),
                    Int(0),
                    Int(-1),
                    Text(string.Empty),
                    Int(0),
                    Int(37),
                    Int(37));
                command.ExecuteNonQuery();
            }
        }

        // [ERROR HANDLING AND EDGE CASES]
        // Without the DownloadDLUs registry there is nothing to mark for download (the planner blocks trends in such families, PRJ042).
        if (!profile.HasDluRegistry)
        {
            return;
        }

        using var dirty = new OleDbCommand(
            "UPDATE DownloadDLUs SET NeedToDownload = ?, IsCompiled = 0 WHERE TopicType = ? OR TopicType = ?",
            connection,
            transaction);
        Add(dirty, new OleDbParameter { OleDbType = OleDbType.Boolean, Value = true }, Int(TrendDlu), Int(CurveDlu));
        dirty.ExecuteNonQuery();
    }

    // ---------------------------------------------------------------- template rows

    /// <summary>First row of a query with column names and types (for a generic row copy).</summary>
    private sealed class RowData(string[] names, Type[] types, object?[] values)
    {
        public string[] Names { get; } = names;

        public Type[] Types { get; } = types;

        public object?[] Values { get; } = values;

        public object? Get(string name)
        {
            for (var i = 0; i < Names.Length; i++)
            {
                if (string.Equals(Names[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return Values[i];
                }
            }

            return null;
        }
    }

    private static RowData? ReadFirstRow(OleDbConnection connection, OleDbTransaction transaction, string sql, params OleDbParameter[] parameters)
    {
        // [WARNINGS AND CONSEQUENCES]
        // The queries are constant texts of the callers; values are passed as parameters.
#pragma warning disable CA2100
        using var command = new OleDbCommand(sql, connection, transaction);
#pragma warning restore CA2100
        foreach (var parameter in parameters)
        {
            command.Parameters.Add(parameter);
        }

        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        var count = reader.FieldCount;
        var names = new string[count];
        var types = new Type[count];
        var values = new object?[count];
        for (var i = 0; i < count; i++)
        {
            names[i] = reader.GetName(i);
            types[i] = reader.GetFieldType(i);
            values[i] = reader.IsDBNull(i) ? null : reader.GetValue(i);
        }

        return new RowData(names, types, values);
    }

    // [ALGORITHM AND MATH]
    // Row copy: every column gets the source value or an override (by name, case-insensitive);
    // the value is converted to the column type (bool <-> -1/0), so the same template works for Boolean and Integer.
    private static void InsertRowCopy(OleDbConnection connection, OleDbTransaction transaction, string table, RowData row, Dictionary<string, object?> overrides)
    {
        var columns = string.Join(", ", row.Names.Select(n => $"[{n}]"));
        var placeholders = string.Join(", ", row.Names.Select(_ => "?"));

        // [WARNINGS AND CONSEQUENCES]
        // The table name is a constant of the caller and the column names come from the database schema, not from input data.
#pragma warning disable CA2100
        using var command = new OleDbCommand($"INSERT INTO {table} ({columns}) VALUES ({placeholders})", connection, transaction);
#pragma warning restore CA2100
        for (var i = 0; i < row.Names.Length; i++)
        {
            var value = overrides.TryGetValue(row.Names[i], out var overridden) ? overridden : row.Values[i];
            command.Parameters.Add(Typed(row.Types[i], value));
        }

        command.ExecuteNonQuery();
    }

    private static OleDbParameter Typed(Type type, object? value)
    {
        object boxed = value is null or DBNull ? DBNull.Value : value;
        var isNull = boxed is DBNull;

        if (type == typeof(bool))
        {
            return new OleDbParameter { OleDbType = OleDbType.Boolean, Value = isNull ? DBNull.Value : ToBool(boxed) };
        }

        if (type == typeof(short))
        {
            return new OleDbParameter { OleDbType = OleDbType.SmallInt, Value = isNull ? DBNull.Value : (short)ToInt32(boxed) };
        }

        if (type == typeof(int))
        {
            return new OleDbParameter { OleDbType = OleDbType.Integer, Value = isNull ? DBNull.Value : ToInt32(boxed) };
        }

        if (type == typeof(long))
        {
            return new OleDbParameter { OleDbType = OleDbType.BigInt, Value = isNull ? DBNull.Value : (long)ToInt32(boxed) };
        }

        if (type == typeof(byte))
        {
            return new OleDbParameter { OleDbType = OleDbType.UnsignedTinyInt, Value = isNull ? DBNull.Value : (byte)ToInt32(boxed) };
        }

        if (type == typeof(decimal))
        {
            return new OleDbParameter { OleDbType = OleDbType.Currency, Value = isNull ? DBNull.Value : Convert.ToDecimal(boxed, CultureInfo.InvariantCulture) };
        }

        if (type == typeof(double))
        {
            return new OleDbParameter { OleDbType = OleDbType.Double, Value = isNull ? DBNull.Value : Convert.ToDouble(boxed, CultureInfo.InvariantCulture) };
        }

        if (type == typeof(float))
        {
            return new OleDbParameter { OleDbType = OleDbType.Single, Value = isNull ? DBNull.Value : Convert.ToSingle(boxed, CultureInfo.InvariantCulture) };
        }

        if (type == typeof(string))
        {
            return new OleDbParameter { OleDbType = OleDbType.VarWChar, Value = isNull ? DBNull.Value : Convert.ToString(boxed, CultureInfo.InvariantCulture) ?? string.Empty };
        }

        if (type == typeof(byte[]))
        {
            return new OleDbParameter { OleDbType = OleDbType.VarBinary, Value = boxed };
        }

        if (type == typeof(DateTime))
        {
            return new OleDbParameter { OleDbType = OleDbType.Date, Value = boxed };
        }

        // [ERROR HANDLING AND EDGE CASES]
        // Unknown column type: we do not guess the conversion, because writing a wrong type would damage the project database.
        throw new InvalidDataException(Msg.Format(ProjectText.Writer_UnsupportedColumnType, type.Name));
    }

    private static bool ToBool(object value) => value is bool flag ? flag : Convert.ToInt32(value, CultureInfo.InvariantCulture) != 0;

    private static int ToInt32(object value) => value is bool flag ? (flag ? -1 : 0) : Convert.ToInt32(value, CultureInfo.InvariantCulture);

    // A DLU row built from scratch; the TemplateGuid, InUse and NeedToDownload columns are Boolean, IsCompiled is an Integer.
    private static void InsertDlu(OleDbConnection connection, OleDbTransaction transaction, int guid, int topicType, int dluType, bool inUse, bool needToDownload)
    {
        using var command = new OleDbCommand(
            "INSERT INTO DownloadDLUs ([Guid], TopicType, DLU_Data, DLU_Type, DownloadAddress, DataLength, DataChecksum, CRC, TemplateGuid, " +
            "InUse, IsCompiled, NeedToDownload) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            connection,
            transaction);
        Add(
            command,
            Int(guid),
            Int(topicType),
            new OleDbParameter { OleDbType = OleDbType.VarBinary, Value = DBNull.Value },
            new OleDbParameter { OleDbType = OleDbType.SmallInt, Value = (short)dluType },
            Int(0),
            Int(0),
            Int(0),
            Int(0),
            new OleDbParameter { OleDbType = OleDbType.Boolean, Value = false },
            new OleDbParameter { OleDbType = OleDbType.Boolean, Value = inUse },
            Int(0),
            new OleDbParameter { OleDbType = OleDbType.Boolean, Value = needToDownload });
        command.ExecuteNonQuery();
    }

    private static string BuildInsert(string table, string[] columns) =>
        $"INSERT INTO {table} ({string.Join(", ", columns)}) VALUES ({string.Join(", ", columns.Select(_ => "?"))})";

    // [WARNINGS AND CONSEQUENCES]
    // OLE DB parameters are positional ('?'): the order of arguments must match the order of columns in the command.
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
