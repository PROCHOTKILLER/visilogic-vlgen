using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary><c>vlgen schema &lt;operands|subroutine|datatable|display|project&gt;</c>: JSON Schema pliku wejściowego danego generatora.</summary>
internal static class SchemaCommand
{
    public static ToolResult Run(string[] args)
    {
        var options = CliOptions.Parse(args);
        if (options.Positional.Count != 1)
        {
            throw new UsageException($"Podaj nazwę schematu: {string.Join(", ", DefinitionSchemas.Names)}.");
        }

        var name = options.Positional[0].ToLowerInvariant();
        if (!DefinitionSchemas.Names.Contains(name))
        {
            throw new UsageException($"Nieznany schemat '{name}' (dozwolone: {string.Join(", ", DefinitionSchemas.Names)}).");
        }

        // Tryb tekstowy wypisuje sam schemat (ResultWriter), tryb JSON niesie go w polu data.
        return new ToolResult("schema") { Data = DefinitionSchemas.Get(name) };
    }
}
