using System.Globalization;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>Pack data after removal of build artifacts, and the number of removed rows.</summary>
/// <param name="Data">Data without the artifacts.</param>
/// <param name="RemovedEvents">Removed rows of the compiler log (<c>Events</c>).</param>
/// <param name="RemovedDlus">Removed <c>DownloadDLUs</c> rows that are not part of the template.</param>
public sealed record ModelPackStripResult(ModelPackData Data, int RemovedEvents, int RemovedDlus);

/// <summary>
/// VisiLogic build artifacts in model pack data: the compiler log (<c>Events</c>) and compiled download units that are not
/// part of the template (<c>DownloadDLUs</c> with <c>TemplateGuid = false</c>).
/// </summary>
public static class ModelPackBuildArtifacts
{
    /// <summary>The compiler log table.</summary>
    public const string EventsTable = "Events";

    /// <summary>The download unit (DLU) registry.</summary>
    public const string DownloadDlusTable = "DownloadDLUs";

    /// <summary>The column that distinguishes template slots (true) from units added during compilation (false).</summary>
    public const string TemplateGuidColumn = "TemplateGuid";

    // [INTENT AND RATIONALE]
    // An empty project saved after Build All contains the compilation log and DLUs added by the compiler; one of them stores
    // the project path and the Windows account name. A fresh, not yet compiled empty project has an empty log and only the
    // template slots, so the pack is brought back to that state, and VisiLogic recreates the removed DLUs on the next Build All.
    // [ARCHITECTURE AND ADR]
    // The cleanup works the same way during the import and during the repeated import in the self-check, so it causes no MOD010.
    /// <summary>
    /// Returns the data without <c>Events</c> rows and without non-template <c>DownloadDLUs</c> rows, together with the number
    /// of removed rows; tables without the required columns stay unchanged.
    /// </summary>
    public static ModelPackStripResult Strip(ModelPackData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var removedEvents = 0;
        var removedDlus = 0;
        var tables = new List<ModelPackTableData>(data.Tables.Count);
        foreach (var table in data.Tables)
        {
            if (string.Equals(table.Name, EventsTable, StringComparison.OrdinalIgnoreCase) && table.Rows.Count > 0)
            {
                removedEvents = table.Rows.Count;
                tables.Add(table with { Rows = new List<object?[]>() });
            }
            else if (string.Equals(table.Name, DownloadDlusTable, StringComparison.OrdinalIgnoreCase))
            {
                var stripped = StripDlus(table);
                removedDlus = table.Rows.Count - stripped.Rows.Count;
                tables.Add(stripped);
            }
            else
            {
                tables.Add(table);
            }
        }

        return new ModelPackStripResult(new ModelPackData(tables), removedEvents, removedDlus);
    }

    private static ModelPackTableData StripDlus(ModelPackTableData table)
    {
        var templateIndex = IndexOf(table.Columns, TemplateGuidColumn);
        if (templateIndex < 0)
        {
            return table;
        }

        var rows = new List<object?[]>(table.Rows.Count);
        foreach (var row in table.Rows)
        {
            if (!IsExplicitFalse(row[templateIndex]))
            {
                rows.Add(row);
            }
        }

        return rows.Count == table.Rows.Count ? table : table with { Rows = rows };
    }

    // [ERROR HANDLING AND EDGE CASES]
    // Only a row with an explicit false (bool or the number 0) is removed; null or an unreadable value stays in the pack.
    private static bool IsExplicitFalse(object? value) => value switch
    {
        bool flag => !flag,
        byte or short or int or long => Convert.ToInt64(value, CultureInfo.InvariantCulture) == 0,
        _ => false,
    };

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
