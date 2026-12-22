using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Reading of the controller unit model (HW_Elements) from the project database, needed to compare screen resolutions with the panel.</summary>
public static class PanelModelReader
{
    private const int CpuGeneralType = 1;
    private const int IoGeneralType = 2;

    // [INTENT AND RATIONALE]
    // GeneralType 1 is the central unit (panel with screen), 2 is the I/O configuration; when there is no unit, the model is taken from the I/O,
    // the same way the package model name does it.
    /// <summary>Returns the trimmed, non-empty ElementModel of the unit (GeneralType 1) and, when it is missing, of the I/O configuration (GeneralType 2); null when both or the table are missing.</summary>
    public static string? Read(VisiLogicDatabaseOptions database, string databasePath)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        try
        {
            using var connection = database.OpenConnection(databasePath, readOnly: true);
            using var command = new OleDbCommand("SELECT GeneralType, ElementModel FROM HW_Elements", connection);
            using var reader = command.ExecuteReader();

            string? cpu = null;
            string? io = null;
            while (reader.Read())
            {
                if (reader.IsDBNull(0) || reader.IsDBNull(1))
                {
                    continue;
                }

                var type = Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture);
                var model = Convert.ToString(reader.GetValue(1), CultureInfo.InvariantCulture)?.Trim();
                if (string.IsNullOrEmpty(model))
                {
                    continue;
                }

                if (type == CpuGeneralType)
                {
                    cpu ??= model;
                }
                else if (type == IoGeneralType)
                {
                    io ??= model;
                }
            }

            return cpu ?? io;
        }
        catch (OleDbException)
        {
            // [ERROR HANDLING AND EDGE CASES]
            // A missing HW_Elements table or columns (a different database schema) means an unknown model, not a command error.
            return null;
        }
    }
}
