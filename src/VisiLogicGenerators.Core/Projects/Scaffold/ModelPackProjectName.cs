using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>
/// The project name field (ProjectTable ID 24, <c>ePTR_ProjectName</c>): VisiLogic stores the full path of the .vlp file in it.
/// A model pack keeps it empty, and <c>project --new</c> writes the path of the output file into it.
/// </summary>
public static class ModelPackProjectName
{
    /// <summary>ID of the ProjectTable row with the project name (path).</summary>
    public const int ProjectTableId = 24;

    // [INTENT AND RATIONALE]
    // The path contains the Windows account name and the directory layout of the person who saved the empty project. Packs
    // go into a public repository and release, so the import clears this field. Clearing works the same way during the
    // import and during the repeated import in the self-check, so it causes no MOD010 differences.
    /// <summary>Returns the data with an empty <c>StringField</c> in ProjectTable row 24; a missing table, column or row leaves the data unchanged.</summary>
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

    /// <summary>Writes <paramref name="projectPath"/> into ProjectTable 24 of the built database; returns the number of changed rows (0 when the row is missing).</summary>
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
