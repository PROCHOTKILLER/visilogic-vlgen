using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>
/// Pole nazwy projektu (ProjectTable ID 24, <c>ePTR_ProjectName</c>): VisiLogic zapisuje w nim pełną ścieżkę pliku .vlp.
/// Paczka modelu przechowuje je puste, a <c>project --new</c> wpisuje ścieżkę pliku wynikowego.
/// </summary>
public static class ModelPackProjectName
{
    /// <summary>ID wiersza ProjectTable z nazwą (ścieżką) projektu.</summary>
    public const int ProjectTableId = 24;

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Ścieżka zawiera nazwę konta Windows i układ katalogów osoby, która zapisała pusty projekt. Paczki trafiają do
    // publicznego repozytorium i wydania, więc import zeruje to pole. Zerowanie działa tak samo przy imporcie i przy
    // ponownym imporcie w samosprawdzeniu, dlatego nie powoduje różnic MOD010.
    /// <summary>Zwraca dane z pustym <c>StringField</c> w wierszu ProjectTable 24; brak tabeli, kolumn lub wiersza = dane bez zmian.</summary>
    public static ModelPackData Clear(ModelPackData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var tables = new List<ModelPackTableData>(data.Tables.Count);
        foreach (var table in data.Tables)
        {
            tables.Add(string.Equals(table.Name, "ProjectTable", StringComparison.OrdinalIgnoreCase) ? ClearTable(table) : table);
        }

        return new ModelPackData(tables);
    }

    /// <summary>Wpisuje <paramref name="projectPath"/> do ProjectTable 24 zbudowanej bazy; zwraca liczbę zmienionych wierszy (0, gdy wiersza brak).</summary>
    public static int Write(VisiLogicDatabaseOptions database, string databasePath, string projectPath)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);

        using var connection = database.OpenConnection(databasePath, readOnly: false);
        using var command = new OleDbCommand("UPDATE ProjectTable SET StringField = ? WHERE ID = ?", connection);
        command.Parameters.Add(new OleDbParameter("@name", OleDbType.VarWChar) { Value = projectPath });
        command.Parameters.Add(new OleDbParameter("@id", OleDbType.Integer) { Value = ProjectTableId });
        return command.ExecuteNonQuery();
    }

    private static ModelPackTableData ClearTable(ModelPackTableData table)
    {
        var idIndex = IndexOf(table.Columns, "ID");
        var valueIndex = IndexOf(table.Columns, "StringField");
        if (idIndex < 0 || valueIndex < 0)
        {
            return table;
        }

        var rows = new List<object?[]>(table.Rows.Count);
        foreach (var row in table.Rows)
        {
            if (row[idIndex] is not null && Convert.ToInt64(row[idIndex], CultureInfo.InvariantCulture) == ProjectTableId)
            {
                var copy = (object?[])row.Clone();
                copy[valueIndex] = string.Empty;
                rows.Add(copy);
            }
            else
            {
                rows.Add(row);
            }
        }

        return table with { Rows = rows };
    }

    private static int IndexOf(IReadOnlyList<string> columns, string name)
    {
        for (var i = 0; i < columns.Count; i++)
        {
            if (string.Equals(columns[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }
}
