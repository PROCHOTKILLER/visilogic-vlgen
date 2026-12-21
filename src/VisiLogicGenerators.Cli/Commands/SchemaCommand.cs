using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary><c>vlgen schema &lt;operands|subroutine|datatable|display|project&gt;</c>: JSON Schema of the input file of the given generator.</summary>
internal static class SchemaCommand
{
    public static ToolResult Run(string[] args)
    {
        var options = CliOptions.Parse(args);
        if (options.Positional.Count != 1)
        {
            throw new UsageException(Msg.Format(CliText.Schema_NameRequired, string.Join(", ", DefinitionSchemas.Names)));
        }

        var name = options.Positional[0].ToLowerInvariant();
        if (!DefinitionSchemas.Names.Contains(name))
        {
            throw new UsageException(Msg.Format(CliText.Schema_Unknown, name, string.Join(", ", DefinitionSchemas.Names)));
        }

        // Text mode prints the schema alone (ResultWriter); JSON mode carries it in the data field.
        return new ToolResult("schema") { Data = DefinitionSchemas.Get(name) };
    }
}
