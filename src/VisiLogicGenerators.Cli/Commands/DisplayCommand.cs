using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary><c>vlgen display --input def.json --output file.vld [--templates directory]</c></summary>
internal static class DisplayCommand
{
    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var options = CliOptions.Parse(args);
        var input = options.Require("--input");
        var output = options.Require("--output");
        var templates = options.Get("--templates") ?? context.TemplatesDirectory;

        var definition = HmiDisplayDefinition.Load(input);
        var specs = definition.Resolve(Path.GetFileName(input));
        var plan = HmiPlanner.Plan(specs, definition.EffectiveScreen);

        var result = new ToolResult("display") { DryRun = context.DryRun };

        // [WARNINGS AND CONSEQUENCES]
        // The element field 'trend' only makes sense in the manifest of the project command (trends are written to the project database);
        // the display command ignores it, so the user gets a warning instead of a silent skip.
        var ignored = (definition.Displays ?? [])
            .SelectMany(d => d.Elements ?? [])
            .Count(e => !string.IsNullOrWhiteSpace(e.Trend));
        if (ignored > 0)
        {
            result.Issues.Add(new ToolIssue(
                ToolIssueSeverity.Warning,
                "DISPLAY_TREND_IGNORED",
                Msg.Format(CliText.Display_TrendIgnored, ignored)));
        }

        var fullPath = Path.GetFullPath(output);
        result.Summary["screen"] = definition.EffectiveScreen.ToString();
        result.Summary["displays"] = plan.Displays.Count;
        result.Summary["elements"] = plan.Elements.Count;
        result.Summary["jumps"] = plan.Jumps.Count;

        // [INTENT AND RATIONALE]
        // Dry-run validates the definition, plans the screens and checks that the .udb template exists; the write itself
        // (database copy and packing) is skipped.
        if (context.DryRun)
        {
            var templatePath = Path.Combine(templates, "template_hmi_buffer.udb");
            if (!File.Exists(templatePath))
            {
                throw new FileNotFoundException(Msg.Format(CliText.Display_TemplateMissing, templatePath), templatePath);
            }

            result.Messages.Add(
                Msg.Format(CliText.Display_DryRun, plan.Displays.Count, plan.Elements.Count, plan.Jumps.Count, fullPath));
            return result;
        }

        HmiVldWriter.Write(context.Database, templates, output, plan);
        result.Outputs.Add(new ToolOutput(fullPath, "vld"));
        result.Messages.Add(
            Msg.Format(CliText.Display_Saved, plan.Displays.Count, plan.Elements.Count, plan.Jumps.Count, fullPath));
        return result;
    }
}
