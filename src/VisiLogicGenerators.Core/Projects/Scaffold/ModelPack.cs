using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

// [ARCHITECTURE AND ADR]
// A model pack is the complete description of an empty VisiLogic project of a given PLC model: the Jet schema (tables,
// columns, indexes, keys, views) and the initial data. From a pack JetDatabaseBuilder recreates the .udb database without
// access to VisiLogic. Every pack carries its own full schema and data (no deduplication between models), because the
// schemas of model families differ in details.

/// <summary>A table column in a model pack. <see cref="Type"/> is an <c>ADOX.DataTypeEnum</c> value.</summary>
public sealed record ModelPackColumn(
    string Name,
    int Type,
    int DefinedSize,
    int Precision,
    int NumericScale,
    bool Nullable,
    bool Autoincrement,
    long Seed,
    long Increment,
    string? Default,
    string? Description,
    bool AllowZeroLength,
    bool CompressedUnicode,
    bool FixedLength,
    bool Hyperlink = false,
    bool OneBlobPerPage = false,
    bool AutoGenerate = false,
    bool IisamNotLastColumn = false,
    string? ValidationRule = null,
    string? ValidationText = null);

/// <summary>An index column; <see cref="Descending"/> corresponds to <c>SortOrder</c> = adSortDescending.</summary>
public sealed record ModelPackIndexColumn(string Name, bool Descending);

/// <summary>A table index; <see cref="IndexNulls"/> is an <c>ADOX.AllowNullsEnum</c> value.</summary>
public sealed record ModelPackIndex(
    string Name,
    bool PrimaryKey,
    bool Unique,
    int IndexNulls,
    IReadOnlyList<ModelPackIndexColumn> Columns);

/// <summary>A key column: <see cref="Name"/> in the own table, <see cref="RelatedColumn"/> in the related table.</summary>
public sealed record ModelPackKeyColumn(string Name, string? RelatedColumn);

/// <summary>
/// A table key (<see cref="Type"/>: 1 = primary, 2 = foreign). <see cref="Enforced"/> = false denotes a non-enforced relation
/// (no index named after the key), which the builder creates through DAO.
/// </summary>
public sealed record ModelPackKey(
    string Name,
    int Type,
    string? RelatedTable,
    int UpdateRule,
    int DeleteRule,
    bool Enforced,
    IReadOnlyList<ModelPackKeyColumn> Columns);

/// <summary>A schema table; columns in ORDINAL_POSITION order.</summary>
public sealed record ModelPackTable(
    string Name,
    IReadOnlyList<ModelPackColumn> Columns,
    IReadOnlyList<ModelPackIndex> Indexes,
    IReadOnlyList<ModelPackKey> Keys);

/// <summary>A view (saved query) with its command text.</summary>
public sealed record ModelPackView(string Name, string Command);

/// <summary>The database schema: tables and views.</summary>
public sealed record ModelPackSchema(IReadOnlyList<ModelPackTable> Tables, IReadOnlyList<ModelPackView> Views);

/// <summary>Table data: column names in order and rows (values in the CLR types that follow from the column type).</summary>
public sealed record ModelPackTableData(string Name, IReadOnlyList<string> Columns, IReadOnlyList<object?[]> Rows);

/// <summary>The initial data of all tables.</summary>
public sealed record ModelPackData(IReadOnlyList<ModelPackTableData> Tables);

/// <summary>A model pack: header, schema and data (file <c>&lt;Id&gt;.vlmodel.json.gz</c>).</summary>
/// <param name="FormatVersion">Pack format version (currently 1).</param>
/// <param name="Id">Pack identifier (see <see cref="ModelPackId"/>).</param>
/// <param name="Cpu">Unit model (HW_Elements, GeneralType 1).</param>
/// <param name="Io">I/O configuration (HW_Elements, GeneralType 2), or null when the project has none.</param>
/// <param name="PlcModel">Model name for display: the unit, or the I/O configuration when there is no unit.</param>
/// <param name="DatabaseVersion">Database version (ProjectTable ID 1, column LongField) or null.</param>
/// <param name="SourceFileName">The source file name only (without path).</param>
/// <param name="SourceSha256">SHA-256 of the source file (hex, upper case).</param>
/// <param name="ImportedAtUtc">Moment of import (UTC).</param>
/// <param name="VlgenVersion">Version of the tool that performed the import.</param>
/// <param name="ZipEntryName">Name of the database entry in the .vlp archive the pack was imported from.</param>
public sealed record ModelPack(
    int FormatVersion,
    string Id,
    string? Cpu,
    string? Io,
    string PlcModel,
    int? DatabaseVersion,
    string SourceFileName,
    string SourceSha256,
    DateTime ImportedAtUtc,
    string VlgenVersion,
    string ZipEntryName,
    ModelPackSchema Schema,
    ModelPackData Data);

/// <summary>Rules for the pack identifier and its file name.</summary>
public static class ModelPackId
{
    /// <summary>Pack file extension.</summary>
    public const string FileExtension = ".vlmodel.json.gz";

    // [INTENT AND RATIONALE]
    // The unit (GeneralType 1) and the I/O configuration (GeneralType 2) together identify the model: built-in I/O has a name
    // starting with the unit name (V350-35 + V350-35-R34), while a snap-in has its own (V-1210 + V200-18-E1).
    /// <summary>Determines the identifier: just <paramref name="cpu"/> without I/O; <paramref name="io"/> when it starts with the unit name; otherwise <c>Cpu_Io</c>.</summary>
    public static string Compose(string? cpu, string? io)
    {
        var hasCpu = !string.IsNullOrWhiteSpace(cpu);
        var hasIo = !string.IsNullOrWhiteSpace(io);
        if (!hasCpu && !hasIo)
        {
            throw new ArgumentException(ProjectText.Scaffold_NoUnitOrIo);
        }

        if (!hasIo)
        {
            return cpu!.Trim();
        }

        if (!hasCpu)
        {
            return io!.Trim();
        }

        var c = cpu!.Trim();
        var i = io!.Trim();
        return i.StartsWith(c, StringComparison.OrdinalIgnoreCase) ? i : c + "_" + i;
    }

    /// <summary>Pack file name: characters not allowed in a file name are replaced with <c>_</c>.</summary>
    public static string ToFileName(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(id.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return cleaned + FileExtension;
    }
}
