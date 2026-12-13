using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Odczyt modelu jednostki sterownika (HW_Elements) z bazy projektu, potrzebny do porównania rozdzielczości ekranów z panelem.</summary>
public static class PanelModelReader
{
    private const int CpuGeneralType = 1;
    private const int IoGeneralType = 2;

    // [INTENCJA I POWÓD DZIAŁANIA]
    // GeneralType 1 to jednostka centralna (panel z ekranem), 2 to konfiguracja I/O; gdy brak jednostki, model bierze się z I/O,
    // tak jak robi to nazwa modelu paczki.
    /// <summary>Zwraca przycięty, niepusty ElementModel jednostki (GeneralType 1), a gdy go brak, konfiguracji I/O (GeneralType 2); null, gdy brak obu lub tabeli.</summary>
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
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Brak tabeli HW_Elements lub kolumn (inny schemat bazy) oznacza nieznany model, a nie błąd polecenia.
            return null;
        }
    }
}
