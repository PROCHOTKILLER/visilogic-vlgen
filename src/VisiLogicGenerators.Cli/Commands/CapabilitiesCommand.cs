using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Hardware;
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
            "project [--manifest <m.json>] (--base <projekt.vlp> | --template <pusty.vlp> | --new <model> [--io <model konfiguracji I/O>]) --output <nowy.vlp> [--sign auto|com|none] [--templates <katalog>] [--force]",
            "Dopisanie operandów, podprogramów, szczebli, ekranów HMI, trendów i Data Tables oraz edycja istniejącej drabinki (sekcja ladder: usuwanie, przenoszenie, wstawianie, zastępowanie szczebli, zmiana pojedynczych elementów, add-parallel: gałąź równoległa OR do styków) oraz sprzęt (sekcja hardware: konfiguracja I/O, moduły rozszerzeń EX-A2X i przypisania Memory Linked IO według katalogu templates\\hwcfg) w kopii projektu .vlp; po zapisie weryfikacja PRJ1xx. Opcja --new <model> tworzy projekt od zera z paczki modelu (Id, Cpu lub Io z sekcji models); --manifest jest wtedy opcjonalny (bez niego powstaje sam pusty projekt), a niepełny schemat modelu daje błąd PRJ036; Opcja --io <model> (tylko z --new) ustawia konfigurację I/O (GeneralType 2) jak hardware.ioConfiguration w manifeście: bez --manifest powstaje manifest z samą sekcją hardware, z manifestem sekcja jest uzupełniana, a inna wartość niż w manifeście to błąd użycia. --dry-run z --new bez manifestu i bez --io nie buduje bazy; z manifestem lub --io buduje bazę w katalogu roboczym i wykonuje plan oraz kontrole sprzętu bez zapisu pliku wynikowego. Podsumowanie wyniku po zapisie (summary.warnings i summary.errors) liczy wszystkie ustalenia planu i weryfikacji, a summary.verifyWarnings tylko ostrzeżenia weryfikacji.",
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
            "hardware list",
            "hardware list [--type all|unit|io|module|other] [--compatible-with <model>] [--catalog <katalog>]",
            "Lista elementów sprzętowych VisiLogic z katalogu templates\\hwcfg (jednostki, konfiguracje I/O, moduły rozszerzeń); --compatible-with ogranicza listę do elementów zgodnych z modelem (heurystyka po PanelFamily i ExpansionsPort).",
            false,
            null),
        new(
            "hardware show",
            "hardware show <model> [--catalog <katalog>]",
            "Szczegóły elementu sprzętowego: porty, wejścia/wyjścia powiązane z pamięcią (rodzaj, opcje, operandy) i zgodne elementy.",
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
            "inspect --file <plik.vlp|.vlx|.vld|.udb> [--section hardware,subroutines,operands,displays,trends,tables,ladder] [--subroutine <nazwa>] [--display <id|nazwa>[,...]]",
            "Odczyt struktury projektu VisiLogic (tylko odczyt): sprzęt, podprogramy, operandy, ekrany, trendy, tabele; sekcja ladder (poza 'all') opisuje szczeble i elementy (z polami stripId i fingerprint, które można wpisać w rungExpect manifestu ladder), a --subroutine ogranicza ją do jednej funkcji; --display (wymaga sekcji displays) zwraca szczegóły elementów wskazanych ekranów (Id albo nazwa).",
            false,
            null),
        new(
            "xref",
            "xref --file <plik.vlp|.vlx|.vld|.udb> --operand \"<typ> <adres>[-<adres>]\" [--operand ...]",
            "Zestawienie użyć operandu (tylko odczyt): opis, power-up, przypisanie sprzętowe, użycia w drabince (podprogram, szczebel, element, pin, dostęp read/write/read-write/call) i w HMI oraz trendach; typy MB SB MI SI ML SL MF SF I O T C MDW SDW, zakres do 8192 adresów.",
            false,
            null),
        new(
            "diff",
            "diff --base <a.vlp> --file <b.vlp> [--section operands,ladder,displays,hardware]",
            "Różnice między dwoma projektami (tylko odczyt, kod 0 także przy różnicach): operandy (dodane, usunięte, zmieniony opis i użycia), drabinka (szczeble po stripId: dodane, usunięte, zmieniona treść z listą linii E|..., komentarze, przesunięcia, podprogramy), ekrany (nazwy i elementy po ID z listą zmienionych pól) oraz sprzęt (elementy i przypisania Memory Linked IO).",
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

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Load nie rzuca wyjątków dla brakującego ani nieczytelnego katalogu; problemy trafiają do licznika i ostrzeżeń,
        // a available = false oznacza brak katalogu (HWC001). Informacje (usterki plików naprawione przez parser) liczą się
        // tylko w polu problems, bez ustaleń, żeby nie zaśmiecać każdego wywołania capabilities.
        var hardware = HardwareCatalog.Load(context.HardwareCatalogDirectory);
        var hardwareAvailable = hardware.Problems.All(p => p.Code != HardwareIssueCodes.CatalogMissing);
        foreach (var problem in hardware.Problems.Where(p => p.Severity != ToolIssueSeverity.Info))
        {
            result.Issues.Add(new ToolIssue(
                problem.Severity == ToolIssueSeverity.Error ? ToolIssueSeverity.Warning : problem.Severity,
                problem.Code,
                problem.Message,
                problem.File));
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
            ["hardwareCatalog"] = new JsonObject
            {
                ["directory"] = hardware.DirectoryPath,
                ["available"] = hardwareAvailable,
                ["elements"] = hardware.Elements.Count,
                ["units"] = hardware.Elements.Count(e => e.Kind is HardwareElementKind.Unit or HardwareElementKind.IntegratedUnit),
                ["ioConfigurations"] = hardware.Elements.Count(e => e.Kind == HardwareElementKind.IoConfiguration),
                ["modules"] = hardware.Elements.Count(e => e.Kind == HardwareElementKind.ExpansionModule),
                ["problems"] = hardware.Problems.Count,
            },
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
                ["verifierPrefixes"] = new JsonArray("VLX", "VLD", "DT", "OP", "INS", "XRF", "PRJ", "MOD", "HWC"),
                ["note"] = "Weryfikatory używają kodów z prefiksami VLXnnn (vlx), VLDnnn (display), DTnnn (datatable) i OPnnn (operands); polecenie inspect używa INS001-INS007 (INS005 ostrzeżenie: uszkodzony bag właściwości elementu ekranu, odczytano pozostałe pola; INS006 informacja: kolumny lustrzane elementu ekranu różnią się od HMI_Operands; INS007 błąd użycia, kod wyjścia 1: --display wskazuje nieistniejący ekran); polecenie xref używa XRF001-XRF005, wszystkie o ważności Info (XRF001 nieznany kod elementu drabinki, kierunek dostępu wywnioskowano z pinu i oznaczono inferred; XRF002 operand odczytywany, ale nigdzie nie zapisywany; XRF003 operand zapisywany, ale nigdzie nie odczytywany; XRF004 operand zapisywany zarówno z drabinki, jak i z HMI; XRF005 kilka cewek bezpośrednich steruje tym samym bitem), a błąd składni --operand kończy się kodem wyjścia 1; polecenie project i verify project używają PRJ010-PRJ042 (PRJ041 ostrzeżenie: trend używa przestarzałego pola run zamiast eraseHistory; w trybie --template: PRJ033 więcej niż jeden ekran startowy, PRJ034 ekran startowy szablonu nie jest pusty, PRJ035 informacja o usuniętych pustych szczeblach szablonu; pole startup przejmuje pusty ekran startowy szablonu) oraz PRJ050-PRJ059 (planowanie i zapis; PRJ050-PRJ059 dotyczą edycji drabinki: niezgodny komentarz lub numer szczebla, konflikt operacji, chroniony Return Strip, szczebel z etykietą, brak elementu, nieobsługiwana edycja elementu, w tym add-parallel, gdy gałąź nie mieści się w zakresie, zakres zawiera niedozwolone elementy lub gałąź zderza się z innymi elementami, niezgodna klasa operandu, rebind bez trafień, funkcja nieedytowalna, PRJ059 przeniesienie szczebla do innego podprogramu: cel nieistniejący, _Start, ten sam podprogram, nowy podprogram z manifestu albo szczebel z etykietą) oraz PRJ060-PRJ070 (sekcja hardware: nieznany model albo zła klasa, niezgodność z jednostką, niepoprawna pozycja modułu, nieznany kanał Memory Linked, tryb spoza opcji kanału, niepoprawne operandy, filtr lub jednostki, ostrzeżenie o skasowanych przypisaniach, błąd użycia usuwanych wejść i wyjść w LAD albo HMI, informacja o konfiguracji bez zmian i zachowanych opisanych wierszach I/O, brak jednostki w projekcie, a projekt bez konfiguracji I/O (snap-in) dostaje ją z ioConfiguration; PRJ070 dwa przypisania na jednym fizycznym szybkim wejściu lub wyjściu, np. HSC i HSC z przeładowaniem albo PWM i sterowanie krokowe, lub kanał przypisany dwa razy, czyli duplicate definition przy Build All: błąd, gdy konflikt tworzy manifest, ostrzeżenie, gdy jest już w pliku bazowym; PRJ071-PRJ080 edycja istniejących ekranów HMI z displays.operations (relabel, rebind, move, resize, style, remove, clone, rename-display): PRJ071 nie znaleziono elementu albo ekranu, PRJ072 niezgodność 'expect', PRJ073 operacja nieobsługiwana dla elementu, PRJ074 kolizja operandu dotyku, PRJ075 geometria poza ekranem, PRJ076 brak wolnego slotu DLU dla remove, PRJ077 niepoprawna albo zajęta nazwa ekranu, PRJ078 operacja na usuniętym elemencie, PRJ079 nieznany alias klona, PRJ080 property bag nie przechodzi kontroli odczytu i zapisu) oraz PRJ100-PRJ137 (weryfikacja; PRJ114 ekran bez wiersza DLU albo z elementami HMI i DLU o TopicType innym niż 3, pusty ekran z DLU nieskompilowanym jest dozwolony; PRJ122 podpis niezgodny ze wzorem lub CRC, PRJ123 podpis sprawdzony bez CRC, bo brak COM, PRJ124 dwa elementy w tym samym polu siatki szczebla, PRJ125 ostrzeżenie: pionowa linia złączenia (101) nie styka się z elementem ani linią sąsiedniego rzędu; PRJ126 informacja: schemat bazy bez rejestru DownloadDLUs lub kolumn GUID, np. rodzina legacy DatabaseVersion 28, więc kontrole PRJ114, PRJ116-PRJ119 pominięto, a pozostałe wykonano; sprzęt w gotowym pliku, gdy baza ma tabele HW_Elements i HW_Elements_Operands: PRJ127 błąd, dwa przypisania Memory Linked na jednym fizycznym szybkim wejściu lub wyjściu albo kanał przypisany dwa razy (wymaga katalogu sprzętu); PRJ128 ostrzeżenie, operand wejścia I lub wyjścia O użyty w LAD albo HMI (także jako zmienna elementu HMI) bez wiersza prostego I/O w HW_Elements_Operands; PRJ129 ostrzeżenie, ten sam operand w kilku przypisaniach Memory Linked; PRJ130 błąd, przypisanie sprzeczne z plikiem ini (nieznany kanał, tryb spoza opcji, zła liczba lub typ operandów; wymaga katalogu); PRJ131 układ sprzętu (błąd: liczba jednostek i konfiguracji I/O, pozycje modułów poza 1..8 lub zdublowane, osierocone wiersze operandów, moduł z wbudowanym adapterem obok innych modułów; ostrzeżenie: element niezgodny z jednostką według katalogu); PRJ132 informacja, pominięto kontrole sprzętu wymagające katalogu (brak katalogu, katalog z błędem HWC001 albo modele spoza katalogu); PRJ133 ostrzeżenie: tekst elementu HMI nie mieści się w polu według metryk czcionki projektu (etykieta wskaźnika liczona z sufiksem stanu); PRJ134 ostrzeżenie: czcionka elementu nie występuje w tblFonts, więc dopasowania nie sprawdzono; PRJ135 ostrzeżenie: elementy tekstowe, zmienne i przyciski nakładają się na tym samym ekranie (pary z różnymi operandami widoczności są pomijane); PRJ136 błąd: kolumna lustrzana TouchOprndAddr albo VisibleOpAddr elementu różni się od HMI_Operands; PRJ137 błąd: ten sam operand dotyku MB w dwóch elementach jednego ekranu (Build All: same touch operand address)). Kod VLX037 (ostrzeżenie weryfikatora vlx) oznacza to samo dla podprogramu: linia pionowa 101 bez styku; VLX034 dopuszcza rzędy poniżej szyny w szczeblach z liniami 101 (grupy OR 'parallel' i wiele wyjść 'outputs'). Kod PRJ036 (project z manifestem: --new, --base, --template): schemat paczki modelu lub projektu źródłowego nie zawiera tabel lub kolumn potrzebnych do zapisu manifestu, nic nie zapisano. Kod PRJ037 (ostrzeżenie, project --new bez manifestu): weryfikacja PRJ1xx nie obsługuje schematu modelu (rodzina legacy), pusty projekt odpowiada paczce sprawdzonej przy imporcie; potwierdzenie przez Build All w VisiLogic. Kod PRJ038 (błąd, project): ekrany przygotowane dla większej rozdzielczości (pole screen) niż panel modelu sterownika. Kod PRJ039 (ostrzeżenie, project): rozdzielczość ekranów mniejsza niż panel albo model sterownika bez znanej rozdzielczości, więc ekrany nie zostały w pełni porównane z panelem. Kod PRJ043 (błąd, project): rungExpect operacji ladder (stripId i/lub fingerprint z inspect --section ladder) nie zgadza się ze szczeblem w projekcie; cały plan jest odrzucony, także przy --dry-run, i plik nie powstaje. Kod PRJ042 (błąd, project): manifest używa funkcji, której nie obsługuje schemat bazy projektu: ekrany HMI i trendy w rodzinach Compact i Legacy (DatabaseVersion 313 i 28; w tych rodzinach obsługiwane są operandy, podprogramy, CALL i sekcja ladder) albo styki zboczowe (rise/fall) w schemacie bez tabeli RiseFallTbl; komunikat podaje podprogram i numer szczebla, nic nie zapisano. Polecenie model używa MOD001 (paczka już istnieje, użyj --force), MOD010 (różnica z samosprawdzenia importu), MOD011 (ostrzeżenie budowy bazy), MOD020 (model bez obsługi manifestu) i MOD030 (nieczytelny plik paczki w katalogu modeli). Polecenie hardware używa HWC001 (katalog sprzętu nie istnieje), HWC002 (ostrzeżenie: plik ini nieczytelny lub z błędem parsowania; informacja: usterka pliku naprawiona przez parser, np. nagłówek sekcji bez ']'), HWC003 (ostrzeżenie: zduplikowany ElementModel), HWC004 (ostrzeżenie: MemoryLinkedIOsCount różni się od liczby sekcji), HWC010 (model nie znaleziony) i HWC011 (nieprawidłowa wartość --type); capabilities zgłasza problemy katalogu jako ostrzeżenia.",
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
