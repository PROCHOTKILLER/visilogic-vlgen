using System.Data.OleDb;
using VisiLogicGenerators.Cli.Resources;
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
/// <c>vlgen project [--manifest m.json] (--base project.vlp | --template empty.vlp | --new model [--io model_GT2]) --output new.vlp [--sign auto|com|none] [--templates directory] [--force]</c>
/// <para>
/// Exactly one of the options <c>--base</c>, <c>--template</c>, <c>--new</c>. The <c>--new</c> mode builds an empty project from a model pack
/// (<c>templates\models</c>, see <c>vlgen model</c>); <c>--manifest</c> is required in the other modes and optional with <c>--new</c>.
/// The <c>--io</c> option (only with <c>--new</c>) sets the I/O configuration like <c>hardware.ioConfiguration</c> in the manifest.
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
            throw new UsageException(CliText.Project_OnlyOneSource);
        }

        if (sourceCount == 0)
        {
            throw new UsageException(CliText.Project_SourceMissing);
        }

        var isNewMode = newModel is not null;
        var source = basePath ?? templatePath ?? string.Empty;

        // [ERROR HANDLING AND EDGE CASES]
        // --io applies only to an empty project from a model pack; in the --base and --template modes the I/O configuration is changed by the manifest,
        // because the source project may already have its own configuration, which a command-line option should not silently overwrite.
        var ioModel = options.Get("--io");
        if (ioModel is not null && !isNewMode)
        {
            throw new UsageException(CliText.Project_IoOnlyNew);
        }

        // [INTENT AND RATIONALE]
        // The manifest is mandatory outside the --new mode; with --new its absence means just an empty project from the model pack.
        var manifestPath = isNewMode ? options.Get("--manifest") : options.Require("--manifest");

        // The --new mode treats the result like --template: an empty project, so the same planning pipeline (isTemplateMode).
        var isTemplateMode = templatePath is not null || isNewMode;
        var signMode = (options.Get("--sign") ?? "auto").ToLowerInvariant();
        if (signMode is not ("auto" or "com" or "none"))
        {
            throw new ArgumentException(Msg.Format(CliText.Project_SignInvalid, signMode));
        }

        var useCom = signMode switch
        {
            "com" => ComFunctionTableCrc.IsAvailable
                ? true
                : throw new CommandFailedException(
                    ToolIssueCodes.InvalidArgument,
                    CliText.Project_SignComRequired,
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
                throw new FileNotFoundException(Msg.Format(CliText.Project_SourceNotFound, fullSource), fullSource);
            }

            if (string.Equals(fullSource, fullOutput, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(CliText.Project_OutputIsSource);
            }
        }

        if (File.Exists(fullOutput) && !force)
        {
            throw new ArgumentException(Msg.Format(CliText.Project_OutputExists, fullOutput));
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
                throw new UsageException(CliText.Project_IoNeedsModel);
            }
        }

        var result = new ToolResult("project") { DryRun = context.DryRun };

        // [ERROR HANDLING AND EDGE CASES]
        // The model pack is chosen and checked before the database is built: a missing or ambiguous pack is an ArgumentException,
        // and an incomplete schema with a manifest is the error PRJ036 without writing (also applies to --dry-run).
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
                        Msg.Format(CliText.Project_ModelSchemaIncomplete, modelPack.Id, string.Join(", ", missing))));
                    result.ExitCode = ExitCodes.Error;
                    result.Messages.Add(Msg.Format(CliText.Project_NotWritten, fullOutput));
                    return result;
                }
            }

            // [INTENT AND RATIONALE]
            // A dry-run of the --new mode without a manifest (and without --io) ends after validating the pack: there is nothing to plan, and building
            // the Jet database takes time. With a manifest (also one assembled from --io) planning needs to read the built database, so the database
            // is created in the working directory (cleaned up in finally), the plan and the hardware verification run as in the normal mode, and
            // writing the output file is skipped in the dry-run branch after planning (exit code 3 on plan errors).
            if (context.DryRun && manifest is null)
            {
                result.Summary["mode"] = "new";
                result.Summary["model"] = modelPack.Id;
                result.Summary["modelDatabaseVersion"] = modelPack.DatabaseVersion;
                result.Messages.Add(Msg.Format(CliText.Project_DryRunModelOk, modelPack.Id, fullOutput));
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

                // [INTENT AND RATIONALE]
                // The pack has an empty project name (ProjectTable 24); we write the output file path, as VisiLogic does when saving.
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
                    throw new ArgumentException(Msg.Format(CliText.Project_SourceNotProject, fullSource));
                }
            }

            if (manifest is null)
            {
                // The --new mode without a manifest: just an empty project from the pack, without planning.
                return FinishEmptyProject(context, result, extracted, fullOutput, modelPack!);
            }

            if (modelPack is null)
            {
                // [ERROR HANDLING AND EDGE CASES]
                // A source project in an older schema (e.g. legacy, DatabaseVersion 28) lacks the tables and columns used when writing
                // the manifest; the PRJ036 gate stops it before planning instead of letting a Jet error occur midway (also in --dry-run).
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
                        Msg.Format(CliText.Project_SourceSchemaIncomplete, profile.Describe(), string.Join(", ", missing))));
                    result.ExitCode = ExitCodes.Error;
                    result.Messages.Add(Msg.Format(CliText.Project_NotWritten, fullOutput));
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

            // [INTENT AND RATIONALE]
            // Panel model: in the --new mode from the pack (the unit, and without it the model name), otherwise from HW_Elements of the project copy.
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

            // [INTENT AND RATIONALE]
            // The hardware catalog (templates\hwcfg) is loaded only for a manifest with a hardware section; catalog problems go into the
            // result, and a catalog error stops writing in the same way as a plan error.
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
                result.Messages.Add(
                    Msg.Format(
                        CliText.Project_PlanErrors,
                        result.Issues.Count(i => i.Severity == ToolIssueSeverity.Error),
                        fullOutput));
                return result;
            }

            var sidecars = PlanSidecars(fullOutput, plan);
            if (!force)
            {
                var existing = sidecars.FirstOrDefault(s => File.Exists(s.Path));
                if (existing is not null)
                {
                    throw new ArgumentException(Msg.Format(CliText.Project_SidecarExists, existing.Path));
                }
            }

            var vlxTemplate = plan.SubroutineExports.Count > 0 ? context.ResolveTemplate(null, "template.vlx") : null;

            // [INTENT AND RATIONALE]
            // A dry-run goes through manifest validation, snapshot reading and planning, but writes no output file.
            if (context.DryRun)
            {
                result.Messages.Add(Msg.Format(CliText.Project_DryRun, Describe(plan), fullOutput));
                return result;
            }

            var needsSignature = plan.AddsFunction && useCom;
            var signer = needsSignature ? new ProjectSigner(context.Database, new ComFunctionTableCrc()) : null;

            // [ALGORITHM AND MATH]
            // The reference CRC is computed on the unchanged copy of the database (before writing), the new CRC after writing; the difference shifts the signature.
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

            result.Messages.Add(Msg.Format(CliText.Project_Saved, Describe(plan), fullOutput));

            // [INTENT AND RATIONALE]
            // The result verification gets the hardware catalog also for a manifest without a hardware section (a hardware change may already be in
            // the base file); problems of the catalog itself are reported only by the plan, when the manifest reaches for hardware.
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
                result.Messages.Add(Msg.Format(CliText.Project_VerifyErrors, fullOutput));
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

    // [INTENT AND RATIONALE]
    // AddVerification sets errors and warnings only from the verification report, while the result of the project command also contains the findings
    // of the plan and of the hardware catalog. The summary must count all findings in Issues, and the warnings of the verification alone stay in verifyWarnings.
    private static void ApplyCombinedCounts(ToolResult result, VerificationReport report)
    {
        result.Summary["errors"] = result.Issues.Count(i => i.Severity == ToolIssueSeverity.Error);
        result.Summary["warnings"] = result.Issues.Count(i => i.Severity == ToolIssueSeverity.Warning);
        result.Summary["verifyWarnings"] = report.WarningCount;
    }

    // [INTENT AND RATIONALE]
    // Sidecar files (.vlx subroutines and Data Tables .xml) sit next to the result and use its name without the extension as a prefix.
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
        // [INTENT AND RATIONALE]
        // The fallback name is written into the file name on disk (deterministic project content), so it is deliberately not localized.
        return cleaned.Length == 0 ? "podprogram" : cleaned;
    }

    // [INTENT AND RATIONALE]
    // An empty project from a model pack (without a manifest) has no plan: saving, verification and the summary follow the same path as the other modes.
    private static ToolResult FinishEmptyProject(CommandContext context, ToolResult result, ExtractedDatabase extracted, string fullOutput, ModelPack modelPack)
    {
        result.Summary["mode"] = "new";
        ProjectArchive.Create(extracted.DatabasePath, fullOutput, extracted.EntryName ?? VisiLogicContainer.ProjectEntryName);
        result.Outputs.Add(new ToolOutput(fullOutput, "vlp"));
        result.Messages.Add(Msg.Format(CliText.Project_SavedEmpty, modelPack.Id, fullOutput));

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
            result.Messages.Add(Msg.Format(CliText.Project_VerifyErrors, fullOutput));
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
        return Msg.Format(
            CliText.Project_Describe,
            s.OperandsAdded,
            s.OperandsUpdated,
            s.SubroutinesCreated,
            s.SubroutinesExported,
            s.RungsAppended,
            s.RungsDeleted,
            s.RungsMoved,
            s.RungsInserted,
            s.RungsReplaced,
            s.ElementsEdited,
            s.DisplaysAdded,
            plan.StartupReplaced ? CliText.Project_DescribeStartupTaken : string.Empty,
            plan.EmptyRungsRemoved,
            s.HmiElementsAdded,
            s.HmiElementsEdited,
            s.HmiElementsRemoved,
            s.HmiElementsCloned,
            s.DisplaysRenamed,
            s.RungCommentsChanged,
            s.TrendsAdded,
            s.DataTables,
            s.HardwareIoConfigurationChanged ? CliText.Common_Yes : CliText.Common_No,
            s.HardwareModulesAdded,
            s.HardwareModulesRemoved,
            s.HardwareAssignmentsSet,
            s.HardwareAssignmentsRemoved);
    }
}
