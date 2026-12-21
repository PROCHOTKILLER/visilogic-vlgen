using Microsoft.Extensions.Configuration;
using VisiLogicGenerators.Cli.Commands;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli;

internal static class Program
{
    private const int ExitOk = ExitCodes.Ok;
    private const int ExitUsage = ExitCodes.Usage;

    private static readonly string[] KnownCommands =
        ["operands", "subroutine", "datatable", "display", "project", "model", "hardware", "verify", "inspect", "xref", "diff", "schema", "capabilities"];

    private static readonly string[] DryRunCommands = ["operands", "subroutine", "datatable", "display", "project"];

    private static async Task<int> Main(string[] args)
    {
        // [ARCHITEKTURA I ADR]
        // Opcje globalne (--json, --dry-run) są wyodrębniane przed rozpoznaniem polecenia, więc działają w dowolnym miejscu wiersza.
        var global = GlobalOptions.Extract(args, out var rest);

        // [ARCHITEKTURA I ADR]
        // Konfiguracja: appsettings.json -> appsettings.Local.json (sekrety, poza git) -> zmienne środowiskowe.
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Local.json", optional: true)
            .AddEnvironmentVariables()
            .Build();
        var database = configuration.GetSection(VisiLogicDatabaseOptions.SectionName).Get<VisiLogicDatabaseOptions>()
            ?? new VisiLogicDatabaseOptions();

        if (rest.Length == 0 && global.Json)
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // W trybie JSON także brak polecenia daje kopertę (agent nie parsuje tekstu pomocy).
            return ErrorReporter.Report(string.Empty, new UsageException("Brak polecenia."), json: true);
        }

        if (rest.Length == 0 || rest[0] is "-h" or "--help")
        {
            PrintUsage();
            return rest.Length == 0 ? ExitUsage : ExitOk;
        }

        var command = rest[0];
        if (!KnownCommands.Contains(command, StringComparer.Ordinal))
        {
            return UnknownCommand(command, global.Json);
        }

        // [ARCHITEKTURA I ADR]
        // Strażnik architektury (decyzja 2026-12-07): zapis baz przez ACE (x64) psuje projekty VisiLogic (Compile 34),
        // więc każde polecenie poza capabilities odmawia pracy w procesie x64. Błąd idzie przez ErrorReporter,
        // dzięki czemu --json daje kopertę z kodem UNSUPPORTED_ARCHITECTURE; capabilities i pomoc działają w x64,
        // by agent mógł odczytać przyczynę.
        if (Environment.Is64BitProcess && !string.Equals(command, "capabilities", StringComparison.Ordinal))
        {
            return ErrorReporter.Report(
                command,
                new CommandFailedException(
                    CliIssueCodes.UnsupportedArchitecture,
                    "vlgen działa tylko jako proces x86 (Jet 4.0); użyj vlgen-x86-portable\\vlgen.exe.",
                    ExitCodes.Error),
                global.Json);
        }

        var context = CommandContext.Create(database, global.DryRun);
        try
        {
            if (global.DryRun && !DryRunCommands.Contains(command, StringComparer.Ordinal))
            {
                throw new UsageException("Opcja --dry-run dotyczy tylko poleceń generujących: operands, subroutine, datatable, display, project.");
            }

            var result = await DispatchAsync(command, rest[1..], context).ConfigureAwait(false);
            return ResultWriter.Write(result, global.Json);
        }
        catch (Exception ex) when (ErrorReporter.IsHandled(ex))
        {
            return ErrorReporter.Report(command, ex, global.Json);
        }
    }

    private static Task<ToolResult> DispatchAsync(string command, string[] args, CommandContext context) =>
        Task.FromResult(Dispatch(command, args, context));

    private static ToolResult Dispatch(string command, string[] args, CommandContext context) => command switch
    {
        "operands" => OperandsCommand.Run(args, context),
        "subroutine" => SubroutineCommand.Run(args, context),
        "datatable" => DataTableCommand.Run(args, context),
        "display" => DisplayCommand.Run(args, context),
        "project" => ProjectCommand.Run(args, context),
        "model" => ModelCommand.Run(args, context),
        "hardware" => HardwareCommand.Run(args, context),
        "verify" => VerifyCommand.Run(args, context),
        "inspect" => InspectCommand.Run(args, context),
        "xref" => XrefCommand.Run(args, context),
        "diff" => DiffCommand.Run(args, context),
        "schema" => SchemaCommand.Run(args),
        "capabilities" => CapabilitiesCommand.Run(context),
        _ => throw new UsageException($"Nieznane polecenie: '{command}'."),
    };

    private static int UnknownCommand(string command, bool json)
    {
        if (json)
        {
            var result = new ToolResult(command) { ExitCode = ExitUsage };
            result.Issues.Add(new ToolIssue(ToolIssueSeverity.Error, ToolIssueCodes.UnknownCommand, $"Nieznane polecenie: '{command}'."));
            return ResultWriter.Write(result, json: true);
        }

        Console.Error.WriteLine($"Nieznane polecenie: '{command}'.");
        PrintUsage();
        return ExitUsage;
    }

    private static void PrintUsage() => Console.WriteLine(
        """
        vlgen — generatory elementów VisiLogic

        Polecenia:
          operands   --output <plik.csv> [--input <def.json>] [--scan <plik.vlx|katalog>] [--auto-name] [--template <szablon.csv>]
                     Arkusz operandów (CP1250, 8192 adresy); opisy z JSON, uzupełnienie ze skanu .vlx
          subroutine --input <def.json> --output <plik.vlx> [--template <szablon.vlx>]
                     Podprogram LAD (.vlx); szczebel może zawierać grupy OR (element 'parallel' z 'branches') i wiele wyjść równoległych ('outputs')
          datatable  --input <def.json|dane.csv> --output <plik.xml> [--name <nazwa>] [--rows <n>] [--part-of-project] [--read-only]
                     Data Tables (XML); opcje --name/--rows/--part-of-project/--read-only dotyczą wejścia CSV
          display    --input <def.json> --output <plik.vld> [--templates <katalog>]
                     Ekrany HMI (.vld)
          project    [--manifest <m.json>] (--base <projekt.vlp> | --template <pusty.vlp> | --new <model>) --output <nowy.vlp> [--sign auto|com|none] [--templates <katalog>] [--force]
                     Dopisanie operandów, podprogramów, szczebli, ekranów HMI, trendów i Data Tables oraz edycja drabinki (sekcja ladder, w tym add-parallel: gałąź równoległa OR) w projekcie .vlp (kopia, źródło bez zmian)
                     --new <model>: projekt od zera z paczki modelu (Id, Cpu lub Io; patrz model list); --manifest opcjonalny tylko z --new
          model      import --file <pusty.vlp|.udb> [--output <katalog>] [--id <Id>] [--force]
                     Import paczki modelu z pustego projektu (schemat i dane startowe) z samosprawdzeniem; domyślnie do templates\models
          model      list
                     Paczki modeli dostępne dla project --new
          hardware   list [--type all|unit|io|module|other] [--compatible-with <model>] [--catalog <katalog>]
                     Katalog sprzętu VisiLogic (templates\hwcfg): jednostki, konfiguracje I/O i moduły rozszerzeń (tylko odczyt)
          hardware   show <model> [--catalog <katalog>]
                     Szczegóły elementu: porty, I/O powiązane z pamięcią (operandy, opcje) i zgodne elementy
          verify     <vlx|datatable|display|operands|project> --file <plik> [--max-jumps <n>] [--screen <SZERxWYS>]
                     Walidacja wygenerowanych plików (kod wyjścia 3 przy błędach)
          inspect    --file <plik.vlp|.vlx|.vld|.udb> [--section hardware,subroutines,operands,displays,trends,tables,ladder] [--subroutine <nazwa>] [--display <id|nazwa>[,...]]
                     Odczyt struktury projektu (tylko odczyt); ladder = szczeble, stripId i odcisk (poza 'all'); --display = szczegóły elementów ekranów
          xref       --file <plik.vlp|.vlx|.vld|.udb> --operand "<typ> <adres>[-<adres>]" [--operand ...]
                     Użycia operandu w drabince (odczyt/zapis), HMI i trendach oraz przypisanie sprzętowe (tylko odczyt)
          diff       --base <a.vlp> --file <b.vlp> [--section operands,ladder,displays,hardware]
                     Różnice między dwoma projektami: operandy, drabinka (stripId, odcisk, linie), elementy ekranów, sprzęt (tylko odczyt)
          capabilities
                     Możliwości narzędzia i stan środowiska (architektura, provider, szablony)
          schema     <operands|subroutine|datatable|display|project>
                     JSON Schema pliku wejściowego generatora

        Opcje globalne (w dowolnym miejscu wiersza poleceń):
          --json     wynik jako jedna koperta JSON na stdout (dla agentów AI i skryptów)
          --dry-run  walidacja bez zapisu plików wynikowych (operands, subroutine, datatable, display, project)

        Kody wyjścia: 0 = sukces, 1 = błędne użycie, 2 = nieużywany, 3 = błąd wykonania lub weryfikacji.
        Szablony: katalog templates\ obok vlgen.exe.

        Hasło baz VisiLogic: domyślne hasło VisiLogic; nadpisanie w appsettings.Local.json lub zmiennej VisiLogicDatabase__Password.
        Provider baz: Microsoft.Jet.OLEDB.4.0 (tylko proces x86).
        """);
}
