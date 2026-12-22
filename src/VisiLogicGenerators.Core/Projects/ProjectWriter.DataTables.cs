using System.Data.OleDb;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Projects;

public static partial class ProjectWriter
{
    // [WARNINGS AND CONSEQUENCES]
    // Only the existing four rows of PLC_DB_Blocks are updated; row 4 and unchanged values are not touched.
    private static void WriteDataTables(OleDbConnection connection, OleDbTransaction transaction, ProjectPlan plan)
    {
        if (plan.DataTablesImage is not { } image)
        {
            return;
        }

        // An empty layout stays as it is in the project (it may be NULL there).
        if (image.Layout.Length == 0)
        {
            UpdateDataTableRow(
                connection,
                transaction,
                "UPDATE PLC_DB_Blocks SET DB_Block = ?, DB_Block_CRC = ? WHERE [Key] = ?",
                LongBinary(image.Design),
                Int(image.DesignCrc),
                Int(1));
        }
        else
        {
            UpdateDataTableRow(
                connection,
                transaction,
                "UPDATE PLC_DB_Blocks SET DB_Block = ?, DB_Block_CRC = ?, DB_Block_Layout = ? WHERE [Key] = ?",
                LongBinary(image.Design),
                Int(image.DesignCrc),
                LongBinary(image.Layout),
                Int(1));
        }

        const string cellsSql = "UPDATE PLC_DB_Blocks SET DB_Block = ? WHERE [Key] = ?";
        UpdateDataTableRow(connection, transaction, cellsSql, LongBinary(image.Cells), Int(2));
        if (plan.DataTablesProjectCellsChanged)
        {
            UpdateDataTableRow(connection, transaction, cellsSql, LongBinary(image.ProjectCells), Int(3));
        }
    }

    private static void UpdateDataTableRow(OleDbConnection connection, OleDbTransaction transaction, string sql, params OleDbParameter[] parameters)
    {
        // [WARNINGS AND CONSEQUENCES]
        // The command texts are constants of the caller; values go only through parameters.
#pragma warning disable CA2100
        using var command = new OleDbCommand(sql, connection, transaction);
#pragma warning restore CA2100
        Add(command, parameters);
        if (command.ExecuteNonQuery() != 1)
        {
            throw new InvalidDataException(Msg.Format(ProjectText.Writer_DataTableRowMissing, parameters[^1].Value));
        }
    }

    private static OleDbParameter LongBinary(byte[] value) => new() { OleDbType = OleDbType.LongVarBinary, Value = value };
}
