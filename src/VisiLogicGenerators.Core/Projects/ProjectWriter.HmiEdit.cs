using System.Data.OleDb;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Writing edits of existing HMI screens (<c>displays.operations</c>).</summary>
public static partial class ProjectWriter
{
    private const int FreeDluTopicType = -1;

    // [WARNINGS AND CONSEQUENCES]
    // The column names in the UPDATE command come from the plan, so each one is checked against this list before the SQL is concatenated;
    // values always go as '?' parameters.
    private static readonly HashSet<string> EditableElementColumns = new(StringComparer.Ordinal)
    {
        "Xs", "Ys", "Dx", "Dy", "Text", "FontNumber", "ColorFore", "ColorBack", "ColorForeTouch", "ColorBackTouch", "Flat3D",
        "TouchOprndAddr", "VisibleOpAddr", "VarOprndType", "VarOprndAddr", "Binary",
    };

    // [ARCHITECTURE AND ADR]
    // Order: removals (the DLU slot returns as free), clones (a copy of the source row and DLU from before the update), element
    // updates, screen names and screen change bits. All within the transaction of the whole write.
    private static void WriteHmiEdits(OleDbConnection connection, OleDbTransaction transaction, ProjectPlan plan, ProjectSchemaProfile profile)
    {
        var edits = plan.HmiEdits;
        if (edits is null || edits.IsEmpty)
        {
            return;
        }

        RemoveHmiElements(connection, transaction, edits.Removals, profile);
        CloneHmiElements(connection, transaction, edits.Clones);
        UpdateHmiElements(connection, transaction, edits.Updates);
        RenameDisplays(connection, transaction, edits.Renames);
        MarkPagesDirty(connection, transaction, edits.DirtyPages);
    }

    private static void RemoveHmiElements(OleDbConnection connection, OleDbTransaction transaction, IReadOnlyList<PlannedHmiRemoval> removals, ProjectSchemaProfile profile)
    {
        if (removals.Count == 0)
        {
            return;
        }

        // [ERROR HANDLING AND EDGE CASES]
        // The number of DownloadDLUs rows must stay the same: the DLU row of the removed element is replaced by a copy of a free slot
        // with the same Guid. A missing free slot stops the write (the planner checks this too).
        var freeSlot = ReadFirstRow(
            connection,
            transaction,
            "SELECT TOP 1 * FROM DownloadDLUs WHERE TopicType = ? AND InUse = ?",
            Int(FreeDluTopicType),
            new OleDbParameter { OleDbType = OleDbType.Boolean, Value = false })
            ?? throw new InvalidDataException(ProjectText.Writer_NoFreeDluSlot);

        foreach (var removal in removals)
        {
            ExecuteEdit(connection, transaction, "DELETE FROM HMI_Operands WHERE ElementID = ?", Int(removal.ElementId));
            if (profile.HasTable("ElementsAndImages"))
            {
                ExecuteEdit(connection, transaction, "DELETE FROM ElementsAndImages WHERE Element_ID = ?", Int(removal.ElementId));
            }

            ExpectOneRow(
                ExecuteEdit(connection, transaction, "DELETE FROM HMI_Elements WHERE ID = ?", Int(removal.ElementId)),
                Msg.Format(ProjectText.Writer_OpRemoveElement, removal.ElementId));
            ExpectOneRow(
                ExecuteEdit(connection, transaction, "DELETE FROM DownloadDLUs WHERE [Guid] = ?", Int(removal.Guid)),
                Msg.Format(ProjectText.Writer_OpRemoveDlu, removal.Guid, removal.ElementId));
            InsertRowCopy(
                connection,
                transaction,
                "DownloadDLUs",
                freeSlot,
                new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["Guid"] = removal.Guid });
        }
    }

    private static void CloneHmiElements(OleDbConnection connection, OleDbTransaction transaction, IReadOnlyList<PlannedHmiClone> clones)
    {
        foreach (var clone in clones)
        {
            var source = ReadFirstRow(connection, transaction, "SELECT * FROM HMI_Elements WHERE ID = ?", Int(clone.SourceId))
                ?? throw new InvalidDataException(Msg.Format(ProjectText.Writer_CloneSourceMissing, clone.SourceId));
            InsertRowCopy(connection, transaction, "HMI_Elements", source, new Dictionary<string, object?>(clone.Overrides, StringComparer.OrdinalIgnoreCase));

            foreach (var operand in clone.Operands)
            {
                ExecuteEdit(
                    connection,
                    transaction,
                    "INSERT INTO HMI_Operands (ElementID, OprndType, OprndAddr, OprndNetID, OprndPurpose) VALUES (?, ?, ?, 0, ?)",
                    Int(clone.NewId),
                    Int(operand.Type),
                    Int(operand.Address),
                    Int(operand.Purpose));
            }

            var dlu = ReadFirstRow(connection, transaction, "SELECT * FROM DownloadDLUs WHERE [Guid] = ?", Int(clone.SourceGuid))
                ?? throw new InvalidDataException(Msg.Format(ProjectText.Writer_ElementDluMissing, clone.SourceGuid, clone.SourceId));
            InsertRowCopy(
                connection,
                transaction,
                "DownloadDLUs",
                dlu,
                new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Guid"] = clone.NewGuid,
                    ["IsCompiled"] = 0,
                    ["NeedToDownload"] = true,
                    ["InUse"] = true,
                });
        }
    }

    private static void UpdateHmiElements(OleDbConnection connection, OleDbTransaction transaction, IReadOnlyList<PlannedHmiElementUpdate> updates)
    {
        foreach (var update in updates)
        {
            var assignments = new List<string>();
            var parameters = new List<OleDbParameter>();
            foreach (var (name, value) in update.Columns)
            {
                if (!EditableElementColumns.Contains(name))
                {
                    throw new InvalidDataException(Msg.Format(ProjectText.Writer_ColumnNotEditable, name));
                }

                assignments.Add($"[{name}] = ?");
                parameters.Add(value switch
                {
                    int number => Int(number),
                    string text => Text(text),
                    byte[] bytes => Binary(bytes),
                    _ => throw new InvalidDataException(Msg.Format(ProjectText.Writer_UnsupportedValueType, name)),
                });
            }

            assignments.Add("[DownLoadDirtyBit] = ?");
            parameters.Add(Int(-1));
            parameters.Add(Int(update.ElementId));

            // [WARNINGS AND CONSEQUENCES]
            // Columns come from the EditableElementColumns list, values go as parameters.
            ExpectOneRow(
                ExecuteEdit(connection, transaction, $"UPDATE HMI_Elements SET {string.Join(", ", assignments)} WHERE [ID] = ?", [.. parameters]),
                Msg.Format(ProjectText.Writer_OpUpdateElement, update.ElementId));

            foreach (var set in update.OperandSets)
            {
                ExecuteEdit(connection, transaction, "DELETE FROM HMI_Operands WHERE ElementID = ? AND OprndPurpose = ?", Int(update.ElementId), Int(set.Purpose));
                if (set.Type is { } type && set.Address is { } address)
                {
                    ExecuteEdit(
                        connection,
                        transaction,
                        "INSERT INTO HMI_Operands (ElementID, OprndType, OprndAddr, OprndNetID, OprndPurpose) VALUES (?, ?, ?, 0, ?)",
                        Int(update.ElementId),
                        Int(type),
                        Int(address),
                        Int(set.Purpose));
                }
            }

            MarkDluForDownload(connection, transaction, update.Guid);
        }
    }

    private static void RenameDisplays(OleDbConnection connection, OleDbTransaction transaction, IReadOnlyList<PlannedDisplayRename> renames)
    {
        foreach (var rename in renames)
        {
            ExpectOneRow(
                ExecuteEdit(connection, transaction, "UPDATE Pages SET Description = ? WHERE Id = ?", Text(rename.Name), Int(rename.PageId)),
                Msg.Format(ProjectText.Writer_OpRenameScreen, rename.PageId));
            ExecuteEdit(
                connection,
                transaction,
                "UPDATE LdrOperands SET OprndDescription = ? WHERE OprndType = ? AND OprndAddress = ?",
                Text(rename.Name),
                Int(HmiCodes.JumpDisplayType),
                Int(rename.PageId));
        }
    }

    private static void MarkPagesDirty(OleDbConnection connection, OleDbTransaction transaction, IReadOnlyList<PlannedDirtyPage> pages)
    {
        foreach (var page in pages)
        {
            ExpectOneRow(
                ExecuteEdit(connection, transaction, "UPDATE Pages SET DownLoadDirtyBit = ? WHERE Id = ?", Int(-1), Int(page.PageId)),
                Msg.Format(ProjectText.Writer_OpScreenChangeBit, page.PageId));
            MarkDluForDownload(connection, transaction, page.PageGuid);
        }
    }

    private static void MarkDluForDownload(OleDbConnection connection, OleDbTransaction transaction, int guid) =>
        ExpectOneRow(
            ExecuteEdit(
                connection,
                transaction,
                "UPDATE DownloadDLUs SET IsCompiled = ?, NeedToDownload = ? WHERE [Guid] = ?",
                Int(0),
                new OleDbParameter { OleDbType = OleDbType.Boolean, Value = true },
                Int(guid)),
            Msg.Format(ProjectText.Writer_OpMarkDlu, guid));

    private static int ExecuteEdit(OleDbConnection connection, OleDbTransaction transaction, string sql, params OleDbParameter[] parameters)
    {
        // [WARNINGS AND CONSEQUENCES]
        // The command text is composed by the callers from constants and verified column names; values are parameters only.
#pragma warning disable CA2100
        using var command = new OleDbCommand(sql, connection, transaction);
#pragma warning restore CA2100
        Add(command, parameters);
        return command.ExecuteNonQuery();
    }

    private static void ExpectOneRow(int affected, string what)
    {
        if (affected != 1)
        {
            throw new InvalidDataException(Msg.Format(ProjectText.Writer_UnexpectedRowCount, what, affected));
        }
    }
}
