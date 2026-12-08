using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary><c>vlgen subroutine --input def.json --output plik.vlx [--template szablon.vlx]</c></summary>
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

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Dry-run przechodzi przez walidację definicji, planowanie układu i sprawdzenie szablonu, ale nie dotyka bazy wynikowej.
        if (context.DryRun)
        {
            result.Messages.Add(
                $"Dry-run: podprogram '{plan.FunctionName}': rungów {plan.Strips.Count - 1}, elementów {elements}, operandów {plan.Operands.Count}; nie zapisano: {fullPath}");
            return result;
        }

        VlxDatabaseWriter.Write(context.Database, template, output, plan);
        result.Outputs.Add(new ToolOutput(fullPath, "vlx"));
        result.Messages.Add(
            $"Zapisano podprogram '{plan.FunctionName}': rungów {plan.Strips.Count - 1}, elementów {elements}, operandów {plan.Operands.Count}: {fullPath}");
        return result;
    }
}
