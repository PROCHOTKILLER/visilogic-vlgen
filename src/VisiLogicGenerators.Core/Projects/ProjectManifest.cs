using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Serialization;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Hardware;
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
    [Description("Ścieżka pliku JSON z definicją podprogramu, względna do katalogu manifestu (dozwolone ..\\) albo bezwzględna lokalna z literą dysku; ścieżki sieciowe (\\\\host\\udział, //host) i urządzeń (\\\\?\\, \\\\.\\, CON, NUL, COM1...) są odrzucane.")]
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
[Description("Ekrany HMI: nowe ekrany (najwyżej jedno z pól file, ścieżka względna do katalogu manifestu, albo definition, jak plik wejściowy polecenia display) i/lub operations (edycja istniejących ekranów). Wymagane co najmniej jedno z pól file, definition, operations.")]
public sealed class ProjectDisplaysEntry
{
    [Description("Operacje na istniejących ekranach HMI: relabel, rebind, move, resize, style, remove, clone, rename-display. Wykonują się w jednej transakcji z resztą manifestu; elementy i ekrany wskazuje się po ID z inspect --section displays --display i potwierdza polem expect.")]
    public List<HmiOperationDefinition>? Operations { get; set; }

    [Description("Ścieżka pliku JSON z ekranami, względna do katalogu manifestu (dozwolone ..\\) albo bezwzględna lokalna z literą dysku; ścieżki sieciowe (\\\\host\\udział, //host) i urządzeń (\\\\?\\, \\\\.\\, CON, NUL, COM1...) są odrzucane.")]
    public string? File { get; set; }

    [Description("Definicja ekranów wbudowana w manifest.")]
    public HmiDisplayDefinition? Definition { get; set; }
}

/// <summary>Data Tables dodawane jako osobny plik XML: plik JSON albo definicja wbudowana.</summary>
[Description("Data Tables: dokładnie jedno z pól file (ścieżka względna do katalogu manifestu) albo definition (jak plik wejściowy polecenia datatable). Wynik trafia do osobnego pliku XML do importu w VisiLogic.")]
public sealed class ProjectDataTablesEntry
{
    [Description("Ścieżka pliku JSON z tabelami, względna do katalogu manifestu (dozwolone ..\\) albo bezwzględna lokalna z literą dysku; ścieżki sieciowe (\\\\host\\udział, //host) i urządzeń (\\\\?\\, \\\\.\\, CON, NUL, COM1...) są odrzucane.")]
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
[Description("Trend: nazwa, okres próbkowania, liczba punktów historii, bit kasowania historii MB i krzywe.")]
public sealed class ProjectTrendDefinition
{
    [Description("Nazwa trendu (unikalna, maks. 50 znaków); odwołuje się do niej pole 'trend' elementu ekranu.")]
    public string? Name { get; set; }

    [Description("Okres próbkowania w jednostkach 0,1 s, 1..36000.")]
    public int? SamplingInterval { get; set; }

    [Description("Liczba punktów historii na krzywą, minimum 50.")]
    public int? HistoryPoints { get; set; }

    [Description("Bit MB kasowania historii trendu (kolumna VisiLogic Trends.EraseHistoryOpAddress), np. 'MB 120'. Zastępuje przestarzałe pole 'run'.")]
    public string? EraseHistory { get; set; }

    [Description("Przestarzały alias pola eraseHistory (bit MB kasowania historii); używaj eraseHistory.")]
    public string? Run { get; set; }

    [Description("Opcjonalny operand MI opisu trendu (Trends.DescriptionOperandType/Address), np. 'MI 112'; pominięty = 0/0 jak dotąd.")]
    public string? DescriptionOperand { get; set; }

    [Description("Od 1 do 8 krzywych.")]
    public List<ProjectCurveDefinition>? Curves { get; set; }
}

/// <summary>Moduł rozszerzeń na szynie EX-A2X: dodanie albo zamiana (<c>model</c>) lub usunięcie (<c>remove</c>).</summary>
[Description("Moduł rozszerzeń w pozycji szyny 1..8: dokładnie jedno z pól model (dodaje albo zamienia moduł) albo remove (usuwa moduł).")]
public sealed class ProjectHardwareModuleDefinition
{
    [Description("Pozycja modułu na szynie rozszerzeń, 1..8; w manifeście unikalna.")]
    public int? Position { get; set; }

    [Description("Model modułu z katalogu sprzętu (vlgen hardware list --type module), np. 'IO-DI8-TO8'; zgodny z jednostką projektu.")]
    public string? Model { get; set; }

    [Description("true usuwa moduł z pozycji (razem z jego przypisaniami Memory Linked); wyklucza pole model.")]
    public bool? Remove { get; set; }
}

/// <summary>Przypisanie operandów do kanału Memory Linked IO (np. wejście analogowe, licznik HSC).</summary>
[Description("Przypisanie Memory Linked IO: kanał (pozycja i IOGeneralIndex z ini elementu), tryb, operandy, filtr i jednostki; albo remove usuwające przypisanie kanału.")]
public sealed class ProjectHardwareMemoryLinkedDefinition
{
    [Description("Element: 0 = konfiguracja I/O (HW_Elements typ 2), 1..8 = moduł rozszerzeń w pozycji szyny (stan po zmianach z sekcji modules).")]
    public int? Position { get; set; }

    [Description("Numer kanału IOGeneralIndex z pliku ini elementu (vlgen hardware show <model>).")]
    public int? IoGeneralIndex { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Tryb kanału: kod liczbowy (IOType) albo nazwa znana vlgen, np. '4-20mA'; musi należeć do opcji kanału. Wymagany bez remove.")]
    public string? Mode { get; set; }

    [Description("Adresy operandów, np. ['MI 10']; liczba równa liczbie operandów kanału, typ zgodny ze slotem. Wymagane bez remove.")]
    public List<string>? Operands { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Filtr wejścia analogowego: 0..3 albo 'medium'; tylko dla kanałów analogowych wymagających filtra.")]
    public string? Filter { get; set; }

    [Description("Jednostki (liczba całkowita >= 0); tylko dla kanałów wymagających jednostek.")]
    public int? Units { get; set; }

    [Description("true usuwa przypisanie kanału; wyklucza pola mode, operands, filter i units.")]
    public bool? Remove { get; set; }
}

/// <summary>Sekcja sprzętu manifestu: konfiguracja I/O, moduły rozszerzeń i przypisania Memory Linked IO.</summary>
[Description("Sprzęt projektu: konfiguracja I/O jednostki (ioConfiguration), moduły rozszerzeń (modules) i przypisania Memory Linked IO (memoryLinked). Kolejność zmian: konfiguracja I/O, moduły, przypisania.")]
public sealed class ProjectHardwareDefinition
{
    [Description("Model konfiguracji I/O z katalogu sprzętu (vlgen hardware list --type io), np. 'V350-35-RA22'; zgodny z jednostką projektu. Projekt bez snap-in (np. V-570 z '--new V-570 --io V200-18-E3B') dostaje konfigurację dodaną; błąd PRJ069 dotyczy tylko braku jednostki.")]
    public string? IoConfiguration { get; set; }

    [Description("Moduły rozszerzeń: dodawanie, zamiana i usuwanie w pozycjach 1..8.")]
    public List<ProjectHardwareModuleDefinition>? Modules { get; set; }

    [Description("Przypisania operandów do kanałów Memory Linked IO konfiguracji I/O (position 0) i modułów (position 1..8).")]
    public List<ProjectHardwareMemoryLinkedDefinition>? MemoryLinked { get; set; }
}

/// <summary>Zwalidowany moduł: <see cref="Model"/> null oznacza usunięcie.</summary>
public sealed record ResolvedHardwareModule(int Position, string? Model);

/// <summary>Zwalidowany operand przypisania Memory Linked IO.</summary>
public sealed record ResolvedHardwareOperand(int TypeCode, string TypeName, int Address);

/// <summary>
/// Zwalidowane przypisanie Memory Linked IO; <see cref="Remove"/> true to usunięcie przypisania (pozostałe pola puste).
/// <see cref="Mode"/> to tekst z manifestu (kod liczbowy albo nazwa) rozstrzygany przez planer względem kanału.
/// </summary>
public sealed record ResolvedHardwareMemoryLinked(
    int Position,
    int IoGeneralIndex,
    bool Remove,
    string? Mode,
    IReadOnlyList<ResolvedHardwareOperand> Operands,
    int? Filter,
    int? Units);

/// <summary>Zwalidowana sekcja sprzętu; pozycje i zgodność z katalogiem sprawdza planer.</summary>
public sealed record ResolvedHardware(
    string? IoConfiguration,
    IReadOnlyList<ResolvedHardwareModule> Modules,
    IReadOnlyList<ResolvedHardwareMemoryLinked> MemoryLinked);

/// <summary>Zwalidowana krzywa trendu.</summary>
public sealed record ResolvedCurve(string Name, int OperandAddress, int Min, int Max, int Color);

/// <summary>Zwalidowany trend.</summary>
/// <remarks><see cref="UsesLegacyRunKey"/> true, gdy bit kasowania podano przestarzałym polem 'run'; <see cref="DescriptionAddress"/> to opcjonalny MI opisu.</remarks>
public sealed record ResolvedTrend(
    string Name,
    int SamplingInterval,
    int HistoryPoints,
    int EraseHistoryAddress,
    IReadOnlyList<ResolvedCurve> Curves,
    int? DescriptionAddress = null,
    bool UsesLegacyRunKey = false);

/// <summary>Zwalidowany operand manifestu (<see cref="PowerUp"/> null = bez zmiany power-up).</summary>
public sealed record ResolvedOperand(int TypeCode, int Address, string TypeName, string Description, decimal? PowerUp);

/// <summary>Szczeble dopisywane do podprogramu <see cref="Subroutine"/> (nazwa istniejąca lub nowa).</summary>
public sealed record ResolvedAppend(string Subroutine, VlxSubroutineSpec Spec);

/// <summary>Ekrany z manifestu; <see cref="TrendNames"/> ma tyle list, ile ekranów, a każda tyle pozycji, ile elementów ekranu.</summary>
/// <remarks>Manifest z samymi operacjami edycji ma puste <see cref="Specs"/> i <see cref="TrendNames"/>.</remarks>
public sealed record ResolvedDisplays(
    IReadOnlyList<HmiDisplaySpec> Specs,
    IReadOnlyList<IReadOnlyList<string?>> TrendNames,
    HmiScreen Screen,
    bool ScreenDeclared,
    IReadOnlyList<ResolvedHmiOperation>? Operations = null);

/// <summary>Manifest po walidacji, gotowy dla <see cref="ProjectPlanner"/>.</summary>
public sealed record ResolvedProjectManifest(
    IReadOnlyList<ResolvedOperand> Operands,
    IReadOnlyList<VlxSubroutineSpec> Subroutines,
    IReadOnlyList<ResolvedAppend> Append,
    ResolvedDisplays? Displays,
    IReadOnlyList<ResolvedTrend> Trends,
    IReadOnlyList<DataTableSpec> DataTables,
    int TrendHistoryLimit,
    IReadOnlyList<ResolvedLadderEntry> Ladder,
    ResolvedHardware? Hardware = null)
{
    /// <summary>Manifest bez żadnych zmian; punkt wyjścia dla manifestu składanego z opcji wiersza poleceń (np. <c>--io</c>).</summary>
    public static ResolvedProjectManifest Empty { get; } = new([], [], [], null, [], [], ProjectManifest.DefaultTrendHistoryLimit, []);

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Opcja --io dopisuje konfigurację I/O do manifestu tak, jakby stała w sekcji hardware.ioConfiguration: bez sekcji powstaje
    // sekcja z samą konfiguracją, sekcja bez ioConfiguration jest uzupełniana, a ta sama wartość (bez rozróżniania wielkości liter)
    // niczego nie zmienia.
    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Inna wartość niż w manifeście to sprzeczność, której nie wolno rozstrzygać po cichu: rzuca InvalidOperationException,
    // a polecenie zamienia go na błąd użycia.
    /// <summary>Zwraca manifest z konfiguracją I/O <paramref name="ioConfiguration"/> w sekcji hardware.</summary>
    public ResolvedProjectManifest WithIoConfiguration(string ioConfiguration)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ioConfiguration);
        var model = ioConfiguration.Trim();
        if (Hardware is null)
        {
            return this with { Hardware = new ResolvedHardware(model, [], []) };
        }

        if (Hardware.IoConfiguration is null)
        {
            return this with { Hardware = Hardware with { IoConfiguration = model } };
        }

        if (string.Equals(Hardware.IoConfiguration, model, StringComparison.OrdinalIgnoreCase))
        {
            return this;
        }

        throw new InvalidOperationException(
            $"Opcja --io '{model}' jest sprzeczna z hardware.ioConfiguration '{Hardware.IoConfiguration}' w manifeście.");
    }
}

/// <summary>Plik wejściowy polecenia <c>vlgen project</c>: zmiany dopisywane do projektu .vlp.</summary>
[Description("Manifest polecenia vlgen project: operandy, nowe podprogramy, szczeble dopisywane, edycja drabinki istniejących podprogramów, ekrany HMI, trendy, Data Tables i sprzęt (hardware: konfiguracja I/O, moduły rozszerzeń, Memory Linked IO). Wszystkie sekcje są opcjonalne, ale manifest nie może być pusty. Ścieżki 'file' są względne do katalogu manifestu.")]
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

    [Description("Sprzęt: zmiana konfiguracji I/O, modułów rozszerzeń EX-A2X i przypisań Memory Linked IO (tabele HW_Elements, HW_Elements_Operands). Wymaga katalogu sprzętu (templates\\hwcfg).")]
    public ProjectHardwareDefinition? Hardware { get; set; }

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
        var hardware = ResolveHardware(errors);

        var limit = TrendHistoryLimit ?? DefaultTrendHistoryLimit;
        if (limit < 1)
        {
            errors.Add("trendHistoryLimit", "limit musi być dodatni");
        }

        if (operands.Count == 0 && subroutines.Count == 0 && append.Count == 0 && ladder.Count == 0 && displays is null && trends.Count == 0 && dataTables.Count == 0 && hardware is null)
        {
            errors.Add("manifest", "pusty manifest (oczekiwano co najmniej jednej sekcji: operands, subroutines, append, ladder, displays, trends, dataTables, hardware)");
        }

        errors.ThrowIfAny(source);
        return new ResolvedProjectManifest(operands, subroutines, append, displays, trends, dataTables, limit, ladder, hardware);
    }

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Ścieżki sieciowe i urządzeń są odrzucane przed otwarciem pliku (także w --dry-run); DefinitionException
    // z lokalizacją "file" łapie wywołujący i przenosi przez Merge do wspólnej listy z prefiksem sekcji.
    private static string FullPath(string baseDirectory, string file) =>
        InputFilePaths.ResolveRelative(baseDirectory, file, "file");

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
        var operations = HmiEditManifestResolver.Resolve(Displays.Operations, errors);
        var hasSource = !string.IsNullOrWhiteSpace(Displays.File) || Displays.Definition is not null;
        if (!hasSource)
        {
            // [INTENCJA I POWÓD DZIAŁANIA]
            // Sekcja z samymi operacjami edycji nie dodaje ekranów: Specs puste, rozdzielczość domyślna (planer bierze ją z modelu panelu).
            if (Displays.Operations is null)
            {
                errors.Add(location, "podaj co najmniej jedno z pól 'file', 'definition' albo 'operations'");
                return null;
            }

            return new ResolvedDisplays([], [], HmiScreen.Default, false, operations);
        }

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
            return new ResolvedDisplays(specs, trendNames, definition.EffectiveScreen, definition.HasScreen, operations);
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

        // [INTENCJA I POWÓD DZIAŁANIA] Dokładnie jedno z pól: 'eraseHistory' albo jego przestarzały alias 'run'.
        var erase = 0;
        var hasErase = entry.EraseHistory is not null;
        var hasRun = entry.Run is not null;
        var usesLegacy = !hasErase && hasRun;
        if (hasErase && hasRun)
        {
            errors.Add(location, "podaj tylko 'eraseHistory' (pole 'run' to jego przestarzały alias)");
        }
        else if (!hasErase && !hasRun)
        {
            errors.Add(location, "'eraseHistory' jest wymagane");
        }
        else
        {
            var fieldName = hasErase ? "eraseHistory" : "run";
            if (!OperandAddress.TryParse(hasErase ? entry.EraseHistory : entry.Run, out var eraseAddress, out var eraseError))
            {
                errors.Add(location, $"pole '{fieldName}': {eraseError}");
            }
            else if (eraseAddress.Type != "MB" || eraseAddress.Index > HmiCodes.MaxOperandAddress)
            {
                errors.Add(location, $"'{fieldName}' musi być bitem MB 0..8191");
            }
            else
            {
                erase = eraseAddress.Index;
            }
        }

        int? descriptionAddress = null;
        if (entry.DescriptionOperand is not null)
        {
            if (!OperandAddress.TryParse(entry.DescriptionOperand, out var descAddress, out var descError))
            {
                errors.Add(location, $"pole 'descriptionOperand': {descError}");
            }
            else if (descAddress.Type != "MI" || descAddress.Index > HmiCodes.MaxOperandAddress)
            {
                errors.Add(location, $"'descriptionOperand' musi być operandem MI 0..{HmiCodes.MaxOperandAddress}");
            }
            else
            {
                descriptionAddress = descAddress.Index;
            }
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
            : new ResolvedTrend(name, entry.SamplingInterval!.Value, entry.HistoryPoints!.Value, erase, curves, descriptionAddress, usesLegacy);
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

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Resolve sprawdza wyłącznie składnię sekcji hardware (wymagane pola, adresy, kody filtra, wykluczanie model/remove).
    // Zakres pozycji, duplikaty pozycji modułów i zgodność z katalogiem sprzętu oraz stanem projektu ocenia planer (PRJ060-PRJ065, PRJ070),
    // bo wymagają katalogu i snapshotu.
    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Sekcja bez żadnego pola (null we wszystkich trzech) jest traktowana jak nieobecna, więc manifest zawierający tylko ją jest pusty.
    private ResolvedHardware? ResolveHardware(DefinitionErrors errors)
    {
        var section = Hardware;
        if (section is null || (section.IoConfiguration is null && section.Modules is null && section.MemoryLinked is null))
        {
            return null;
        }

        string? ioConfiguration = null;
        if (section.IoConfiguration is not null)
        {
            ioConfiguration = section.IoConfiguration.Trim();
            if (ioConfiguration.Length == 0)
            {
                errors.Add("hardware", "pole 'ioConfiguration' jest puste");
                ioConfiguration = null;
            }
        }

        var modules = new List<ResolvedHardwareModule>();
        for (var i = 0; i < (section.Modules?.Count ?? 0); i++)
        {
            var location = $"hardware.modules, pozycja {i + 1}";
            var entry = section.Modules![i];
            if (entry is null)
            {
                errors.Add(location, "pusta pozycja");
                continue;
            }

            var before = errors.Count;
            if (entry.Position is null)
            {
                errors.Add(location, "brak pola 'position'");
            }

            var hasModel = !string.IsNullOrWhiteSpace(entry.Model);
            var remove = entry.Remove == true;
            if (hasModel == remove)
            {
                errors.Add(location, "podaj dokładnie jedno z pól 'model' albo 'remove'");
            }

            if (errors.Count == before)
            {
                modules.Add(new ResolvedHardwareModule(entry.Position!.Value, hasModel ? entry.Model!.Trim() : null));
            }
        }

        var linked = new List<ResolvedHardwareMemoryLinked>();
        var channels = new HashSet<(int, int)>();
        for (var i = 0; i < (section.MemoryLinked?.Count ?? 0); i++)
        {
            var location = $"hardware.memoryLinked, pozycja {i + 1}";
            var entry = section.MemoryLinked![i];
            if (entry is null)
            {
                errors.Add(location, "pusta pozycja");
                continue;
            }

            var resolved = ResolveMemoryLinked(entry, location, errors);
            if (resolved is not null && !channels.Add((resolved.Position, resolved.IoGeneralIndex)))
            {
                errors.Add(location, $"kanał (position {resolved.Position}, ioGeneralIndex {resolved.IoGeneralIndex}) powtarza się w manifeście");
            }
            else if (resolved is not null)
            {
                linked.Add(resolved);
            }
        }

        return new ResolvedHardware(ioConfiguration, modules, linked);
    }

    private static ResolvedHardwareMemoryLinked? ResolveMemoryLinked(ProjectHardwareMemoryLinkedDefinition entry, string location, DefinitionErrors errors)
    {
        var before = errors.Count;
        if (entry.Position is null)
        {
            errors.Add(location, "brak pola 'position'");
        }

        if (entry.IoGeneralIndex is null)
        {
            errors.Add(location, "brak pola 'ioGeneralIndex'");
        }

        if (entry.Remove == true)
        {
            if (!string.IsNullOrWhiteSpace(entry.Mode) || entry.Operands is not null || !string.IsNullOrWhiteSpace(entry.Filter) || entry.Units is not null)
            {
                errors.Add(location, "'remove' wyklucza pola 'mode', 'operands', 'filter' i 'units'");
            }

            return errors.Count > before
                ? null
                : new ResolvedHardwareMemoryLinked(entry.Position!.Value, entry.IoGeneralIndex!.Value, true, null, [], null, null);
        }

        if (string.IsNullOrWhiteSpace(entry.Mode))
        {
            errors.Add(location, "brak pola 'mode' (kod liczbowy albo nazwa trybu)");
        }

        var operands = new List<ResolvedHardwareOperand>();
        if (entry.Operands is null || entry.Operands.Count == 0)
        {
            errors.Add(location, "brak niepustej listy 'operands'");
        }
        else
        {
            for (var n = 0; n < entry.Operands.Count; n++)
            {
                if (!OperandAddress.TryParse(entry.Operands[n], out var address, out var error))
                {
                    errors.Add(location, $"operands[{n + 1}]: {error}");
                }
                else if (!VlxOperandTypes.TryGetCode(address.Type, out var code))
                {
                    errors.Add(location, $"operands[{n + 1}]: nieznany typ operandu '{address.Type}' (dozwolone: {string.Join(", ", VlxOperandTypes.KnownTypes)})");
                }
                else if (address.Index > HmiCodes.MaxOperandAddress)
                {
                    errors.Add(location, $"operands[{n + 1}]: numer operandu poza zakresem 0..{HmiCodes.MaxOperandAddress}");
                }
                else
                {
                    operands.Add(new ResolvedHardwareOperand(code, address.Type, address.Index));
                }
            }
        }

        int? filter = null;
        if (!string.IsNullOrWhiteSpace(entry.Filter))
        {
            var text = entry.Filter.Trim();
            if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number is >= 0 and <= 3)
            {
                filter = number;
            }
            else if (HardwareOptionCodes.TryParseFilter(text, out var named))
            {
                filter = named;
            }
            else
            {
                errors.Add(location, $"niepoprawny 'filter': '{entry.Filter}' (oczekiwano 0..3 albo 'medium')");
            }
        }

        if (entry.Units is < 0)
        {
            errors.Add(location, "'units' musi być liczbą całkowitą >= 0");
        }

        return errors.Count > before
            ? null
            : new ResolvedHardwareMemoryLinked(entry.Position!.Value, entry.IoGeneralIndex!.Value, false, entry.Mode!.Trim(), operands, filter, entry.Units);
    }
}
