using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary><c>vlgen subroutine --input def.json --output file.vlx [--template template.vlx]</c></summary>
internal static class SubroutineCommand
{
    public static ToolResult Run(string[] args, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var options = CliOptions.Parse(args);
        var input = options.Require("--input");
        var output = options.Require("--output");

        var spec = SubroutineDefinition.Load(input).Resolve(Path.GetFileName(input));
        var plan = VlxLayoutPlanner.Plan(spec);
        var template = context.ResolveTemplate(options.Get("--template"), "template.vlx");

        var result = new ToolResult("subroutine") { DryRun = context.DryRun };
        var fullPath = Path.GetFullPath(output);
        var elements = plan.Strips.Sum(s => s.Elements.Count);
        result.Summary["functionName"] = plan.FunctionName;
        result.Summary["rungs"] = plan.Strips.Count - 1;
        result.Summary["elements"] = elements;
        result.Summary["operands"] = plan.Operands.Count;

        // [INTENT AND RATIONALE]
        // Dry-run goes through definition validation, layout planning and the template check, but does not touch the output database.
        if (context.DryRun)
        {
            result.Messages.Add(
                Msg.Format(CliText.Subroutine_DryRun, plan.FunctionName, plan.Strips.Count - 1, elements, plan.Operands.Count, fullPath));
            return result;
        }

        VlxDatabaseWriter.Write(context.Database, template, output, plan);
        result.Outputs.Add(new ToolOutput(fullPath, "vlx"));
        result.Messages.Add(
            Msg.Format(CliText.Subroutine_Saved, plan.FunctionName, plan.Strips.Count - 1, elements, plan.Operands.Count, fullPath));
        return result;
    }
}
