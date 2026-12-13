using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Projects.Scaffold;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>
/// <c>vlgen model import --file &lt;pusty.vlp|.udb&gt; [--output &lt;katalog&gt;] [--id &lt;Id&gt;] [--force]</c>
/// oraz <c>vlgen model list</c>.
/// </summary>
internal static class ModelCommand
{
    private const int MaxReportedDifferences = 20;

    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (args.Length == 0)
        {
            throw new UsageException("Podaj podpolecenie: import albo list.");
        }

        var rest = args[1..];
        return args[0].ToLowerInvariant() switch
        {
            "import" => Import(rest, context),
            "list" => List(rest, context),
            var other => throw new UsageException($"Nieznane podpolecenie 'model {other}' (dozwolone: import, list)."),
        };
    }

    private static ToolResult Import(string[] args, CommandContext context)
    {
        var options = CliOptions.Parse(args, "--force");
        var file = options.Require("--file");
        var outputDirectory = Path.GetFullPath(options.Get("--output") ?? context.ModelsDirectory);
        var idOverride = options.Get("--id");
        var force = options.Has("--force");

        var result = new ToolResult("model");
        var pack = ModelPackImporter.Import(file, context.Database, idOverride, ToolVersion.Current);
        var packPath = Path.Combine(outputDirectory, ModelPackId.ToFileName(pack.Id));

        if (File.Exists(packPath) && !force)
        {
            throw new CommandFailedException(
                ModelIssueCodes.PackExists,
                $"Paczka modelu już istnieje: {packPath}. Użyj --force, aby ją zastąpić.",
                ExitCodes.Error);
        }

        Directory.CreateDirectory(outputDirectory);
        ModelPackSerializer.Save(pack, packPath);
        result.Outputs.Add(new ToolOutput(packPath, "vlmodel"));

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Samosprawdzenie: paczka jest wczytana z dysku, z niej budowana jest baza, ta baza importowana ponownie
        // i porównana z paczką. Wykrywa utratę danych lub schematu w obu kierunkach, zanim paczka posłuży do project --new.
        var saved = ModelPackSerializer.Load(packPath);
        List<string> differences;
        try
        {
            differences = SelfCheck(saved, context, result);
        }
        catch
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Nieudana budowa lub ponowny import w samosprawdzeniu też unieważnia paczkę; pierwotny błąd idzie dalej.
            File.Move(packPath, packPath + ".rejected", overwrite: true);
            throw;
        }

        var info = ModelPackCatalog.Describe(saved, packPath);
        result.Summary["id"] = info.Id;
        result.Summary["plcModel"] = info.PlcModel;
        result.Summary["cpu"] = info.Cpu;
        result.Summary["io"] = info.Io;
        result.Summary["screen"] = ScreenOf(info)?.ToString();
        result.Summary["databaseVersion"] = info.DatabaseVersion;
        result.Summary["tables"] = saved.Schema.Tables.Count;
        result.Summary["views"] = saved.Schema.Views.Count;
        result.Summary["rows"] = saved.Data.Tables.Sum(t => t.Rows.Count);
        result.Summary["manifestSupported"] = info.ManifestSupported;
        result.Summary["manifestMissing"] = info.MissingForManifest.ToArray();
        result.Summary["packBytes"] = info.Bytes;
        result.Summary["selfCheckDifferences"] = differences.Count;

        if (!info.ManifestSupported)
        {
            result.Issues.Add(new ToolIssue(
                ToolIssueSeverity.Warning,
                ModelIssueCodes.ManifestUnsupported,
                $"Schemat modelu nie spełnia wymagań zapisu manifestu; brakuje: {string.Join(", ", info.MissingForManifest)}.",
                packPath));
        }

        foreach (var difference in differences.Take(MaxReportedDifferences))
        {
            result.Issues.Add(new ToolIssue(ToolIssueSeverity.Error, ModelIssueCodes.SelfCheckDifference, difference, packPath));
        }

        if (differences.Count > 0)
        {
            // [OSTRZEŻENIA I KONSEKWENCJE]
            // Paczka z różnicami nie może zostać w katalogu modeli pod właściwą nazwą, bo project --new by jej użył.
            // Zmiana rozszerzenia na .rejected wyłącza ją z katalogu, a plik zostaje do analizy.
            var rejectedPath = packPath + ".rejected";
            File.Move(packPath, rejectedPath, overwrite: true);
            result.Outputs.Clear();
            result.Outputs.Add(new ToolOutput(rejectedPath, "vlmodel-rejected"));
            result.ExitCode = ExitCodes.Error;
            result.Messages.Add($"Samosprawdzenie wykryło różnice ({differences.Count}); paczkę odrzucono: {rejectedPath}");
        }
        else
        {
            result.Messages.Add($"Zapisano paczkę modelu '{info.Id}' ({info.Bytes} B): {packPath}");
        }

        return result;
    }

    private static List<string> SelfCheck(ModelPack saved, CommandContext context, ToolResult result)
    {
        var work = HmiVldArchive.CreateWorkDirectory("model_selfcheck");
        try
        {
            var rebuiltPath = Path.Combine(work, VisiLogicContainerEntry);
            var build = JetDatabaseBuilder.Build(saved, rebuiltPath, context.Database);
            foreach (var warning in build.Warnings)
            {
                result.Issues.Add(new ToolIssue(ToolIssueSeverity.Warning, ModelIssueCodes.BuilderWarning, warning));
            }

            var reimported = ModelPackImporter.Import(rebuiltPath, context.Database, saved.Id, ToolVersion.Current);
            return [.. ModelPackComparer.Compare(saved, reimported)];
        }
        finally
        {
            OleDbConnection.ReleaseObjectPool();
            HmiVldArchive.TryDeleteDirectory(work);
        }
    }

    private const string VisiLogicContainerEntry = "selfcheck.udb";

    private static ToolResult List(string[] args, CommandContext context)
    {
        var options = CliOptions.Parse(args);
        if (options.Positional.Count != 0)
        {
            throw new UsageException("Polecenie 'model list' nie przyjmuje argumentów pozycyjnych.");
        }

        var catalog = new ModelPackCatalog(context.ModelsDirectory);
        var listing = catalog.List();
        var result = new ToolResult("model");
        result.Summary["directory"] = catalog.Directory;
        result.Summary["count"] = listing.Packs.Count;
        result.Summary["models"] = listing.Packs
            .Select(p => new
            {
                id = p.Id,
                cpu = p.Cpu,
                io = p.Io,
                screen = ScreenOf(p)?.ToString(),
                databaseVersion = p.DatabaseVersion,
                manifestSupported = p.ManifestSupported,
            })
            .ToArray();

        foreach (var problem in listing.Problems)
        {
            result.Issues.Add(new ToolIssue(ToolIssueSeverity.Warning, ModelIssueCodes.PackUnreadable, problem));
        }

        result.Messages.Add(
            listing.Packs.Count == 0
                ? $"Brak paczek modeli w {catalog.Directory}. Zaimportuj pusty projekt: vlgen model import --file <pusty.vlp>."
                : $"Paczki modeli w {catalog.Directory}: {listing.Packs.Count}");
        foreach (var pack in listing.Packs)
        {
            result.Messages.Add(
                $"{pack.Id}  cpu={pack.Cpu ?? "-"}  io={pack.Io ?? "-"}  ekran {ScreenOf(pack)?.ToString() ?? "-"}  wersja bazy={pack.DatabaseVersion?.ToString(CultureInfo.InvariantCulture) ?? "-"}  manifest={(pack.ManifestSupported ? "tak" : "nie")}");
        }

        return result;
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Rozdzielczość wynika z modelu jednostki; gdy paczka nie ma Cpu (sama konfiguracja I/O), używana jest nazwa PlcModel.
    private static HmiScreen? ScreenOf(ModelPackInfo info) =>
        HmiScreen.ForModel(string.IsNullOrWhiteSpace(info.Cpu) ? info.PlcModel : info.Cpu);
}
