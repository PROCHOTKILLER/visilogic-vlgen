using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Serialization;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Operands;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Operand dodawany do projektu albo uzupełniany o opis i wartość początkową.</summary>
[Description("Operand projektu: adres, opis i opcjonalna wartość początkowa (power-up).")]
public sealed class ProjectOperandDefinition
{
    [Description("Adres operandu: typ MB, MI, ML, MF, MDW, SB, SI, SL, SDW, I, O, T lub C i numer 0..8191, np. 'MB 100'.")]
    public string? Address { get; set; }

    [Description("Opis operandu, maks. 50 znaków. Istniejący operand dostaje nowy opis.")]
    public string? Description { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Wartość początkowa (power-up): liczba; dla bitu 0, 1 albo 2 (MB SET). Brak pola nie zmienia power-up.")]
    public string? PowerUp { get; set; }
}

/// <summary>Nowy podprogram: plik JSON albo definicja wbudowana (dokładnie jedno z pól).</summary>
[Description("Nowy podprogram: dokładnie jedno z pól file (ścieżka względem katalogu manifestu) albo definition (jak plik wejściowy polecenia subroutine).")]
public sealed class ProjectSubroutineEntry
{
    [Description("Ścieżka pliku JSON z definicją podprogramu, względna do katalogu manifestu.")]
    public string? File { get; set; }

    [Description("Definicja podprogramu wbudowana w manifest.")]
    public SubroutineDefinition? Definition { get; set; }
}

/// <summary>Szczeble dopisywane na końcu istniejącego albo nowego podprogramu (przed Return Strip).</summary>
[Description("Szczeble dopisywane przed Return Strip istniejącego podprogramu albo podprogramu z sekcji subroutines.")]
public sealed class ProjectAppendEntry
{
    [Description("Nazwa podprogramu docelowego (istniejącego w projekcie albo nowego z sekcji subroutines).")]
    public string? Subroutine { get; set; }

    [Description("Opisy operandów użytych w dopisywanych szczeblach (opcjonalne).")]
    public List<SubroutineOperandDefinition>? Operands { get; set; }

    [Description("Niepusta lista szczebli do dopisania.")]
    public List<RungDefinition>? Rungs { get; set; }
}

/// <summary>Ekrany HMI dodawane do projektu: plik JSON albo definicja wbudowana.</summary>
[Description("Ekrany HMI: dokładnie jedno z pól file (ścieżka względna do katalogu manifestu) albo definition (jak plik wejściowy polecenia display).")]
public sealed class ProjectDisplaysEntry
{
    [Description("Ścieżka pliku JSON z ekranami, względna do katalogu manifestu.")]
    public string? File { get; set; }

    [Description("Definicja ekranów wbudowana w manifest.")]
    public HmiDisplayDefinition? Definition { get; set; }
}

/// <summary>Data Tables dodawane jako osobny plik XML: plik JSON albo definicja wbudowana.</summary>
[Description("Data Tables: dokładnie jedno z pól file (ścieżka względna do katalogu manifestu) albo definition (jak plik wejściowy polecenia datatable). Wynik trafia do osobnego pliku XML do importu w VisiLogic.")]
public sealed class ProjectDataTablesEntry
{
    [Description("Ścieżka pliku JSON z tabelami, względna do katalogu manifestu.")]
    public string? File { get; set; }

    [Description("Definicja tabel wbudowana w manifest.")]
    public DataTableDefinition? Definition { get; set; }
}

/// <summary>Krzywa trendu.</summary>
[Description("Krzywa trendu: nazwa, operand MI, zakres wartości i kolor.")]
public sealed class ProjectCurveDefinition
{
    [Description("Nazwa krzywej, maks. 50 znaków.")]
    public string? Name { get; set; }

    [Description("Operand MI rysowany na krzywej, np. 'MI 10'.")]
    public string? Operand { get; set; }

    [Description("Dolna granica osi wartości (liczba całkowita, domyślnie 0).")]
    public int? Min { get; set; }

    [Description("Górna granica osi wartości (liczba całkowita, domyślnie 1000); musi być większa od min.")]
    public int? Max { get; set; }

    [Description("Indeks koloru z palety VisiLogic 0..255 (domyślnie numer krzywej minus 1).")]
    public int? Color { get; set; }
}

/// <summary>Trend (rejestrator wartości) z 1..8 krzywymi.</summary>
[Description("Trend: nazwa, okres próbkowania, liczba punktów historii, bit startu MB i krzywe.")]
public sealed class ProjectTrendDefinition
{
    [Description("Nazwa trendu (unikalna, maks. 50 znaków); odwołuje się do niej pole 'trend' elementu ekranu.")]
    public string? Name { get; set; }

    [Description("Okres próbkowania w jednostkach 0,1 s, 1..36000.")]
    public int? SamplingInterval { get; set; }

    [Description("Liczba punktów historii na krzywą, minimum 50.")]
    public int? HistoryPoints { get; set; }

    [Description("Bit MB startu zapisu (zbocze 0->1 startuje zapis i czyści historię), np. 'MB 120'.")]
    public string? Run { get; set; }

    [Description("Od 1 do 8 krzywych.")]
    public List<ProjectCurveDefinition>? Curves { get; set; }
}

/// <summary>Zwalidowana krzywa trendu.</summary>
public sealed record ResolvedCurve(string Name, int OperandAddress, int Min, int Max, int Color);

/// <summary>Zwalidowany trend.</summary>
public sealed record ResolvedTrend(string Name, int SamplingInterval, int HistoryPoints, int RunAddress, IReadOnlyList<ResolvedCurve> Curves);

/// <summary>Zwalidowany operand manifestu (<see cref="PowerUp"/> null = bez zmiany power-up).</summary>
public sealed record ResolvedOperand(int TypeCode, int Address, string TypeName, string Description, decimal? PowerUp);

/// <summary>Szczeble dopisywane do podprogramu <see cref="Subroutine"/> (nazwa istniejąca lub nowa).</summary>
public sealed record ResolvedAppend(string Subroutine, VlxSubroutineSpec Spec);

/// <summary>Ekrany z manifestu; <see cref="TrendNames"/> ma tyle list, ile ekranów, a każda tyle pozycji, ile elementów ekranu.</summary>
public sealed record ResolvedDisplays(IReadOnlyList<HmiDisplaySpec> Specs, IReadOnlyList<IReadOnlyList<string?>> TrendNames, HmiScreen Screen, bool ScreenDeclared);

/// <summary>Manifest po walidacji, gotowy dla <see cref="ProjectPlanner"/>.</summary>
public sealed record ResolvedProjectManifest(
    IReadOnlyList<ResolvedOperand> Operands,
    IReadOnlyList<VlxSubroutineSpec> Subroutines,
    IReadOnlyList<ResolvedAppend> Append,
    ResolvedDisplays? Displays,
    IReadOnlyList<ResolvedTrend> Trends,
    IReadOnlyList<DataTableSpec> DataTables,
    int TrendHistoryLimit,
    IReadOnlyList<ResolvedLadderEntry> Ladder);

/// <summary>Plik wejściowy polecenia <c>vlgen project</c>: zmiany dopisywane do projektu .vlp.</summary>
[Description("Manifest polecenia vlgen project: operandy, nowe podprogramy, szczeble dopisywane, edycja drabinki istniejących podprogramów, ekrany HMI, trendy i Data Tables. Wszystkie sekcje są opcjonalne, ale manifest nie może być pusty. Ścieżki 'file' są względne do katalogu manifestu.")]
public sealed class ProjectManifest
{
    public const int DefaultTrendHistoryLimit = 11520;
    public const int MaxNameLength = 50;
    public const int MaxCurves = 8;
    public const int MaxSamplingInterval = 36000;
    public const int MinHistoryPoints = 50;

    [Description("Operandy do dodania lub uzupełnienia (opis, power-up).")]
    public List<ProjectOperandDefinition>? Operands { get; set; }

    [Description("Nowe podprogramy LAD.")]
    public List<ProjectSubroutineEntry>? Subroutines { get; set; }

    [Description("Szczeble dopisywane do istniejących albo nowych podprogramów.")]
    public List<ProjectAppendEntry>? Append { get; set; }

    [Description("Edycja drabinki istniejących podprogramów: usuwanie, przenoszenie, wstawianie i zamiana szczebli, komentarze, zamiana operandów oraz edycja pojedynczych elementów. Szczeble wskazuje się numerem i komentarzem-strażnikiem.")]
    public List<ProjectLadderEntry>? Ladder { get; set; }

    [Description("Ekrany HMI dodawane do projektu.")]
    public ProjectDisplaysEntry? Displays { get; set; }

    [Description("Trendy dodawane do projektu.")]
    public List<ProjectTrendDefinition>? Trends { get; set; }

    [Description("Data Tables zapisywane do osobnego pliku XML.")]
    public ProjectDataTablesEntry? DataTables { get; set; }

    [Description("Limit sumy 'punkty historii x liczba krzywych' wszystkich trendów projektu; domyślnie 11520 (V350).")]
    public int? TrendHistoryLimit { get; set; }

    public static ProjectManifest Load(string path) => DefinitionJson.Load<ProjectManifest>(path);

    public static ProjectManifest Parse(string json) => DefinitionJson.Parse<ProjectManifest>(json, "manifest");

    /// <summary>Waliduje manifest (błędy zbiorczo z lokalizacją) i wczytuje wskazane pliki względem <paramref name="baseDirectory"/>.</summary>
    public ResolvedProjectManifest Resolve(string baseDirectory, string source = "manifest")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);
        var errors = new DefinitionErrors();

        var operands = ResolveOperands(errors);
        var subroutines = ResolveSubroutines(baseDirectory, errors);
        var append = ResolveAppend(errors);
        var ladder = LadderManifestResolver.Resolve(Ladder, errors);
        var displays = ResolveDisplays(baseDirectory, errors);
        var trends = ResolveTrends(errors);
        var dataTables = ResolveDataTables(baseDirectory, errors);

        var limit = TrendHistoryLimit ?? DefaultTrendHistoryLimit;
        if (limit < 1)
        {
            errors.Add("trendHistoryLimit", "limit musi być dodatni");
        }

        if (operands.Count == 0 && subroutines.Count == 0 && append.Count == 0 && ladder.Count == 0 && displays is null && trends.Count == 0 && dataTables.Count == 0)
        {
            errors.Add("manifest", "pusty manifest (oczekiwano co najmniej jednej sekcji: operands, subroutines, append, ladder, displays, trends, dataTables)");
        }

        errors.ThrowIfAny(source);
        return new ResolvedProjectManifest(operands, subroutines, append, displays, trends, dataTables, limit, ladder);
    }

    private static string FullPath(string baseDirectory, string file) => Path.GetFullPath(Path.Combine(baseDirectory, file));

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Błędy zagnieżdżonych definicji (podprogram, ekrany, tabele) są przenoszone do wspólnej listy z prefiksem sekcji,
    // dzięki czemu agent dostaje komplet uwag za jednym razem.
    private static void Merge(DefinitionErrors errors, string prefix, DefinitionException exception)
    {
        foreach (var issue in exception.Issues)
        {
            errors.Add(string.IsNullOrEmpty(issue.Location) ? prefix : $"{prefix}, {issue.Location}", issue.Message);
        }
    }

    private static bool ExactlyOne(string? file, object? definition, string location, DefinitionErrors errors)
    {
        var hasFile = !string.IsNullOrWhiteSpace(file);
        if (hasFile == (definition is not null))
        {
            errors.Add(location, "podaj dokładnie jedno z pól 'file' albo 'definition'");
            return false;
        }

        return true;
    }

    private List<ResolvedOperand> ResolveOperands(DefinitionErrors errors)
    {
        var result = new List<ResolvedOperand>();
        for (var i = 0; i < (Operands?.Count ?? 0); i++)
        {
            var location = $"operands, pozycja {i + 1}";
            var entry = Operands![i];
            if (entry is null)
            {
                errors.Add(location, "pusta pozycja");
                continue;
            }

            if (!OperandAddress.TryParse(entry.Address, out var address, out var error))
            {
                errors.Add(location, error);
                continue;
            }

            if (!VlxOperandTypes.TryGetCode(address.Type, out var code))
            {
                errors.Add(location, $"nieznany typ operandu '{address.Type}' (dozwolone: {string.Join(", ", VlxOperandTypes.KnownTypes)})");
                continue;
            }

            var description = entry.Description?.Trim() ?? string.Empty;
            if (description.Length > OperandsCsvFormat.MaxDescriptionLength)
            {
                errors.Add(location, $"opis dłuższy niż {OperandsCsvFormat.MaxDescriptionLength} znaków");
            }

            decimal? powerUp = null;
            if (!string.IsNullOrWhiteSpace(entry.PowerUp))
            {
                if (!decimal.TryParse(entry.PowerUp.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                {
                    errors.Add(location, $"niepoprawny 'powerUp': '{entry.PowerUp}'");
                }
                else if (VlxOperandTypes.IsBit(address.Type) && value is not (0m or 1m or 2m))
                {
                    errors.Add(location, "'powerUp' bitu musi mieć wartość 0, 1 albo 2 (MB SET)");
                }
                else
                {
                    powerUp = value;
                }
            }

            result.Add(new ResolvedOperand(code, address.Index, address.Type, description, powerUp));
        }

        return result;
    }

    private List<VlxSubroutineSpec> ResolveSubroutines(string baseDirectory, DefinitionErrors errors)
    {
        var result = new List<VlxSubroutineSpec>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < (Subroutines?.Count ?? 0); i++)
        {
            var location = $"subroutines, pozycja {i + 1}";
            var entry = Subroutines![i];
            if (entry is null)
            {
                errors.Add(location, "pusta pozycja");
                continue;
            }

            if (!ExactlyOne(entry.File, entry.Definition, location, errors))
            {
                continue;
            }

            try
            {
                var definition = entry.Definition ?? SubroutineDefinition.Load(FullPath(baseDirectory, entry.File!));
                var spec = definition.Resolve(location);
                if (!names.Add(spec.Name))
                {
                    errors.Add(location, $"nazwa podprogramu '{spec.Name}' powtarza się w manifeście");
                    continue;
                }

                result.Add(spec);
            }
            catch (DefinitionException ex)
            {
                Merge(errors, location, ex);
            }
        }

        return result;
    }

    private List<ResolvedAppend> ResolveAppend(DefinitionErrors errors)
    {
        var result = new List<ResolvedAppend>();
        for (var i = 0; i < (Append?.Count ?? 0); i++)
        {
            var location = $"append, pozycja {i + 1}";
            var entry = Append![i];
            if (entry is null)
            {
                errors.Add(location, "pusta pozycja");
                continue;
            }

            if (string.IsNullOrWhiteSpace(entry.Subroutine))
            {
                errors.Add(location, "brak nazwy podprogramu docelowego ('subroutine')");
                continue;
            }

            try
            {
                var definition = new SubroutineDefinition { Name = entry.Subroutine, Operands = entry.Operands, Rungs = entry.Rungs };
                var spec = definition.Resolve(location);
                result.Add(new ResolvedAppend(spec.Name, spec));
            }
            catch (DefinitionException ex)
            {
                Merge(errors, location, ex);
            }
        }

        return result;
    }

    private ResolvedDisplays? ResolveDisplays(string baseDirectory, DefinitionErrors errors)
    {
        if (Displays is null)
        {
            return null;
        }

        const string location = "displays";
        if (!ExactlyOne(Displays.File, Displays.Definition, location, errors))
        {
            return null;
        }

        try
        {
            var definition = Displays.Definition ?? HmiDisplayDefinition.Load(FullPath(baseDirectory, Displays.File!));
            var specs = definition.Resolve(location);

            // [INTENCJA I POWÓD DZIAŁANIA]
            // Po udanym Resolve liczba i kolejność elementów w specyfikacji odpowiadają definicji 1:1,
            // więc nazwę trendu można odczytać z równoległej listy definicji.
            var trendNames = definition.Displays!
                .Select(d => (IReadOnlyList<string?>)(d?.Elements ?? []).Select(e => string.IsNullOrWhiteSpace(e?.Trend) ? null : e!.Trend!.Trim()).ToList())
                .ToList();
            return new ResolvedDisplays(specs, trendNames, definition.EffectiveScreen, definition.HasScreen);
        }
        catch (DefinitionException ex)
        {
            Merge(errors, location, ex);
            return null;
        }
    }

    private List<ResolvedTrend> ResolveTrends(DefinitionErrors errors)
    {
        var result = new List<ResolvedTrend>();
        for (var i = 0; i < (Trends?.Count ?? 0); i++)
        {
            var location = $"trends, pozycja {i + 1}";
            var entry = Trends![i];
            if (entry is null)
            {
                errors.Add(location, "pusta pozycja");
                continue;
            }

            var trend = ResolveTrend(entry, location, errors);
            if (trend is not null)
            {
                result.Add(trend);
            }
        }

        return result;
    }

    private static ResolvedTrend? ResolveTrend(ProjectTrendDefinition entry, string location, DefinitionErrors errors)
    {
        var before = errors.Count;
        var name = entry.Name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > MaxNameLength || name.Any(char.IsControl))
        {
            errors.Add(location, $"nazwa trendu jest pusta, dłuższa niż {MaxNameLength} znaków albo zawiera znaki sterujące");
        }

        if (entry.SamplingInterval is not (>= 1 and <= MaxSamplingInterval))
        {
            errors.Add(location, $"'samplingInterval' musi być w zakresie 1..{MaxSamplingInterval} (jednostka 0,1 s)");
        }

        if (entry.HistoryPoints is not >= MinHistoryPoints)
        {
            errors.Add(location, $"'historyPoints' musi wynosić co najmniej {MinHistoryPoints}");
        }

        var run = 0;
        if (!OperandAddress.TryParse(entry.Run, out var runAddress, out var runError))
        {
            errors.Add(location, $"pole 'run': {runError}");
        }
        else if (runAddress.Type != "MB" || runAddress.Index > HmiCodes.MaxOperandAddress)
        {
            errors.Add(location, "'run' musi być bitem MB 0..8191");
        }
        else
        {
            run = runAddress.Index;
        }

        var curves = new List<ResolvedCurve>();
        if (entry.Curves is null || entry.Curves.Count is 0 or > MaxCurves)
        {
            errors.Add(location, $"trend wymaga od 1 do {MaxCurves} krzywych ('curves')");
        }
        else
        {
            for (var c = 0; c < entry.Curves.Count; c++)
            {
                var curve = ResolveCurve(entry.Curves[c], c, $"{location}, krzywa {c + 1}", errors);
                if (curve is not null)
                {
                    curves.Add(curve);
                }
            }
        }

        return errors.Count > before
            ? null
            : new ResolvedTrend(name, entry.SamplingInterval!.Value, entry.HistoryPoints!.Value, run, curves);
    }

    private static ResolvedCurve? ResolveCurve(ProjectCurveDefinition? curve, int index, string location, DefinitionErrors errors)
    {
        if (curve is null)
        {
            errors.Add(location, "pusta krzywa");
            return null;
        }

        var before = errors.Count;
        var name = curve.Name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > MaxNameLength || name.Any(char.IsControl))
        {
            errors.Add(location, $"nazwa krzywej jest pusta, dłuższa niż {MaxNameLength} znaków albo zawiera znaki sterujące");
        }

        var operand = 0;
        if (!OperandAddress.TryParse(curve.Operand, out var address, out var error))
        {
            errors.Add(location, $"pole 'operand': {error}");
        }
        else if (address.Type != "MI" || address.Index > HmiCodes.MaxOperandAddress)
        {
            errors.Add(location, "'operand' krzywej musi być operandem MI 0..8191");
        }
        else
        {
            operand = address.Index;
        }

        var min = curve.Min ?? 0;
        var max = curve.Max ?? 1000;
        if (max <= min)
        {
            errors.Add(location, "'max' musi być większe od 'min'");
        }

        var color = curve.Color ?? index;
        if (color is < 0 or > 255)
        {
            errors.Add(location, "'color' musi być indeksem palety 0..255");
        }

        return errors.Count > before ? null : new ResolvedCurve(name, operand, min, max, color);
    }

    private List<DataTableSpec> ResolveDataTables(string baseDirectory, DefinitionErrors errors)
    {
        if (DataTables is null)
        {
            return [];
        }

        const string location = "dataTables";
        if (!ExactlyOne(DataTables.File, DataTables.Definition, location, errors))
        {
            return [];
        }

        try
        {
            var definition = DataTables.Definition ?? DataTableDefinition.Load(FullPath(baseDirectory, DataTables.File!));
            return definition.Resolve(location).ToList();
        }
        catch (DefinitionException ex)
        {
            Merge(errors, location, ex);
            return [];
        }
    }
}
