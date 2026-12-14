using System.Globalization;
using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>
/// <c>vlgen hardware list [--type all|unit|io|module|other] [--compatible-with &lt;model&gt;] [--catalog &lt;katalog&gt;]</c>
/// oraz <c>vlgen hardware show &lt;model&gt; [--catalog &lt;katalog&gt;]</c>: odczyt katalogu sprzętu VisiLogic (tylko odczyt).
/// </summary>
internal static class HardwareCommand
{
    private static readonly string[] TypeFilters = ["all", "unit", "io", "module", "other"];

    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (args.Length == 0)
        {
            throw new UsageException("Podaj podpolecenie: list albo show.");
        }

        var rest = args[1..];
        return args[0].ToLowerInvariant() switch
        {
            "list" => List(rest, context),
            "show" => Show(rest, context),
            var other => throw new UsageException($"Nieznane podpolecenie 'hardware {other}' (dozwolone: list, show)."),
        };
    }

    private static ToolResult List(string[] args, CommandContext context)
    {
        var options = CliOptions.Parse(args);
        if (options.Positional.Count != 0)
        {
            throw new UsageException("Polecenie 'hardware list' nie przyjmuje argumentów pozycyjnych.");
        }

        var type = (options.Get("--type") ?? "all").ToLowerInvariant();
        if (!TypeFilters.Contains(type, StringComparer.Ordinal))
        {
            throw new CommandFailedException(
                HardwareIssueCodes.InvalidType,
                $"Nieprawidłowa wartość --type '{type}' (dozwolone: {string.Join(", ", TypeFilters)}).",
                ExitCodes.Usage);
        }

        var result = new ToolResult("hardware");
        var catalog = LoadCatalog(options, context, result);
        result.Summary["directory"] = catalog.DirectoryPath;
        result.Summary["type"] = type;
        if (result.ExitCode != ExitCodes.Ok)
        {
            result.Summary["count"] = 0;
            result.Summary["elements"] = Array.Empty<string>();
            return result;
        }

        var compatibleWith = options.Get("--compatible-with");
        IReadOnlyList<HardwareElement> candidates = catalog.Elements;
        if (compatibleWith is not null)
        {
            var target = catalog.Find(compatibleWith)
                ?? throw new CommandFailedException(
                    HardwareIssueCodes.ModelNotFound,
                    $"Nie znaleziono modelu '{compatibleWith}' w katalogu sprzętu {catalog.DirectoryPath}.",
                    ExitCodes.Error);
            candidates = catalog.CompatibleWith(target);
            result.Summary["compatibleWith"] = target.ElementModel;
        }

        var selected = candidates.Where(e => MatchesType(e, type)).ToArray();
        result.Summary["count"] = selected.Length;
        result.Summary["elements"] = selected
            .Select(e => new
            {
                model = e.ElementModel,
                caption = e.Caption,
                generalType = e.GeneralType,
                kind = e.Kind.ToString(),
                panelFamily = e.PanelFamily,
                expansionsPort = e.ExpansionsPort,
                internalAdapter = e.InternalAdapter,
                digitalInputs = e.DigitalInputsCount,
                digitalOutputs = e.DigitalOutputsCount,
                memoryLinkedIos = e.MemoryLinkedIos.Count,
                description = e.Description,
            })
            .ToArray();

        result.Messages.Add($"Elementy sprzętowe w {catalog.DirectoryPath}: {selected.Length} (typ: {type})");
        foreach (var element in selected)
        {
            result.Messages.Add(
                $"{element.ElementModel}  {element.Kind}  rodzina={element.PanelFamily}  DI={element.DigitalInputsCount}  DO={element.DigitalOutputsCount}  MLIO={element.MemoryLinkedIos.Count}  {element.Description}");
        }

        return result;
    }

    private static ToolResult Show(string[] args, CommandContext context)
    {
        var options = CliOptions.Parse(args);
        if (options.Positional.Count > 1)
        {
            throw new UsageException("Polecenie 'hardware show' przyjmuje jeden model (pozycyjnie albo --model).");
        }

        var model = options.Positional.Count == 1
            ? options.Positional[0]
            : options.Get("--model") ?? throw new UsageException("Podaj model: hardware show <model>.");

        var result = new ToolResult("hardware");
        var catalog = LoadCatalog(options, context, result);
        result.Summary["directory"] = catalog.DirectoryPath;
        if (result.ExitCode != ExitCodes.Ok)
        {
            return result;
        }

        var element = catalog.Find(model)
            ?? throw new CommandFailedException(
                HardwareIssueCodes.ModelNotFound,
                $"Nie znaleziono modelu '{model}' w katalogu sprzętu {catalog.DirectoryPath}.",
                ExitCodes.Error);
        var compatible = catalog.CompatibleWith(element).Select(e => e.ElementModel).ToArray();

        result.Summary["model"] = element.ElementModel;
        result.Summary["sourceFile"] = element.SourceFile;
        result.Summary["caption"] = element.Caption;
        result.Summary["generalType"] = element.GeneralType;
        result.Summary["kind"] = element.Kind.ToString();
        result.Summary["versionNumber"] = element.VersionNumber;
        result.Summary["panelFamily"] = element.PanelFamily;
        result.Summary["panelVersion"] = element.PanelVersion;
        result.Summary["expansionsPort"] = element.ExpansionsPort;
        result.Summary["internalAdapter"] = element.InternalAdapter;
        result.Summary["digitalInputs"] = element.DigitalInputsCount;
        result.Summary["digitalInputsPnpStatus"] = element.DigitalInputsPnpStatus;
        result.Summary["digitalOutputs"] = element.DigitalOutputsCount;
        result.Summary["digitalOutputsPnpStatus"] = element.DigitalOutputsPnpStatus;
        result.Summary["description"] = element.Description;
        result.Summary["compileIoType"] = element.CompileIoType;
        result.Summary["needsUnits"] = element.NeedsUnits;
        result.Summary["needsFilter"] = element.NeedsFilter;
        result.Summary["needsPnp"] = element.NeedsPnp;
        result.Summary["validImmediateInputs"] = element.ValidImmediateInputs;
        result.Summary["validImmediateOutputs"] = element.ValidImmediateOutputs;
        result.Summary["memoryLinkedIosDeclared"] = element.MemoryLinkedIosCount;
        result.Summary["memoryLinkedIos"] = element.MemoryLinkedIos
            .Select(io => new
            {
                index = io.SectionIndex,
                ioGeneralIndex = io.IoGeneralIndex,
                generalType = io.GeneralType,
                kind = io.Kind.ToString(),
                ioIndexForType = io.IoIndexForType,
                availableOptions = io.AvailableOptions,
                operandsCount = io.OperandsCount,
                destOperand = io.DestOperand,
                operands = io.Operands
                    .Select(o => new
                    {
                        index = o.Index,
                        operandType = o.OperandType,
                        enableTypes = o.EnableTypes,
                        captionType = o.CaptionType,
                    })
                    .ToArray(),
            })
            .ToArray();
        result.Summary["compatible"] = compatible;

        result.Messages.Add($"{element.ElementModel} ({element.Caption})  {element.Kind}  GeneralType={element.GeneralType}  plik={element.SourceFile}");
        result.Messages.Add(
            $"Rodzina panelu={element.PanelFamily}  port rozszerzeń={element.ExpansionsPort}  adapter wewnętrzny={element.InternalAdapter}  DI={element.DigitalInputsCount} ({element.DigitalInputsPnpStatus})  DO={element.DigitalOutputsCount} ({element.DigitalOutputsPnpStatus})");
        if (element.Description.Length > 0)
        {
            result.Messages.Add($"Opis: {element.Description}");
        }

        result.Messages.Add($"Memory Linked IO: {element.MemoryLinkedIos.Count} (deklarowane {element.MemoryLinkedIosCount})");
        foreach (var io in element.MemoryLinkedIos)
        {
            result.Messages.Add(
                $"  [{io.SectionIndex}] {io.Kind} (typ {io.GeneralType})  numer w typie={io.IoIndexForType}  opcje={string.Join(',', io.AvailableOptions)}  operandy={io.Operands.Count}/{io.OperandsCount}  dest={io.DestOperand}");
        }

        result.Messages.Add(
            compatible.Length == 0
                ? "Zgodne elementy: brak (heurystyka po PanelFamily i ExpansionsPort)"
                : $"Zgodne elementy ({compatible.Length.ToString(CultureInfo.InvariantCulture)}): {string.Join(", ", compatible)}");
        return result;
    }

    /// <summary>Wczytuje katalog (opcja <c>--catalog</c> albo domyślny <c>templates\hwcfg</c>) i przenosi jego problemy do wyniku.</summary>
    /// <remarks>
    /// [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    /// Problem o wadze Error (brak katalogu, HWC001) ustawia kod wyjścia błędu; pozostałe są ostrzeżeniami i nie blokują wyniku.
    /// </remarks>
    private static HardwareCatalog LoadCatalog(CliOptions options, CommandContext context, ToolResult result)
    {
        var catalog = HardwareCatalog.Load(options.Get("--catalog") ?? context.HardwareCatalogDirectory);
        foreach (var problem in catalog.Problems)
        {
            result.Issues.Add(new ToolIssue(problem.Severity, problem.Code, problem.Message, problem.File));
            if (problem.Severity == ToolIssueSeverity.Error)
            {
                result.ExitCode = ExitCodes.Error;
            }
        }

        return catalog;
    }

    private static bool MatchesType(HardwareElement element, string type) => type switch
    {
        "unit" => element.Kind is HardwareElementKind.Unit or HardwareElementKind.IntegratedUnit,
        "io" => element.Kind == HardwareElementKind.IoConfiguration,
        "module" => element.Kind == HardwareElementKind.ExpansionModule,
        "other" => element.Kind is HardwareElementKind.Umi or HardwareElementKind.Unknown,
        _ => true,
    };
}
