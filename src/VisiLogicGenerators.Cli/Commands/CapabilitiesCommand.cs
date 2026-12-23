using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;
using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Projects.Scaffold;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary><c>vlgen capabilities</c>: description of the tool's capabilities and of the environment state for an AI agent.</summary>
internal static class CapabilitiesCommand
{
    private sealed record TemplateInfo(string File, string? UsedBy, bool Required);

    private sealed record CommandInfo(string Name, string Usage, string Description, bool SupportsDryRun, string? InputSchema);

    // [ARCHITECTURE AND ADR]
    // The template list matches the files actually loaded by the code. template_data_table.xml and binarytext_propertybag.bin
    // live in the templates\ directory, but no generator reads them (UsedBy = null).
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

    public static ToolResult Run(CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var result = new ToolResult("capabilities");
        var architecture = Environment.Is64BitProcess ? "x64" : "x86";
        var databaseAvailable = !Environment.Is64BitProcess;
        var commands = BuildCommands();

        // [ERROR HANDLING AND EDGE CASES]
        // In an x64 process ResolveProvider throws, yet capabilities must stay readable for the agent:
        // we report the only allowed provider (Jet 4.0), registered = false and no database access.
        var provider = databaseAvailable ? context.Database.ResolveProvider() : VisiLogicDatabaseOptions.JetProvider;

        // Checking the provider registry must not abort the environment description: a failure is a warning, with registered = false.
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
                Msg.Format(CliText.Capabilities_ProviderCheckFailed, provider, ex.Message)));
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
        foreach (var command in commands)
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

        // [INTENT AND RATIONALE]
        // Monochrome panels (Compact and legacy projects) accept other resolutions and element types than the color ones.
        var monoScreenNodes = new JsonArray
        {
            MonoScreen("128x64", false, "V120", "V130", "V230"),
            MonoScreen("240x64", false, "V260"),
            MonoScreen("320x240", true, "V280", "V290 (mono)", "V530"),
        };

        var languageNodes = new JsonArray();
        foreach (var language in UiLanguage.Supported)
        {
            languageNodes.Add(language);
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
            // [ERROR HANDLING AND EDGE CASES]
            // An unreadable models directory must not abort the environment description: the models section stays empty and the cause goes into a warning.
            result.Issues.Add(new ToolIssue(
                ToolIssueSeverity.Warning,
                ModelIssueCodes.PackUnreadable,
                Msg.Format(CliText.Capabilities_ModelsDirUnreadable, context.ModelsDirectory, ex.Message)));
        }

        // [ERROR HANDLING AND EDGE CASES]
        // Load throws no exceptions for a missing or unreadable directory; problems go into the counter and warnings,
        // and available = false means the directory is missing (HWC001). Informational problems (file defects repaired by the parser)
        // count only in the problems field, without findings, so that every capabilities call is not cluttered.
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
                    ? CliText.Capabilities_DatabaseAvailableNote
                    : CliText.Capabilities_DatabaseUnavailableNote,
            },
            ["languages"] = languageNodes,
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
            ["hmiMonoScreens"] = monoScreenNodes,
            ["exitCodes"] = new JsonObject
            {
                ["0"] = CliText.Capabilities_ExitCode0,
                ["1"] = CliText.Capabilities_ExitCode1,
                ["3"] = CliText.Capabilities_ExitCode3,
            },
            ["issueCodes"] = new JsonObject
            {
                ["general"] = generalCodes,
                ["verifierPrefixes"] = new JsonArray("VLX", "VLD", "DT", "OP", "INS", "XRF", "PRJ", "MOD", "HWC", "GIT", "GRF", "IMP"),
                ["note"] = CliText.Capabilities_IssueCodesNote,
            },
            ["comSigning"] = new JsonObject
            {
                ["available"] = ComFunctionTableCrc.IsAvailable,
                ["note"] = CliText.Capabilities_ComSigningNote,
            },
            ["resultSchemaVersion"] = ToolResult.SchemaVersion,
        };

        // Text mode: a readable summary instead of raw JSON.
        result.Messages.Add($"vlgen {ToolVersion.Current}");
        result.Messages.Add(Msg.Format(CliText.Capabilities_TextArchitecture, architecture));
        result.Messages.Add(
            Msg.Format(
                CliText.Capabilities_TextProvider,
                provider,
                registered ? CliText.Capabilities_ProviderInstalled : CliText.Capabilities_ProviderNotInstalled));
        if (!databaseAvailable)
        {
            result.Messages.Add(CliText.Capabilities_TextX64Unavailable);
        }

        result.Messages.Add(
            missingRequired.Count == 0
                ? Msg.Format(CliText.Capabilities_TextTemplatesOk, context.TemplatesDirectory)
                : Msg.Format(CliText.Capabilities_TextTemplatesMissing, context.TemplatesDirectory, string.Join(", ", missingRequired)));
        result.Messages.Add(
            Msg.Format(
                CliText.Capabilities_TextCommands,
                string.Join(", ", commands.Select(c => c.Name)),
                ToolResult.SchemaVersion.ToString(CultureInfo.InvariantCulture)));
        return result;
    }

    // [INTENT AND RATIONALE]
    // Built on every call (not a static field) because the usage and description texts depend on the active UI language.
    private static CommandInfo[] BuildCommands() =>
    [
        new("operands", CliText.Capabilities_Usage_Operands, CliText.Capabilities_Desc_Operands, true, "operands"),
        new("subroutine", CliText.Capabilities_Usage_Subroutine, CliText.Capabilities_Desc_Subroutine, true, "subroutine"),
        new("datatable", CliText.Capabilities_Usage_Datatable, CliText.Capabilities_Desc_Datatable, true, "datatable"),
        new("display", CliText.Capabilities_Usage_Display, CliText.Capabilities_Desc_Display, true, "display"),
        new("project", CliText.Capabilities_Usage_Project, CliText.Capabilities_Desc_Project, true, "project"),
        new("model import", CliText.Capabilities_Usage_ModelImport, CliText.Capabilities_Desc_ModelImport, false, null),
        new("model list", "model list", CliText.Capabilities_Desc_ModelList, false, null),
        new("hardware list", CliText.Capabilities_Usage_HardwareList, CliText.Capabilities_Desc_HardwareList, false, null),
        new("hardware show", CliText.Capabilities_Usage_HardwareShow, CliText.Capabilities_Desc_HardwareShow, false, null),
        new("verify", CliText.Capabilities_Usage_Verify, CliText.Capabilities_Desc_Verify, false, null),
        new("inspect", CliText.Capabilities_Usage_Inspect, CliText.Capabilities_Desc_Inspect, false, null),
        new("xref", CliText.Capabilities_Usage_Xref, CliText.Capabilities_Desc_Xref, false, null),
        new("diff", CliText.Capabilities_Usage_Diff, CliText.Capabilities_Desc_Diff, false, null),
        new("textconv", CliText.Capabilities_Usage_TextConv, CliText.Capabilities_Desc_TextConv, false, null),
        new("graph", CliText.Capabilities_Usage_Graph, CliText.Capabilities_Desc_Graph, false, null),
        new("impact", CliText.Capabilities_Usage_Impact, CliText.Capabilities_Desc_Impact, false, null),
        new("schema", CliText.Capabilities_Usage_Schema, CliText.Capabilities_Desc_Schema, false, null),
        new("capabilities", "capabilities", CliText.Capabilities_Desc_Capabilities, false, null),
    ];

    private static JsonObject MonoScreen(string screen, bool touch, params string[] models)
    {
        var modelNodes = new JsonArray();
        foreach (var model in models)
        {
            modelNodes.Add(model);
        }

        var typeNodes = new JsonArray { "label", "line", "rectangle", "numeric", "binarytext" };
        if (touch)
        {
            typeNodes.Add("button");
        }

        return new JsonObject
        {
            ["screen"] = screen,
            ["models"] = modelNodes,
            ["elementTypes"] = typeNodes,
        };
    }

    // The general codes are public constants of ToolIssueCodes (read by reflection so that the list cannot drift from Core).
    private static IEnumerable<string> GeneralIssueCodes() =>
        typeof(ToolIssueCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Append(CliIssueCodes.ProviderCheckFailed)
            .Append(CliIssueCodes.UnsupportedArchitecture);
}
