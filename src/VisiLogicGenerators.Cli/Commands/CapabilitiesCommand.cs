using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Projects.Scaffold;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary><c>vlgen capabilities</c>: opis możliwości narzędzia i stanu środowiska dla agenta AI.</summary>
internal static class CapabilitiesCommand
{
    private sealed record TemplateInfo(string File, string? UsedBy, bool Required);

    private sealed record CommandInfo(string Name, string Usage, string Description, bool SupportsDryRun, string? InputSchema);

    // [ARCHITEKTURA I ADR]
    // Lista szablonów odpowiada plikom faktycznie ładowanym w kodzie. template_data_table.xml i binarytext_propertybag.bin
    // leżą w katalogu templates\, ale żaden generator ich nie czyta (UsedBy = null).
    private static readonly TemplateInfo[] Templates =
    [
        new("template_operands.csv", "operands", false),
        new("template.vlx", "subroutine", true),
        new("template_hmi_buffer.udb", "display", true),
        new("numeric_propertybag.bin", "display", false),
        new("bargraph_propertybag.bin", "display", false),
        new("tank_propertybag.bin", "display", false),
        new("gauge_propertybag.bin", "display", false),
        new("trend_propertybag.bin", "display", false),
        new("binarytext_propertybag.bin", null, false),
        new("template_data_table.xml", null, false),
    ];

    private static readonly CommandInfo[] Commands =
    [
        new(
            "operands",
            "operands --output <plik.csv> [--input <def.json>] [--scan <plik.vlx|katalog>] [--auto-name] [--template <szablon.csv>]",
            "Arkusz operandów (CP1250, 8192 adresy); opisy z JSON, uzupełnienie ze skanu .vlx.",
            true,
            "operands"),
        new(
            "subroutine",
            "subroutine --input <def.json> --output <plik.vlx> [--template <szablon.vlx>]",
            "Podprogram LAD (.vlx); szczebel może zawierać grupy OR (element 'parallel' z 'branches', gałęzie z samych 'contact'/'compare') i wiele wyjść równoległych ('outputs').",
            true,
            "subroutine"),
        new(
            "datatable",
            "datatable --input <def.json|dane.csv> --output <plik.xml> [--name <nazwa>] [--rows <n>] [--part-of-project] [--read-only]",
            "Data Tables (XML); opcje --name, --rows, --part-of-project i --read-only dotyczą wejścia CSV.",
            true,
            "datatable"),
        new(
            "display",
            "display --input <def.json> --output <plik.vld> [--templates <katalog>]",
            "Ekrany HMI (.vld).",
            true,
            "display"),
        new(
            "project",
            "project [--manifest <m.json>] (--base <projekt.vlp> | --template <pusty.vlp> | --new <model>) --output <nowy.vlp> [--sign auto|com|none] [--templates <katalog>] [--force]",
            "Dopisanie operandów, podprogramów, szczebli, ekranów HMI, trendów i Data Tables oraz edycja istniejącej drabinki (sekcja ladder: usuwanie, przenoszenie, wstawianie, zastępowanie szczebli, zmiana pojedynczych elementów, add-parallel: gałąź równoległa OR do styków) w kopii projektu .vlp; po zapisie weryfikacja PRJ1xx. Opcja --new <model> tworzy projekt od zera z paczki modelu (Id, Cpu lub Io z sekcji models); --manifest jest wtedy opcjonalny (bez niego powstaje sam pusty projekt), a niepełny schemat modelu daje błąd PRJ036; --dry-run z --new nie buduje bazy.",
            true,
            "project"),
        new(
            "model import",
            "model import --file <pusty.vlp|.udb> [--output <katalog>] [--id <Id>] [--force]",
            "Import paczki modelu (schemat Jet i dane startowe) z pustego projektu VisiLogic do <templates>\\models; po zapisie samosprawdzenie (budowa bazy z paczki, ponowny import i porównanie; różnice MOD010, kod wyjścia 3).",
            false,
            null),
        new(
            "model list",
            "model list",
            "Lista paczek modeli dostępnych dla project --new (Id, Cpu, Io, wersja bazy, obsługa manifestu).",
            false,
            null),
        new(
            "verify",
            "verify <vlx|datatable|display|operands|project> --file <plik> [--max-jumps <n>] [--screen <SZERxWYS>]",
            "Walidacja wygenerowanych plików; kod wyjścia 3 przy błędach.",
            false,
            null),
        new(
            "inspect",
            "inspect --file <plik.vlp|.vlx|.vld|.udb> [--section hardware,subroutines,operands,displays,trends,tables,ladder] [--subroutine <nazwa>]",
            "Odczyt struktury projektu VisiLogic (tylko odczyt): sprzęt, podprogramy, operandy, ekrany, trendy, tabele; sekcja ladder (poza 'all') opisuje szczeble i elementy, a --subroutine ogranicza ją do jednej funkcji.",
            false,
            null),
        new("schema", "schema <operands|subroutine|datatable|display|project>", "JSON Schema pliku wejściowego generatora.", false, null),
        new("capabilities", "capabilities", "Opis możliwości narzędzia i stanu środowiska.", false, null),
    ];

    public static ToolResult Run(CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var result = new ToolResult("capabilities");
        var architecture = Environment.Is64BitProcess ? "x64" : "x86";
        var databaseAvailable = !Environment.Is64BitProcess;

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // W procesie x64 ResolveProvider rzuca wyjątek, a capabilities ma pozostać czytelne dla agenta:
        // raportujemy jedyny dozwolony provider (Jet 4.0), registered = false i brak dostępu do baz.
        var provider = databaseAvailable ? context.Database.ResolveProvider() : VisiLogicDatabaseOptions.JetProvider;

        // Sprawdzenie rejestru providera nie może przerwać opisu środowiska: błąd jest ostrzeżeniem, a registered = false.
        var registered = false;
        try
        {
            registered = databaseAvailable && VisiLogicDatabaseOptions.IsProviderRegistered(provider);
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or IOException
                                       or System.Security.SecurityException or PlatformNotSupportedException)
        {
            result.Issues.Add(new ToolIssue(
                ToolIssueSeverity.Warning,
                CliIssueCodes.ProviderCheckFailed,
                $"Nie udało się sprawdzić providera {provider}: {ex.Message}"));
        }

        var templateNodes = new JsonArray();
        var missingRequired = new List<string>();
        foreach (var template in Templates)
        {
            var present = File.Exists(Path.Combine(context.TemplatesDirectory, template.File));
            if (template.Required && !present)
            {
                missingRequired.Add(template.File);
            }

            templateNodes.Add(new JsonObject
            {
                ["file"] = template.File,
                ["usedBy"] = template.UsedBy,
                ["required"] = template.Required,
                ["present"] = present,
            });
        }

        var commandNodes = new JsonArray();
        foreach (var command in Commands)
        {
            commandNodes.Add(new JsonObject
            {
                ["name"] = command.Name,
                ["usage"] = command.Usage,
                ["description"] = command.Description,
                ["supportsDryRun"] = command.SupportsDryRun,
                ["inputSchema"] = command.InputSchema,
            });
        }

        var schemaNodes = new JsonArray();
        foreach (var name in DefinitionSchemas.Names)
        {
            schemaNodes.Add(name);
        }

        var generalCodes = new JsonArray();
        foreach (var code in GeneralIssueCodes())
        {
            generalCodes.Add(code);
        }

        var screenNodes = new JsonArray();
        foreach (var screen in HmiScreen.Known)
        {
            screenNodes.Add(screen.ToString());
        }

        var modelNodes = new JsonArray();
        try
        {
            foreach (var pack in new ModelPackCatalog(context.ModelsDirectory).List().Packs)
            {
                modelNodes.Add(new JsonObject
                {
                    ["id"] = pack.Id,
                    ["cpu"] = pack.Cpu,
                    ["io"] = pack.Io,
                    ["databaseVersion"] = pack.DatabaseVersion,
                    ["manifestSupported"] = pack.ManifestSupported,
                });
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Nieczytelny katalog modeli nie może przerwać opisu środowiska: sekcja models zostaje pusta, a przyczyna idzie w ostrzeżeniu.
            result.Issues.Add(new ToolIssue(
                ToolIssueSeverity.Warning,
                ModelIssueCodes.PackUnreadable,
                $"Nie udało się odczytać katalogu modeli {context.ModelsDirectory}: {ex.Message}"));
        }

        result.Data = new JsonObject
        {
            ["architecture"] = architecture,
            ["provider"] = new JsonObject { ["name"] = provider, ["registered"] = registered },
            ["databaseAccess"] = new JsonObject
            {
                ["available"] = databaseAvailable,
                ["note"] = databaseAvailable
                    ? "Zapis i odczyt baz VisiLogic dostępny (proces x86, Jet 4.0)."
                    : "Zapis i odczyt baz VisiLogic niedostępny: proces x64; użyj vlgen-x86-portable\\vlgen.exe (Jet 4.0 istnieje tylko w procesie 32-bit).",
            },
            ["templatesDirectory"] = context.TemplatesDirectory,
            ["templates"] = templateNodes,
            ["modelsDirectory"] = context.ModelsDirectory,
            ["models"] = modelNodes,
            ["commands"] = commandNodes,
            ["schemas"] = schemaNodes,
            ["hmiScreens"] = screenNodes,
            ["exitCodes"] = new JsonObject
            {
                ["0"] = "Sukces.",
                ["1"] = "Błędne użycie polecenia lub opcji.",
                ["3"] = "Błąd wykonania, nieprawidłowe dane wejściowe albo weryfikacja zakończona błędami.",
            },
            ["issueCodes"] = new JsonObject
            {
                ["general"] = generalCodes,
                ["verifierPrefixes"] = new JsonArray("VLX", "VLD", "DT", "OP", "INS", "PRJ", "MOD"),
                ["note"] = "Weryfikatory używają kodów z prefiksami VLXnnn (vlx), VLDnnn (display), DTnnn (datatable) i OPnnn (operands); polecenie inspect używa INS001-INS004; polecenie project i verify project używają PRJ010-PRJ040 (w trybie --template: PRJ033 więcej niż jeden ekran startowy, PRJ034 ekran startowy szablonu nie jest pusty, PRJ035 informacja o usuniętych pustych szczeblach szablonu; pole startup przejmuje pusty ekran startowy szablonu) oraz PRJ050-PRJ058 (planowanie i zapis; PRJ050-PRJ058 dotyczą edycji drabinki: niezgodny komentarz lub numer szczebla, konflikt operacji, chroniony Return Strip, szczebel z etykietą, brak elementu, nieobsługiwana edycja elementu, w tym add-parallel, gdy gałąź nie mieści się w zakresie, zakres zawiera niedozwolone elementy lub gałąź zderza się z innymi elementami, niezgodna klasa operandu, rebind bez trafień, funkcja nieedytowalna) oraz PRJ100-PRJ124 (weryfikacja; PRJ114 ekran bez wiersza DLU albo z elementami HMI i DLU o TopicType innym niż 3, pusty ekran z DLU nieskompilowanym jest dozwolony; PRJ122 podpis niezgodny ze wzorem lub CRC, PRJ123 podpis sprawdzony bez CRC, bo brak COM, PRJ124 dwa elementy w tym samym polu siatki szczebla, PRJ125 ostrzeżenie: pionowa linia złączenia (101) nie styka się z elementem ani linią sąsiedniego rzędu). Kod VLX037 (ostrzeżenie weryfikatora vlx) oznacza to samo dla podprogramu: linia pionowa 101 bez styku; VLX034 dopuszcza rzędy poniżej szyny w szczeblach z liniami 101 (grupy OR 'parallel' i wiele wyjść 'outputs'). Kod PRJ036 (project --new z manifestem): schemat paczki modelu nie zawiera tabel lub kolumn potrzebnych do zapisu manifestu, nic nie zapisano. Kod PRJ037 (ostrzeżenie, project --new bez manifestu): weryfikacja PRJ1xx nie obsługuje schematu modelu (rodzina legacy), pusty projekt odpowiada paczce sprawdzonej przy imporcie; potwierdzenie przez Build All w VisiLogic. Kod PRJ038 (błąd, project): ekrany przygotowane dla większej rozdzielczości (pole screen) niż panel modelu sterownika. Kod PRJ039 (ostrzeżenie, project): rozdzielczość ekranów mniejsza niż panel albo model sterownika bez znanej rozdzielczości, więc ekrany nie zostały w pełni porównane z panelem. Polecenie model używa MOD001 (paczka już istnieje, użyj --force), MOD010 (różnica z samosprawdzenia importu), MOD011 (ostrzeżenie budowy bazy), MOD020 (model bez obsługi manifestu) i MOD030 (nieczytelny plik paczki w katalogu modeli).",
            },
            ["comSigning"] = new JsonObject
            {
                ["available"] = ComFunctionTableCrc.IsAvailable,
                ["note"] = "Podpis projektu (ProjectTable 58) po dodaniu podprogramu wymaga procesu x86 i biblioteki UnUtGlb1 z VisiLogic; bez niej project eksportuje nowe podprogramy do plików .vlx.",
            },
            ["resultSchemaVersion"] = ToolResult.SchemaVersion,
        };

        // Tryb tekstowy: czytelne podsumowanie zamiast surowego JSON.
        result.Messages.Add($"vlgen {ToolVersion.Current}");
        result.Messages.Add($"Architektura procesu: {architecture}");
        result.Messages.Add($"Provider baz: {provider} ({(registered ? "zainstalowany" : "niezainstalowany")})");
        if (!databaseAvailable)
        {
            result.Messages.Add("Zapis i odczyt baz VisiLogic niedostępny w procesie x64; użyj vlgen-x86-portable\\vlgen.exe.");
        }

        result.Messages.Add(
            missingRequired.Count == 0
                ? $"Szablony: komplet wymaganych w {context.TemplatesDirectory}"
                : $"Brakujące wymagane szablony w {context.TemplatesDirectory}: {string.Join(", ", missingRequired)}");
        result.Messages.Add(
            $"Polecenia: {string.Join(", ", Commands.Select(c => c.Name))}; wersja schematu wyniku: {ToolResult.SchemaVersion.ToString(CultureInfo.InvariantCulture)}");
        return result;
    }

    // Kody ogólne to publiczne stałe ToolIssueCodes (odczyt refleksją, by lista nie rozjechała się z Core).
    private static IEnumerable<string> GeneralIssueCodes() =>
        typeof(ToolIssueCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Append(CliIssueCodes.ProviderCheckFailed)
            .Append(CliIssueCodes.UnsupportedArchitecture);
}
