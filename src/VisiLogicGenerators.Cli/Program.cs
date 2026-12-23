using System.Globalization;
using Microsoft.Extensions.Configuration;
using VisiLogicGenerators.Cli.Commands;
using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli;

internal static class Program
{
    private const int ExitOk = ExitCodes.Ok;
    private const int ExitUsage = ExitCodes.Usage;

    private static readonly string[] KnownCommands =
        ["operands", "subroutine", "datatable", "display", "project", "model", "hardware", "verify", "inspect", "xref", "diff", "textconv", "graph", "impact", "schema", "capabilities"];

    private static readonly string[] DryRunCommands = ["operands", "subroutine", "datatable", "display", "project"];

    private static async Task<int> Main(string[] args)
    {
        // [ARCHITECTURE AND ADR]
        // The language is applied in two steps so that even early errors are localized: first from VLGEN_LANG / the system
        // UI language (before the options are parsed), then from --lang when it is given (priority: --lang > VLGEN_LANG > system > en).
        UiLanguage.Apply(UiLanguage.Resolve(
            null,
            Environment.GetEnvironmentVariable(UiLanguage.EnvironmentVariable),
            CultureInfo.CurrentUICulture));

        // [ARCHITECTURE AND ADR]
        // Global options (--json, --dry-run, --lang) are extracted before the command is recognized, so they work anywhere on the line.
        GlobalOptions global;
        string[] rest;
        try
        {
            global = GlobalOptions.Extract(args, out rest);
        }
        catch (UsageException ex)
        {
            return ErrorReporter.Report(
                string.Empty,
                ex,
                args.Contains("--json", StringComparer.OrdinalIgnoreCase),
                args.Contains("--dry-run", StringComparer.OrdinalIgnoreCase));
        }

        if (global.Language is not null)
        {
            var language = UiLanguage.Normalize(global.Language);
            if (language is null)
            {
                // [ERROR HANDLING AND EDGE CASES]
                // An unsupported --lang is a usage error (exit 1) that lists the supported codes; the language stays the one from step one.
                return ErrorReporter.Report(
                    rest.Length > 0 ? rest[0] : string.Empty,
                    new UsageException(Msg.Format(CliText.Error_LangUnsupported, global.Language, string.Join(", ", UiLanguage.Supported))),
                    global.Json,
                    global.DryRun);
            }

            UiLanguage.Apply(language);
        }

        // [ARCHITECTURE AND ADR]
        // Configuration: appsettings.json -> appsettings.Local.json (secrets, outside git) -> environment variables.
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
            // [ERROR HANDLING AND EDGE CASES]
            // In JSON mode even a missing command yields an envelope (an agent does not parse the help text).
            return ErrorReporter.Report(string.Empty, new UsageException(CliText.Error_NoCommand), json: true, global.DryRun);
        }

        if (rest.Length == 0 || rest[0] is "-h" or "--help")
        {
            PrintUsage();
            return rest.Length == 0 ? ExitUsage : ExitOk;
        }

        var command = rest[0];
        if (!KnownCommands.Contains(command, StringComparer.Ordinal))
        {
            return UnknownCommand(command, global.Json, global.DryRun);
        }

        // [ARCHITECTURE AND ADR]
        // Architecture guard (decision of 2026-12-07): writing databases through ACE (x64) corrupts VisiLogic projects (Compile 34),
        // so every command except capabilities refuses to work in an x64 process. The error goes through ErrorReporter,
        // so --json yields an envelope with the code UNSUPPORTED_ARCHITECTURE; capabilities and help work in x64
        // so that an agent can read the reason.
        if (Environment.Is64BitProcess && !string.Equals(command, "capabilities", StringComparison.Ordinal))
        {
            return ErrorReporter.Report(
                command,
                new CommandFailedException(
                    CliIssueCodes.UnsupportedArchitecture,
                    CliText.Error_X86Only,
                    ExitCodes.Error),
                global.Json,
                global.DryRun);
        }

        var context = CommandContext.Create(database, global.DryRun);
        try
        {
            if (global.DryRun && !DryRunCommands.Contains(command, StringComparer.Ordinal))
            {
                throw new UsageException(CliText.Error_DryRunScope);
            }

            var result = await DispatchAsync(command, rest[1..], context).ConfigureAwait(false);
            return ResultWriter.Write(result, global.Json);
        }
        catch (Exception ex) when (ErrorReporter.IsHandled(ex))
        {
            return ErrorReporter.Report(command, ex, global.Json, global.DryRun);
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
        "textconv" => TextConvCommand.Run(args, context),
        "graph" => GraphCommand.Run(args, context),
        "impact" => ImpactCommand.Run(args, context),
        "schema" => SchemaCommand.Run(args),
        "capabilities" => CapabilitiesCommand.Run(context),
        _ => throw new UsageException(Msg.Format(CliText.Error_UnknownCommand, command)),
    };

    private static int UnknownCommand(string command, bool json, bool dryRun)
    {
        if (json)
        {
            var result = new ToolResult(command) { ExitCode = ExitUsage, DryRun = dryRun };
            result.Issues.Add(new ToolIssue(ToolIssueSeverity.Error, ToolIssueCodes.UnknownCommand, Msg.Format(CliText.Error_UnknownCommand, command)));
            return ResultWriter.Write(result, json: true);
        }

        Console.Error.WriteLine(Msg.Format(CliText.Error_UnknownCommand, command));
        PrintUsage();
        return ExitUsage;
    }

    private static void PrintUsage() => Console.WriteLine(CliText.Help_Usage);
}
