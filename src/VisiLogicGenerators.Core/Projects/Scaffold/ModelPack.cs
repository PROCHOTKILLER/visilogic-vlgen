namespace VisiLogicGenerators.Core.Projects.Scaffold;

// [ARCHITEKTURA I ADR]
// Paczka modelu to pełny opis pustego projektu VisiLogic danego modelu PLC: schemat Jet (tabele, kolumny, indeksy, klucze, widoki)
// oraz dane startowe. Z paczki JetDatabaseBuilder odtwarza bazę .udb bez dostępu do VisiLogic. Każda paczka niesie własny,
// pełny schemat i dane (bez deduplikacji między modelami), bo schematy rodzin modeli różnią się szczegółami.

/// <summary>Kolumna tabeli w paczce modelu. <see cref="Type"/> to wartość <c>ADOX.DataTypeEnum</c>.</summary>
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

/// <summary>Kolumna indeksu; <see cref="Descending"/> odpowiada <c>SortOrder</c> = adSortDescending.</summary>
public sealed record ModelPackIndexColumn(string Name, bool Descending);

/// <summary>Indeks tabeli; <see cref="IndexNulls"/> to wartość <c>ADOX.AllowNullsEnum</c>.</summary>
public sealed record ModelPackIndex(
    string Name,
    bool PrimaryKey,
    bool Unique,
    int IndexNulls,
    IReadOnlyList<ModelPackIndexColumn> Columns);

/// <summary>Kolumna klucza: <see cref="Name"/> w tabeli własnej, <see cref="RelatedColumn"/> w tabeli powiązanej.</summary>
public sealed record ModelPackKeyColumn(string Name, string? RelatedColumn);

/// <summary>
/// Klucz tabeli (<see cref="Type"/>: 1 = główny, 2 = obcy). <see cref="Enforced"/> = false oznacza relację bez wymuszania
/// (brak indeksu o nazwie klucza), którą builder tworzy przez DAO.
/// </summary>
public sealed record ModelPackKey(
    string Name,
    int Type,
    string? RelatedTable,
    int UpdateRule,
    int DeleteRule,
    bool Enforced,
    IReadOnlyList<ModelPackKeyColumn> Columns);

/// <summary>Tabela schematu; kolumny w kolejności ORDINAL_POSITION.</summary>
public sealed record ModelPackTable(
    string Name,
    IReadOnlyList<ModelPackColumn> Columns,
    IReadOnlyList<ModelPackIndex> Indexes,
    IReadOnlyList<ModelPackKey> Keys);

/// <summary>Widok (zapytanie zapisane) z tekstem polecenia.</summary>
public sealed record ModelPackView(string Name, string Command);

/// <summary>Schemat bazy: tabele i widoki.</summary>
public sealed record ModelPackSchema(IReadOnlyList<ModelPackTable> Tables, IReadOnlyList<ModelPackView> Views);

/// <summary>Dane tabeli: nazwy kolumn w kolejności oraz wiersze (wartości w typach CLR wynikających z typu kolumny).</summary>
public sealed record ModelPackTableData(string Name, IReadOnlyList<string> Columns, IReadOnlyList<object?[]> Rows);

/// <summary>Dane startowe wszystkich tabel.</summary>
public sealed record ModelPackData(IReadOnlyList<ModelPackTableData> Tables);

/// <summary>Paczka modelu: nagłówek, schemat i dane (plik <c>&lt;Id&gt;.vlmodel.json.gz</c>).</summary>
/// <param name="FormatVersion">Wersja formatu paczki (obecnie 1).</param>
/// <param name="Id">Identyfikator paczki (patrz <see cref="ModelPackId"/>).</param>
/// <param name="Cpu">Model jednostki (HW_Elements, GeneralType 1).</param>
/// <param name="Io">Konfiguracja I/O (HW_Elements, GeneralType 2) albo null, gdy projekt jej nie ma.</param>
/// <param name="PlcModel">Nazwa modelu do wyświetlania: jednostka, a gdy jej brak, konfiguracja I/O.</param>
/// <param name="DatabaseVersion">Wersja bazy (ProjectTable ID 1, kolumna LongField) albo null.</param>
/// <param name="SourceFileName">Sama nazwa pliku źródłowego (bez ścieżki).</param>
/// <param name="SourceSha256">SHA-256 pliku źródłowego (hex, wielkie litery).</param>
/// <param name="ImportedAtUtc">Chwila importu (UTC).</param>
/// <param name="VlgenVersion">Wersja narzędzia, które wykonało import.</param>
/// <param name="ZipEntryName">Nazwa wpisu bazy w archiwum .vlp, z którego zaimportowano paczkę.</param>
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

/// <summary>Reguły identyfikatora paczki i nazwy jej pliku.</summary>
public static class ModelPackId
{
    /// <summary>Rozszerzenie pliku paczki.</summary>
    public const string FileExtension = ".vlmodel.json.gz";

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Jednostka (GeneralType 1) i konfiguracja I/O (GeneralType 2) razem identyfikują model: wbudowane I/O ma nazwę
    // zaczynającą się od nazwy jednostki (V350-35 + V350-35-R34), a snap-in ma własną (V-1210 + V200-18-E1).
    /// <summary>Wyznacza identyfikator: samo <paramref name="cpu"/> bez I/O; <paramref name="io"/>, gdy zaczyna się od jednostki; w innym razie <c>Cpu_Io</c>.</summary>
    public static string Compose(string? cpu, string? io)
    {
        var hasCpu = !string.IsNullOrWhiteSpace(cpu);
        var hasIo = !string.IsNullOrWhiteSpace(io);
        if (!hasCpu && !hasIo)
        {
            throw new ArgumentException("Brak modelu jednostki i konfiguracji I/O.");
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

    /// <summary>Nazwa pliku paczki: znaki niedozwolone w nazwie pliku zamienione na <c>_</c>.</summary>
    public static string ToFileName(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(id.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return cleaned + FileExtension;
    }
}
