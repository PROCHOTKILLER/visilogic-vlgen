using System.Globalization;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>Dane paczki po usunięciu artefaktów kompilacji i liczba usuniętych wierszy.</summary>
/// <param name="Data">Dane bez artefaktów.</param>
/// <param name="RemovedEvents">Usunięte wiersze dziennika kompilatora (<c>Events</c>).</param>
/// <param name="RemovedDlus">Usunięte wiersze <c>DownloadDLUs</c> spoza szablonu.</param>
public sealed record ModelPackStripResult(ModelPackData Data, int RemovedEvents, int RemovedDlus);

/// <summary>
/// Artefakty kompilacji VisiLogic w danych paczki modelu: dziennik kompilatora (<c>Events</c>) i skompilowane
/// jednostki pobierania spoza szablonu (<c>DownloadDLUs</c> z <c>TemplateGuid = false</c>).
/// </summary>
public static class ModelPackBuildArtifacts
{
    /// <summary>Tabela dziennika kompilatora.</summary>
    public const string EventsTable = "Events";

    /// <summary>Rejestr jednostek pobierania (DLU).</summary>
    public const string DownloadDlusTable = "DownloadDLUs";

    /// <summary>Kolumna odróżniająca sloty szablonu (true) od jednostek dopisanych przy kompilacji (false).</summary>
    public const string TemplateGuidColumn = "TemplateGuid";

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Pusty projekt zapisany po Build All zawiera dziennik kompilacji oraz DLU dopisane przez kompilator; jedno z nich
    // przechowuje ścieżkę projektu i nazwę konta Windows. Świeży, nieskompilowany pusty projekt ma pusty dziennik i tylko
    // sloty szablonu, więc paczka wraca do tego stanu, a VisiLogic odtwarza usunięte DLU przy następnym Build All.
    // [ARCHITEKTURA I ADR]
    // Czyszczenie działa tak samo przy imporcie i przy ponownym imporcie w samosprawdzeniu, dlatego nie powoduje MOD010.
    /// <summary>
    /// Zwraca dane bez wierszy <c>Events</c> i bez wierszy <c>DownloadDLUs</c> spoza szablonu wraz z liczbą usuniętych
    /// wierszy; tabele bez wymaganych kolumn pozostają bez zmian.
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

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Usuwany jest tylko wiersz z jawnym false (bool albo liczba 0); null lub nieczytelna wartość zostaje w paczce.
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
