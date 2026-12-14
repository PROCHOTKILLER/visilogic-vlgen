using System.Data;
using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Projects.Scaffold;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>
/// Rodzina schematu bazy projektu VisiLogic: <see cref="Current"/> (wersja 154/156, V350, V430, V560, V-570, V-700, V-1040,
/// V-1210, SM35/43/70, V-Color), <see cref="Compact"/> (wersja 313, V130), <see cref="Legacy"/> (wersja 28, V120, V230, V260,
/// V280, V290-B20, V530) albo <see cref="Unknown"/> (inna wersja; o kontrolach decydują wtedy wyłącznie obecne tabele i kolumny).
/// </summary>
public enum ProjectSchemaFamily
{
    Unknown,
    Current,
    Compact,
    Legacy,
}

/// <summary>
/// Schemat bazy konkretnego projektu: wersja (<c>ProjectTable</c> ID 1, <c>LongField</c>), rodzina oraz zbiór tabel i kolumn.
/// Czytniki i weryfikator dobierają zapytania i kontrole według obecności tabel i kolumn, a nie według numeru wersji.
/// </summary>
public sealed class ProjectSchemaProfile
{
    private const int LegacyVersion = 28;
    private const int CompactVersion = 313;
    private static readonly int[] CurrentVersions = [154, 156];

    private readonly Dictionary<string, HashSet<string>> _columns;

    private ProjectSchemaProfile(int? databaseVersion, Dictionary<string, HashSet<string>> columns)
    {
        DatabaseVersion = databaseVersion;
        _columns = columns;
        Family = Classify(databaseVersion);
    }

    /// <summary>Wersja bazy z <c>ProjectTable</c> ID 1 albo null, gdy jej brak.</summary>
    public int? DatabaseVersion { get; }

    public ProjectSchemaFamily Family { get; }

    /// <summary>Nazwy tabel (i widoków) schematu.</summary>
    public IEnumerable<string> Tables => _columns.Keys;

    /// <summary>Rejestr obiektów <c>DownloadDLUs</c> (brak w rodzinie legacy).</summary>
    public bool HasDluRegistry => HasColumn("DownloadDLUs", "Guid") && HasColumn("DownloadDLUs", "TopicType");

    /// <summary>GUID-y funkcji (kod i dane) w <c>LdrFunctions</c>.</summary>
    public bool HasFunctionGuids => HasColumn("LdrFunctions", "Guid") && HasColumn("LdrFunctions", "DataGuid");

    /// <summary>GUID-y ekranów w <c>Pages</c>.</summary>
    public bool HasPageGuids => HasColumn("Pages", "GUID");

    /// <summary>GUID-y elementów HMI w <c>HMI_Elements</c>.</summary>
    public bool HasHmiElementGuids => HasColumn("HMI_Elements", "GUID");

    /// <summary>Tabela zboczy <c>RiseFallTbl</c>.</summary>
    public bool HasRiseFall => HasColumn("RiseFallTbl", "StripID");

    /// <summary>Tabele trendów <c>Trends</c> i <c>Curves</c>.</summary>
    public bool HasTrends => HasColumn("Trends", "TrendID") && HasColumn("Curves", "CurveID");

    /// <summary>Ekrany HMI (<c>Pages</c> z identyfikatorem i <c>HMI_Elements</c> z ekranem).</summary>
    public bool HasHmi => HasColumn("Pages", "Id") && HasColumn("HMI_Elements", "DisplayID");

    /// <summary>Tabele sprzętu <c>HW_Elements</c> i <c>HW_Elements_Operands</c> z kolumnami potrzebnymi weryfikatorowi.</summary>
    public bool HasHardware =>
        HasColumn("HW_Elements", "ElementID") && HasColumn("HW_Elements", "GeneralType") && HasColumn("HW_Elements", "ElementModel")
        && HasColumn("HW_Elements", "RailIndex") && HasColumn("HW_Elements", "ElementPosition")
        && HasColumn("HW_Elements_Operands", "ElementID") && HasColumn("HW_Elements_Operands", "IOID")
        && HasColumn("HW_Elements_Operands", "IOGeneralType") && HasColumn("HW_Elements_Operands", "IOType")
        && HasColumn("HW_Elements_Operands", "IOgeneralIndex") && HasColumn("HW_Elements_Operands", "OperandIndex")
        && HasColumn("HW_Elements_Operands", "HW_Elmnt_Oprnd_Type") && HasColumn("HW_Elements_Operands", "HW_Elmnt_Oprnd_Adrs")
        && HasColumn("HW_Elements_Operands", "FilterType") && HasColumn("HW_Elements_Operands", "Units");

    public bool HasTable(string table) => _columns.ContainsKey(table);

    public bool HasColumn(string table, string column) =>
        _columns.TryGetValue(table, out var columns) && columns.Contains(column);

    /// <summary>Kolumny tabeli (puste, gdy tabeli nie ma).</summary>
    public IReadOnlySet<string> ColumnsOf(string table) =>
        _columns.TryGetValue(table, out var columns) ? columns : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Krótki opis do komunikatów, np. „legacy (DatabaseVersion 28)”.</summary>
    public string Describe()
    {
        var name = Family switch
        {
            ProjectSchemaFamily.Current => "bieżąca",
            ProjectSchemaFamily.Compact => "V130",
            ProjectSchemaFamily.Legacy => "legacy",
            _ => "nieznana",
        };
        var version = DatabaseVersion?.ToString(CultureInfo.InvariantCulture) ?? "brak";
        return $"{name} (DatabaseVersion {version})";
    }

    /// <summary>Profil z listy par (tabela, kolumna) i wersji bazy; nazwy bez rozróżniania wielkości liter.</summary>
    public static ProjectSchemaProfile Create(int? databaseVersion, IEnumerable<(string Table, string Column)> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var map = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (table, column) in columns)
        {
            if (!map.TryGetValue(table, out var set))
            {
                set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                map[table] = set;
            }

            set.Add(column);
        }

        return new ProjectSchemaProfile(databaseVersion, map);
    }

    /// <summary>Profil schematu paczki modelu (bez otwierania bazy).</summary>
    public static ProjectSchemaProfile FromModelPack(ModelPackSchema schema, int? databaseVersion)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return Create(databaseVersion, schema.Tables.SelectMany(t => t.Columns.Select(c => (t.Name, c.Name))));
    }

    /// <summary>Odczyt profilu z bazy projektu (połączenie tylko do odczytu).</summary>
    public static ProjectSchemaProfile Read(VisiLogicDatabaseOptions database, string udbPath)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(udbPath);
        using var connection = ProjectDb.OpenReadOnly(database, udbPath);
        return Read(connection);
    }

    /// <summary>Odczyt profilu przez otwarte połączenie: kolumny z <c>OleDbSchemaGuid.Columns</c>, wersja z <c>ProjectTable</c> ID 1.</summary>
    public static ProjectSchemaProfile Read(OleDbConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var pairs = new List<(string Table, string Column)>();
        using (var schema = connection.GetOleDbSchemaTable(OleDbSchemaGuid.Columns, [null, null, null, null]))
        {
            if (schema is not null)
            {
                foreach (DataRow row in schema.Rows)
                {
                    var table = Convert.ToString(row["TABLE_NAME"], CultureInfo.InvariantCulture);
                    var column = Convert.ToString(row["COLUMN_NAME"], CultureInfo.InvariantCulture);
                    if (!string.IsNullOrEmpty(table) && !string.IsNullOrEmpty(column) && !table.StartsWith("MSys", StringComparison.OrdinalIgnoreCase))
                    {
                        pairs.Add((table, column));
                    }
                }
            }
        }

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Brak wiersza ID 1 albo tabeli ProjectTable nie przerywa odczytu: rodzina jest wtedy nieznana, a kontrole wynikają z kolumn.
        var version = ProjectDb.Query(
                connection,
                "SELECT LongField FROM ProjectTable WHERE ID = 1",
                r => r.IsDBNull(0) ? (int?)null : ProjectDb.ToInt(r[0]),
                optional: true)
            .FirstOrDefault();

        return Create(version, pairs);
    }

    private static ProjectSchemaFamily Classify(int? version) => version switch
    {
        LegacyVersion => ProjectSchemaFamily.Legacy,
        CompactVersion => ProjectSchemaFamily.Compact,
        { } v when CurrentVersions.Contains(v) => ProjectSchemaFamily.Current,
        _ => ProjectSchemaFamily.Unknown,
    };
}
