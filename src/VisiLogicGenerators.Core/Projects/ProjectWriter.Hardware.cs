using System.Data.OleDb;

namespace VisiLogicGenerators.Core.Projects;

public static partial class ProjectWriter
{
    // [ARCHITECTURE AND ADR]
    // Writing the hardware section touches only HW_Elements, HW_Elements_Operands and LdrOperands (rows of I/O types). New and changed
    // LdrOperands rows go through WriteOperands earlier; only the deletions of unused I/O addresses remain here.
    // Order: operands of removed elements/channels -> removed elements -> new elements -> new operand rows -> LdrOperands.
    private const string DeleteHwOperandsOfElementSql = "DELETE FROM HW_Elements_Operands WHERE ElementID = ?";
    private const string DeleteHwOperandsOfChannelSql = "DELETE FROM HW_Elements_Operands WHERE ElementID = ? AND IOID = ?";
    private const string DeleteHwElementSql = "DELETE FROM HW_Elements WHERE ElementID = ?";
    private const string DeleteLdrOperandSql = "DELETE FROM LdrOperands WHERE OprndType = ? AND OprndAddress = ?";

    private const string InsertHwElementSql =
        "INSERT INTO HW_Elements (ElementID, GeneralType, ElementModel, RailIndex, ElementPosition, InputsPNPStatus, OutputsPNPstatus, " +
        "BinaryData, VAC_Value, NumZeroCrossOutputs, ZeroCrossElementType, ExtenConfig) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

    private const string InsertHwOperandSql =
        "INSERT INTO HW_Elements_Operands (ElementID, IOID, IOGeneralType, IOType, IOgeneralIndex, OperandIndex, HW_Elmnt_Oprnd_Type, " +
        "HW_Elmnt_Oprnd_Adrs, HW_Elmnt_Oprnd_NetworkId, FilterType, Units) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

    // [WARNINGS AND CONSEQUENCES]
    // The type of the ExtenConfig column is not confirmed on many projects; the reference dump shows the text "11111111" (eight rail channels).
    private const string DefaultExtenConfig = "11111111";

    private static void WriteHardware(OleDbConnection connection, OleDbTransaction transaction, ProjectPlan plan)
    {
        if (plan.Hardware is not { IsEmpty: false } hardware)
        {
            return;
        }

        foreach (var removal in hardware.RemovedOperandRows)
        {
            if (removal.IoId is { } ioId)
            {
                using var deleteChannel = new OleDbCommand(DeleteHwOperandsOfChannelSql, connection, transaction);
                Add(deleteChannel, Int(removal.ElementId), Int(ioId));
                deleteChannel.ExecuteNonQuery();
            }
            else
            {
                using var deleteAll = new OleDbCommand(DeleteHwOperandsOfElementSql, connection, transaction);
                Add(deleteAll, Int(removal.ElementId));
                deleteAll.ExecuteNonQuery();
            }
        }

        foreach (var elementId in hardware.RemovedElementIds)
        {
            using var delete = new OleDbCommand(DeleteHwElementSql, connection, transaction);
            Add(delete, Int(elementId));
            delete.ExecuteNonQuery();
        }

        foreach (var element in hardware.InsertedElements)
        {
            using var insert = new OleDbCommand(InsertHwElementSql, connection, transaction);
            Add(
                insert,
                Int(element.ElementId),
                Int(element.GeneralType),
                Text(element.Model),
                Int(element.RailIndex),
                Int(element.Position),
                Text(element.InputsPnp),
                Text(element.OutputsPnp),
                Binary(TwoBytesZero),
                Int(0),
                Int(0),
                Int(0),
                Text(DefaultExtenConfig));
            insert.ExecuteNonQuery();
        }

        foreach (var row in hardware.InsertedOperandRows)
        {
            using var insert = new OleDbCommand(InsertHwOperandSql, connection, transaction);
            Add(
                insert,
                Int(row.ElementId),
                Int(row.IoId),
                Int(row.IoGeneralType),
                Int(row.IoType),
                Int(row.IoGeneralIndex),
                Int(row.OperandIndex),
                Int(row.OperandType),
                Int(row.Address),
                Int(row.NetworkId),
                Int(row.FilterType),
                Int(row.Units));
            insert.ExecuteNonQuery();
        }

        foreach (var (type, address) in hardware.RemovedLdrOperands)
        {
            using var delete = new OleDbCommand(DeleteLdrOperandSql, connection, transaction);
            Add(delete, Int(type), Int(address));
            delete.ExecuteNonQuery();
        }
    }
}
