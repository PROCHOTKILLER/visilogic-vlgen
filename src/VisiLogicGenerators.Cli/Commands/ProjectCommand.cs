using System.Data.OleDb;
using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Projects.Scaffold;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Subroutines;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>
/// <c>vlgen project [--manifest m.json] (--base projekt.vlp | --template pusty.vlp | --new model [--io model_GT2]) --output nowy.vlp [--sign auto|com|none] [--templates katalog] [--force]</c>
/// <para>
/// Dokładnie jedna z opcji <c>--base</c>, <c>--template</c>, <c>--new</c>. Tryb <c>--new</c> buduje pusty projekt z paczki modelu
/// (<c>templates\models</c>, patrz <c>vlgen model</c>); <c>--manifest</c> jest wymagany w pozostałych trybach, a z <c>--new</c> opcjonalny.
/// Opcja <c>--io</c> (tylko z <c>--new</c>) ustawia konfigurację I/O jak <c>hardware.ioConfiguration</c> w manifeście.
/// </para>
/// </summary>
internal static class ProjectCommand
{
    private const string TrendBagFileName = "trend_propertybag.bin";

    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var options = CliOptions.Parse(args, "--force");
        var output = options.Require("--output");
        var basePath = options.Get("--base");
        var templatePath = options.Get("--template");
        var newModel = options.Get("--new");
        var force = options.Has("--force");
        var templates = options.Get("--templates") ?? context.TemplatesDirectory;

        var sourceCount = new[] { basePath, templatePath, newModel }.Count(s => s is not null);
        if (sourceCount > 1)
        {
            throw new UsageException("Podaj tylko jedną z opcji --base, --template albo --new.");
        }

        if (sourceCount == 0)
        {
            throw new UsageException("Brak wymaganej opcji --base, --template albo --new.");
        }

        var isNewMode = newModel is not null;
        var source = basePath ?? templatePath ?? string.Empty;

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // --io dotyczy tylko pustego projektu z paczki modelu; w trybach --base i --template konfigurację I/O zmienia manifest,
        // bo projekt źródłowy może już mieć własną konfigurację, której opcja wiersza poleceń nie powinna nadpisywać po cichu.
        var ioModel = options.Get("--io");
        if (ioModel is not null && !isNewMode)
        {
            throw new UsageException("--io działa tylko z --new; w trybach --base/--template użyj hardware.ioConfiguration w manifeście.");
        }

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Manifest jest obowiązkowy poza trybem --new; z --new jego brak oznacza sam pusty projekt z paczki modelu.
        var manifestPath = isNewMode ? options.Get("--manifest") : options.Require("--manifest");

        // Tryb --new traktuje wynik jak --template: pusty projekt, więc ten sam potok planowania (isTemplateMode).
        var isTemplateMode = templatePath is not null || isNewMode;
        var signMode = (options.Get("--sign") ?? "auto").ToLowerInvariant();
        if (signMode is not ("auto" or "com" or "none"))
        {
            throw new ArgumentException($"Opcja --sign przyjmuje wartości auto, com lub none, podano '{signMode}'.");
        }

        var useCom = signMode switch
        {
            "com" => ComFunctionTableCrc.IsAvailable
                ? true
                : throw new CommandFailedException(
                    ToolIssueCodes.InvalidArgument,
                    "Podpis COM wymaga procesu x86 i zarejestrowanej biblioteki UnUtGlb1 (VisiLogic). Użyj --sign none albo wersji x86 programu.",
                    ExitCodes.Error),
            "auto" => ComFunctionTableCrc.IsAvailable,
            _ => false,
        };

        var fullOutput = Path.GetFullPath(output);
        var fullSource = isNewMode ? string.Empty : Path.GetFullPath(source);
        if (!isNewMode)
        {
            if (!File.Exists(fullSource))
            {
                throw new FileNotFoundException($"Brak projektu źródłowego: {fullSource}", fullSource);
            }

            if (string.Equals(fullSource, fullOutput, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("Plik wynikowy nie może być projektem źródłowym.");
            }
        }

        if (File.Exists(fullOutput) && !force)
        {
            throw new ArgumentException($"Plik wynikowy już istnieje: {fullOutput}. Użyj --force, aby go zastąpić.");
        }

        ResolvedProjectManifest? manifest = null;
        if (manifestPath is not null)
        {
            var fullManifest = Path.GetFullPath(manifestPath);
            manifest = ProjectManifest.Load(fullManifest).Resolve(Path.GetDirectoryName(fullManifest) ?? ".", Path.GetFileName(fullManifest));
        }

        if (ioModel is not null)
        {
            try
            {
                manifest = (manifest ?? ResolvedProjectManifest.Empty).WithIoConfiguration(ioModel);
            }
            catch (InvalidOperationException ex)
            {
                throw new UsageException(ex.Message);
            }
            catch (ArgumentException)
            {
                throw new UsageException("Opcja --io wymaga nazwy modelu konfiguracji I/O.");
            }
        }

        var result = new ToolResult("project") { DryRun = context.DryRun };

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Paczka modelu jest wybierana i sprawdzana przed budową bazy: brak lub niejednoznaczność to ArgumentException,
        // a niepełny schemat przy manifeście to błąd PRJ036 bez zapisu (dotyczy też --dry-run).
        ModelPack? modelPack = null;
        if (isNewMode)
        {
            var info = new ModelPackCatalog(context.ModelsDirectory).Resolve(newModel!);
            modelPack = ModelPackCatalog.Load(info);
            if (manifest is not null)
            {
                var missing = ProjectSchemaRequirements.FindMissing(modelPack.Schema, modelPack.DatabaseVersion).ToList();
                if (manifest.Hardware is not null)
                {
                    missing.AddRange(ProjectSchemaRequirements.FindMissingHardware(modelPack.Schema));
                }

                if (missing.Count > 0)
                {
                    result.Summary["mode"] = "new";
                    result.Summary["model"] = modelPack.Id;
                    result.Issues.Add(new ToolIssue(
                        ToolIssueSeverity.Error,
                        ProjectIssueCodes.ModelSchemaIncomplete,
                        $"Schemat modelu '{modelPack.Id}' nie zawiera elementów potrzebnych do zapisu manifestu: {string.Join(", ", missing)}."));
                    result.ExitCode = ExitCodes.Error;
                    result.Messages.Add($"Nie zapisano: {fullOutput}");
                    return result;
                }
            }

            // [INTENCJA I POWÓD DZIAŁANIA]
            // Dry-run trybu --new bez manifestu (i bez --io) kończy się po walidacji paczki: nie ma czego planować, a budowa bazy Jet
            // trwa. Z manifestem (także składanym z --io) planowanie wymaga odczytu zbudowanej bazy, więc baza powstaje w katalogu
            // roboczym (sprzątanym w finally), plan i weryfikacja sprzętu przebiegają jak w trybie normalnym, a zapis pliku wynikowego
            // jest pomijany w gałęzi dry-run po planowaniu (kod 3 przy błędach planu).
            if (context.DryRun && manifest is null)
            {
                result.Summary["mode"] = "new";
                result.Summary["model"] = modelPack.Id;
                result.Summary["modelDatabaseVersion"] = modelPack.DatabaseVersion;
                result.Messages.Add($"Dry-run: model '{modelPack.Id}' poprawny; nie zbudowano bazy i nie zapisano: {fullOutput}");
                return result;
            }
        }

        var work = HmiVldArchive.CreateWorkDirectory("vlp_build");
        try
        {
            ExtractedDatabase extracted;
            if (modelPack is not null)
            {
                var entryName = string.IsNullOrWhiteSpace(modelPack.ZipEntryName) ? VisiLogicContainer.ProjectEntryName : modelPack.ZipEntryName;
                var built = JetDatabaseBuilder.Build(modelPack, Path.Combine(work, "model_build.udb"), context.Database);

                // [INTENCJA I POWÓD DZIAŁANIA]
                // Paczka ma pustą nazwę projektu (ProjectTable 24); wpisujemy ścieżkę pliku wynikowego, tak jak robi to VisiLogic przy zapisie.
                ModelPackProjectName.Write(context.Database, built.DatabasePath, fullOutput);
                OleDbConnection.ReleaseObjectPool();
                extracted = new ExtractedDatabase(built.DatabasePath, VisiLogicFileKind.Project, entryName);
                result.Summary["model"] = modelPack.Id;
                result.Summary["modelDatabaseVersion"] = modelPack.DatabaseVersion;
                result.Summary["builderWarnings"] = built.Warnings.ToArray();
            }
            else
            {
                extracted = VisiLogicContainer.Extract(fullSource, work);
                if (extracted.Kind != VisiLogicFileKind.Project)
                {
                    throw new ArgumentException($"Plik źródłowy nie jest projektem .vlp: {fullSource}");
                }
            }

            if (manifest is null)
            {
                // Tryb --new bez manifestu: sam pusty projekt z paczki, bez planowania.
                return FinishEmptyProject(context, result, extracted, fullOutput, modelPack!);
            }

            if (modelPack is null)
            {
                // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
                // Projekt źródłowy w starszym schemacie (np. legacy, DatabaseVersion 28) nie ma tabel i kolumn używanych przez zapis
                // manifestu; bramka PRJ036 zatrzymuje go przed planowaniem, zamiast pozwolić na błąd Jet w połowie (także w --dry-run).
                var profile = ProjectSchemaProfile.Read(context.Database, extracted.DatabasePath);
                OleDbConnection.ReleaseObjectPool();
                var missing = ProjectSchemaRequirements.FindMissing(profile).ToList();
                if (manifest.Hardware is not null)
                {
                    missing.AddRange(ProjectSchemaRequirements.FindMissingHardware(profile));
                }

                if (missing.Count > 0)
                {
                    result.Summary["schema"] = profile.Describe();
                    result.Issues.Add(new ToolIssue(
                        ToolIssueSeverity.Error,
                        ProjectIssueCodes.ModelSchemaIncomplete,
                        $"Schemat projektu źródłowego ({profile.Describe()}) nie zawiera elementów potrzebnych do zapisu manifestu: {string.Join(", ", missing)}."));
                    result.ExitCode = ExitCodes.Error;
                    result.Messages.Add($"Nie zapisano: {fullOutput}");
                    return result;
                }
            }

            var snapshot = ProjectSnapshotReader.Read(
                context.Database,
                extracted.DatabasePath,
                includeHmi: manifest.Displays?.Operations is { Count: > 0 });
            OleDbConnection.ReleaseObjectPool();

            var trendBagPath = Path.Combine(templates, TrendBagFileName);
            var trendBag = File.Exists(trendBagPath) ? File.ReadAllBytes(trendBagPath) : null;

            // [INTENCJA I POWÓD DZIAŁANIA]
            // Model panelu: w trybie --new z paczki (jednostka, a bez niej nazwa modelu), w pozostałych z HW_Elements kopii projektu.
            string? panelModel;
            if (modelPack is not null)
            {
                panelModel = string.IsNullOrWhiteSpace(modelPack.Cpu) ? modelPack.PlcModel : modelPack.Cpu;
            }
            else
            {
                panelModel = PanelModelReader.Read(context.Database, extracted.DatabasePath);
                OleDbConnection.ReleaseObjectPool();
            }

            // [INTENCJA I POWÓD DZIAŁANIA]
            // Katalog sprzętu (templates\hwcfg) jest wczytywany tylko dla manifestu z sekcją hardware; problemy katalogu trafiają do
            // wyniku, a błąd katalogu zatrzymuje zapis tak samo jak błąd planu.
            HardwareCatalog? hardwareCatalog = null;
            var catalogFailed = false;
            if (manifest.Hardware is not null)
            {
                hardwareCatalog = HardwareCatalog.Load(context.HardwareCatalogDirectory);
                foreach (var problem in hardwareCatalog.Problems)
                {
                    result.Issues.Add(new ToolIssue(problem.Severity, problem.Code, problem.Message, problem.File));
                    catalogFailed |= problem.Severity == ToolIssueSeverity.Error;
                }
            }

            var plan = ProjectPlanner.Plan(manifest, snapshot, new ProjectPlanOptions(useCom, isTemplateMode, trendBag, panelModel, hardwareCatalog));
            result.Summary["panelModel"] = panelModel;
            result.Summary["panelScreen"] = HmiScreen.ForModel(panelModel)?.ToString();

            foreach (var issue in plan.Issues)
            {
                result.Issues.Add(issue);
            }

            FillSummary(result, plan, isTemplateMode, isNewMode, signed: false, useCom);

            if (plan.HasErrors || catalogFailed)
            {
                result.ExitCode = ExitCodes.Error;
                result.Messages.Add($"Plan zawiera błędy ({result.Issues.Count(i => i.Severity == ToolIssueSeverity.Error)}); nie zapisano: {fullOutput}");
                return result;
            }

            var sidecars = PlanSidecars(fullOutput, plan);
            if (!force)
            {
                var existing = sidecars.FirstOrDefault(s => File.Exists(s.Path));
                if (existing is not null)
                {
                    throw new ArgumentException($"Plik pomocniczy już istnieje: {existing.Path}. Użyj --force, aby go zastąpić.");
                }
            }

            var vlxTemplate = plan.SubroutineExports.Count > 0 ? context.ResolveTemplate(null, "template.vlx") : null;

            // [INTENCJA I POWÓD DZIAŁANIA]
            // Dry-run przechodzi przez walidację manifestu, odczyt snapshotu i planowanie, ale nie zapisuje żadnego pliku wynikowego.
            if (context.DryRun)
            {
                result.Messages.Add($"Dry-run: {Describe(plan)}; nie zapisano: {fullOutput}");
                return result;
            }

            var needsSignature = plan.AddsFunction && useCom;
            var signer = needsSignature ? new ProjectSigner(context.Database, new ComFunctionTableCrc()) : null;

            // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
            // CRC odniesienia liczone jest na niezmienionej kopii bazy (przed zapisem), CRC nowe po zapisie; różnica przesuwa podpis.
            var crcReference = signer?.ComputeCrc(extracted.DatabasePath) ?? 0;

            ProjectWriter.Write(context.Database, extracted.DatabasePath, plan, templates);

            var signed = false;
            if (signer is not null)
            {
                var newFunction = plan.Functions.First(f => f.IsNew);
                var sign = signer.Sign(extracted.DatabasePath, crcReference, newFunction.FuncId);
                signed = sign.Signed;
                result.Summary["signVscrlPos"] = sign.VscrlPos;
            }

            if (modelPack is not null)
            {
                ProjectArchive.Create(extracted.DatabasePath, fullOutput, extracted.EntryName ?? VisiLogicContainer.ProjectEntryName);
            }
            else
            {
                ProjectArchive.Repack(fullSource, extracted.DatabasePath, fullOutput);
            }

            result.Outputs.Add(new ToolOutput(fullOutput, "vlp"));

            FillSummary(result, plan, isTemplateMode, isNewMode, signed, useCom);

            for (var i = 0; i < plan.SubroutineExports.Count; i++)
            {
                var sidecar = sidecars.First(s => s.Kind == "vlx" && s.Index == i);
                VlxDatabaseWriter.Write(context.Database, vlxTemplate!, sidecar.Path, plan.SubroutineExports[i]);
                result.Outputs.Add(new ToolOutput(sidecar.Path, "vlx"));
            }

            var tablesSidecar = sidecars.FirstOrDefault(s => s.Kind == "datatables");
            if (tablesSidecar is not null)
            {
                DataTableXmlWriter.Save(tablesSidecar.Path, plan.DataTables);
                result.Outputs.Add(new ToolOutput(tablesSidecar.Path, "datatables"));
            }

            result.Messages.Add($"Zapisano projekt: {Describe(plan)}: {fullOutput}");

            // [INTENCJA I POWÓD DZIAŁANIA]
            // Weryfikacja wyniku dostaje katalog sprzętu także dla manifestu bez sekcji hardware (zmiana sprzętu mogła już być w pliku
            // bazowym); problemy samego katalogu zgłasza tylko plan, gdy manifest sięga po sprzęt.
            var verifyCatalog = hardwareCatalog ?? HardwareCatalog.Load(context.HardwareCatalogDirectory);
            var report = ProjectVerifier.VerifyFile(
                context.Database,
                fullOutput,
                new ProjectVerifyOptions(Hardware: verifyCatalog),
                ComFunctionTableCrc.IsAvailable ? new ComFunctionTableCrc() : null);
            result.AddVerification(report);
            ApplyCombinedCounts(result, report);
            if (!report.IsValid)
            {
                result.Messages.Add($"Wynik zawiera błędy weryfikacji: nie otwierać w VisiLogic ({fullOutput}).");
            }

            return result;
        }
        finally
        {
            OleDbConnection.ReleaseObjectPool();
            HmiVldArchive.TryDeleteDirectory(work);
        }
    }

    private sealed record Sidecar(string Kind, int Index, string Path);

    // [INTENCJA I POWÓD DZIAŁANIA]
    // AddVerification ustawia errors i warnings wyłącznie z raportu weryfikacji, a wynik polecenia project zawiera też ustalenia planu
    // i katalogu sprzętu. Podsumowanie ma liczyć wszystkie ustalenia w Issues, a ostrzeżenia samej weryfikacji zostają w verifyWarnings.
    private static void ApplyCombinedCounts(ToolResult result, VerificationReport report)
    {
        result.Summary["errors"] = result.Issues.Count(i => i.Severity == ToolIssueSeverity.Error);
        result.Summary["warnings"] = result.Issues.Count(i => i.Severity == ToolIssueSeverity.Warning);
        result.Summary["verifyWarnings"] = report.WarningCount;
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Pliki boczne (podprogramy .vlx i Data Tables .xml) leżą obok wyniku i mają jego nazwę bez rozszerzenia jako prefiks.
    private static List<Sidecar> PlanSidecars(string fullOutput, ProjectPlan plan)
    {
        var directory = Path.GetDirectoryName(fullOutput) ?? ".";
        var stem = Path.GetFileNameWithoutExtension(fullOutput);
        var result = new List<Sidecar>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < plan.SubroutineExports.Count; i++)
        {
            var name = SafeFileName(plan.SubroutineExports[i].FunctionName);
            var candidate = name;
            var counter = 2;
            while (!used.Add(candidate))
            {
                candidate = $"{name}_{counter++}";
            }

            result.Add(new Sidecar("vlx", i, Path.Combine(directory, $"{stem}.{candidate}.vlx")));
        }

        if (plan.DataTables.Count > 0)
        {
            result.Add(new Sidecar("datatables", 0, Path.Combine(directory, $"{stem}.datatables.xml")));
        }

        return result;
    }

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return cleaned.Length == 0 ? "podprogram" : cleaned;
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Pusty projekt z paczki modelu (bez manifestu) nie ma planu: zapis, weryfikacja i podsumowanie idą tą samą ścieżką co reszta trybów.
    private static ToolResult FinishEmptyProject(CommandContext context, ToolResult result, ExtractedDatabase extracted, string fullOutput, ModelPack modelPack)
    {
        result.Summary["mode"] = "new";
        ProjectArchive.Create(extracted.DatabasePath, fullOutput, extracted.EntryName ?? VisiLogicContainer.ProjectEntryName);
        result.Outputs.Add(new ToolOutput(fullOutput, "vlp"));
        result.Messages.Add($"Zapisano pusty projekt z modelu '{modelPack.Id}': {fullOutput}");

        var report = ProjectVerifier.VerifyFile(
            context.Database,
            fullOutput,
            new ProjectVerifyOptions(Hardware: HardwareCatalog.Load(context.HardwareCatalogDirectory)),
            ComFunctionTableCrc.IsAvailable ? new ComFunctionTableCrc() : null);
        report = ProjectSchemaRequirements.AdaptEmptyProjectReport(report, ProjectSchemaRequirements.FindMissing(modelPack.Schema, modelPack.DatabaseVersion), modelPack.Id);
        result.AddVerification(report);
        ApplyCombinedCounts(result, report);
        if (!report.IsValid)
        {
            result.Messages.Add($"Wynik zawiera błędy weryfikacji: nie otwierać w VisiLogic ({fullOutput}).");
        }

        return result;
    }

    private static void FillSummary(ToolResult result, ProjectPlan plan, bool isTemplateMode, bool isNewMode, bool signed, bool useCom)
    {
        var stats = plan.Stats;
        result.Summary["mode"] = isNewMode ? "new" : isTemplateMode ? "template" : "base";
        result.Summary["signed"] = signed;
        result.Summary["signMethod"] = useCom ? "com" : "none";
        result.Summary["operandsAdded"] = stats.OperandsAdded;
        result.Summary["operandsUpdated"] = stats.OperandsUpdated;
        result.Summary["subroutinesCreated"] = stats.SubroutinesCreated;
        result.Summary["subroutinesExportedVlx"] = stats.SubroutinesExported;
        result.Summary["rungsAppended"] = stats.RungsAppended;
        result.Summary["rungsDeleted"] = stats.RungsDeleted;
        result.Summary["rungsMoved"] = stats.RungsMoved;
        result.Summary["rungsInserted"] = stats.RungsInserted;
        result.Summary["rungsReplaced"] = stats.RungsReplaced;
        result.Summary["elementsEdited"] = stats.ElementsEdited;
        result.Summary["displaysAdded"] = stats.DisplaysAdded;
        result.Summary["startupReplaced"] = plan.StartupReplaced;
        result.Summary["emptyRungsRemoved"] = plan.EmptyRungsRemoved;
        result.Summary["hmiElementsAdded"] = stats.HmiElementsAdded;
        result.Summary["trendsAdded"] = stats.TrendsAdded;
        result.Summary["dataTables"] = stats.DataTables;
        result.Summary["skippedRungs"] = stats.SkippedRungs.ToArray();
        result.Summary["hardwareIoConfigurationChanged"] = stats.HardwareIoConfigurationChanged;
        result.Summary["hardwareModulesAdded"] = stats.HardwareModulesAdded;
        result.Summary["hardwareModulesRemoved"] = stats.HardwareModulesRemoved;
        result.Summary["hardwareAssignmentsSet"] = stats.HardwareAssignmentsSet;
        result.Summary["hardwareAssignmentsRemoved"] = stats.HardwareAssignmentsRemoved;
        result.Summary["hmiElementsEdited"] = stats.HmiElementsEdited;
        result.Summary["hmiElementsRemoved"] = stats.HmiElementsRemoved;
        result.Summary["hmiElementsCloned"] = stats.HmiElementsCloned;
        result.Summary["displaysRenamed"] = stats.DisplaysRenamed;
        result.Summary["rungCommentsChanged"] = stats.RungCommentsChanged;
        result.Summary["rungsTransferred"] = stats.RungsTransferred;
    }

    private static string Describe(ProjectPlan plan)
    {
        var s = plan.Stats;
        return $"operandy +{s.OperandsAdded}/~{s.OperandsUpdated}, podprogramy {s.SubroutinesCreated} (wyeksportowane .vlx: {s.SubroutinesExported}), " +
               $"szczeble +{s.RungsAppended}, drabinka (usunięte {s.RungsDeleted}, przeniesione {s.RungsMoved}, wstawione {s.RungsInserted}, zastąpione {s.RungsReplaced}, elementy {s.ElementsEdited}), ekrany {s.DisplaysAdded}{(plan.StartupReplaced ? " (w tym przejęty ekran startowy)" : string.Empty)}, usunięte puste szczeble szablonu {plan.EmptyRungsRemoved}, elementy HMI {s.HmiElementsAdded} (edytowane {s.HmiElementsEdited}, usunięte {s.HmiElementsRemoved}, sklonowane {s.HmiElementsCloned}, zmienione nazwy ekranów {s.DisplaysRenamed}), komentarze szczebli {s.RungCommentsChanged}, trendy {s.TrendsAdded}, Data Tables {s.DataTables}, " +
               $"sprzęt (konfiguracja I/O zmieniona: {(s.HardwareIoConfigurationChanged ? "tak" : "nie")}, moduły +{s.HardwareModulesAdded}/-{s.HardwareModulesRemoved}, przypisania Memory Linked +{s.HardwareAssignmentsSet}/-{s.HardwareAssignmentsRemoved})";
    }
}
