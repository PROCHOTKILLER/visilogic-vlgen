using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Projects.Scaffold;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>
/// <c>vlgen model import --file &lt;empty.vlp|.udb&gt; [--output &lt;directory&gt;] [--id &lt;Id&gt;] [--force]</c>
/// and <c>vlgen model list</c>.
/// </summary>
internal static class ModelCommand
{
    private const int MaxReportedDifferences = 20;

    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (args.Length == 0)
        {
            throw new UsageException(CliText.Model_SubcommandRequired);
        }

        var rest = args[1..];
        return args[0].ToLowerInvariant() switch
        {
            "import" => Import(rest, context),
            "list" => List(rest, context),
            var other => throw new UsageException(Msg.Format(CliText.Model_SubcommandUnknown, other)),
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
                Msg.Format(CliText.Model_PackExists, packPath),
                ExitCodes.Error);
        }

        Directory.CreateDirectory(outputDirectory);
        ModelPackSerializer.Save(pack, packPath);
        result.Outputs.Add(new ToolOutput(packPath, "vlmodel"));

        // [INTENT AND RATIONALE]
        // Self-check: the pack is loaded from disk, a database is built from it, that database is imported again
        // and compared with the pack. It detects loss of data or schema in both directions before the pack is used by project --new.
        var saved = ModelPackSerializer.Load(packPath);
        List<string> differences;
        try
        {
            differences = SelfCheck(saved, context, result);
        }
        catch
        {
            // [ERROR HANDLING AND EDGE CASES]
            // A failed build or re-import in the self-check also invalidates the pack; the original error propagates.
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
                Msg.Format(CliText.Model_ManifestUnsupported, string.Join(", ", info.MissingForManifest)),
                packPath));
        }

        foreach (var difference in differences.Take(MaxReportedDifferences))
        {
            result.Issues.Add(new ToolIssue(ToolIssueSeverity.Error, ModelIssueCodes.SelfCheckDifference, difference, packPath));
        }

        if (differences.Count > 0)
        {
            // [WARNINGS AND CONSEQUENCES]
            // A pack with differences must not stay in the model directory under its proper name, because project --new would use it.
            // Changing the extension to .rejected removes it from the catalog, and the file stays for analysis.
            var rejectedPath = packPath + ".rejected";
            File.Move(packPath, rejectedPath, overwrite: true);
            result.Outputs.Clear();
            result.Outputs.Add(new ToolOutput(rejectedPath, "vlmodel-rejected"));
            result.ExitCode = ExitCodes.Error;
            result.Messages.Add(Msg.Format(CliText.Model_SelfCheckRejected, differences.Count, rejectedPath));
        }
        else
        {
            result.Messages.Add(Msg.Format(CliText.Model_Saved, info.Id, info.Bytes, packPath));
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
            throw new UsageException(CliText.Model_ListNoPositional);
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
                ? Msg.Format(CliText.Model_ListEmpty, catalog.Directory)
                : Msg.Format(CliText.Model_ListHeader, catalog.Directory, listing.Packs.Count));
        foreach (var pack in listing.Packs)
        {
            result.Messages.Add(
                Msg.Format(
                    CliText.Model_ListRow,
                    pack.Id,
                    pack.Cpu ?? "-",
                    pack.Io ?? "-",
                    ScreenOf(pack)?.ToString() ?? "-",
                    pack.DatabaseVersion?.ToString(CultureInfo.InvariantCulture) ?? "-",
                    pack.ManifestSupported ? CliText.Common_Yes : CliText.Common_No));
        }

        return result;
    }

    // [INTENT AND RATIONALE]
    // The resolution follows from the unit model; when the pack has no Cpu (an I/O configuration only), the PlcModel name is used.
    private static HmiScreen? ScreenOf(ModelPackInfo info) =>
        HmiScreen.ForModel(string.IsNullOrWhiteSpace(info.Cpu) ? info.PlcModel : info.Cpu);
}
