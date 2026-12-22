using System.Data;
using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Projects.Scaffold;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>
/// Database schema family of a VisiLogic project: <see cref="Current"/> (version 154/156, V350, V430, V560, V-570, V-700, V-1040,
/// V-1210, SM35/43/70, V-Color), <see cref="Compact"/> (version 313, V130), <see cref="Legacy"/> (version 28, V120, V230, V260,
/// V280, V290-B20, V530) or <see cref="Unknown"/> (another version; the checks then depend only on the tables and columns present).
/// </summary>
public enum ProjectSchemaFamily
{
    Unknown,
    Current,
    Compact,
    Legacy,
}

/// <summary>
/// Database schema of a specific project: the version (<c>ProjectTable</c> ID 1, <c>LongField</c>), the family and the set of tables and columns.
/// The readers and the verifier choose queries and checks by the presence of tables and columns, not by the version number.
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

    /// <summary>The database version from <c>ProjectTable</c> ID 1, or null when it is missing.</summary>
    public int? DatabaseVersion { get; }

    public ProjectSchemaFamily Family { get; }

    /// <summary>Names of the tables (and views) of the schema.</summary>
    public IEnumerable<string> Tables => _columns.Keys;

    /// <summary>The <c>DownloadDLUs</c> object registry (missing in the legacy family).</summary>
    public bool HasDluRegistry => HasColumn("DownloadDLUs", "Guid") && HasColumn("DownloadDLUs", "TopicType");

    /// <summary>Function GUIDs (code and data) in <c>LdrFunctions</c>.</summary>
    public bool HasFunctionGuids => HasColumn("LdrFunctions", "Guid") && HasColumn("LdrFunctions", "DataGuid");

    /// <summary>Screen GUIDs in <c>Pages</c>.</summary>
    public bool HasPageGuids => HasColumn("Pages", "GUID");

    /// <summary>HMI element GUIDs in <c>HMI_Elements</c>.</summary>
    public bool HasHmiElementGuids => HasColumn("HMI_Elements", "GUID");

    /// <summary>The edge table <c>RiseFallTbl</c>.</summary>
    public bool HasRiseFall => HasColumn("RiseFallTbl", "StripID");

    /// <summary>The trend tables <c>Trends</c> and <c>Curves</c>.</summary>
    public bool HasTrends => HasColumn("Trends", "TrendID") && HasColumn("Curves", "CurveID");

    /// <summary>HMI screens (<c>Pages</c> with an identifier and <c>HMI_Elements</c> with a screen).</summary>
    public bool HasHmi => HasColumn("Pages", "Id") && HasColumn("HMI_Elements", "DisplayID");

    /// <summary>The hardware tables <c>HW_Elements</c> and <c>HW_Elements_Operands</c> with the columns needed by the verifier.</summary>
    public bool HasHardware =>
        HasColumn("HW_Elements", "ElementID") && HasColumn("HW_Elements", "GeneralType") && HasColumn("HW_Elements", "ElementModel")
        && HasColumn("HW_Elements", "RailIndex") && HasColumn("HW_Elements", "ElementPosition")
        && HasColumn("HW_Elements_Operands", "ElementID") && HasColumn("HW_Elements_Operands", "IOID")
        && HasColumn("HW_Elements_Operands", "IOGeneralType") && HasColumn("HW_Elements_Operands", "IOType")
        && HasColumn("HW_Elements_Operands", "IOgeneralIndex") && HasColumn("HW_Elements_Operands", "OperandIndex")
        && HasColumn("HW_Elements_Operands", "HW_Elmnt_Oprnd_Type") && HasColumn("HW_Elements_Operands", "HW_Elmnt_Oprnd_Adrs")
        && HasColumn("HW_Elements_Operands", "FilterType") && HasColumn("HW_Elements_Operands", "Units");

    /// <summary>The Data Tables table <c>PLC_DB_Blocks</c>.</summary>
    public bool HasDataTables =>
        HasColumn("PLC_DB_Blocks", "Key") && HasColumn("PLC_DB_Blocks", "DB_Block")
        && HasColumn("PLC_DB_Blocks", "DB_Block_CRC") && HasColumn("PLC_DB_Blocks", "DB_Block_Layout");

    public bool HasTable(string table) => _columns.ContainsKey(table);

    public bool HasColumn(string table, string column) =>
        _columns.TryGetValue(table, out var columns) && columns.Contains(column);

    /// <summary>Columns of a table (empty when the table does not exist).</summary>
    public IReadOnlySet<string> ColumnsOf(string table) =>
        _columns.TryGetValue(table, out var columns) ? columns : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Short description for messages, e.g. "legacy (DatabaseVersion 28)".</summary>
    public string Describe()
    {
        var name = Family switch
        {
            ProjectSchemaFamily.Current => ProjectText.Schema_FamilyCurrent,
            ProjectSchemaFamily.Compact => "V130",
            ProjectSchemaFamily.Legacy => "legacy",
            _ => ProjectText.Schema_FamilyUnknown,
        };
        var version = DatabaseVersion?.ToString(CultureInfo.InvariantCulture) ?? ProjectText.Schema_VersionMissing;
        return Msg.Format(ProjectText.Schema_Description, name, version);
    }

    /// <summary>A profile from a list of (table, column) pairs and the database version; names are case-insensitive.</summary>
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

    /// <summary>The schema profile of a model package (without opening a database).</summary>
    public static ProjectSchemaProfile FromModelPack(ModelPackSchema schema, int? databaseVersion)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return Create(databaseVersion, schema.Tables.SelectMany(t => t.Columns.Select(c => (t.Name, c.Name))));
    }

    /// <summary>Reads the profile from the project database (read-only connection).</summary>
    public static ProjectSchemaProfile Read(VisiLogicDatabaseOptions database, string udbPath)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(udbPath);
        using var connection = ProjectDb.OpenReadOnly(database, udbPath);
        return Read(connection);
    }

    /// <summary>Reads the profile through an open connection: columns from <c>OleDbSchemaGuid.Columns</c>, the version from <c>ProjectTable</c> ID 1.</summary>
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

        // [ERROR HANDLING AND EDGE CASES]
        // A missing ID 1 row or ProjectTable table does not interrupt the read: the family is then unknown and the checks follow from the columns.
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
