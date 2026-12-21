using VisiLogicGenerators.Cli.Resources;
using VisiLogicGenerators.Core.Database;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>Shared command context: database configuration, templates directory next to vlgen.exe and the <c>--dry-run</c> mode.</summary>
internal sealed record CommandContext(VisiLogicDatabaseOptions Database, string TemplatesDirectory, bool DryRun = false)
{
    /// <summary>Directory of model packs: <c>templates\models</c>.</summary>
    public string ModelsDirectory => Path.Combine(TemplatesDirectory, "models");

    /// <summary>Directory of the hardware catalog (VisiLogic <c>HW Cfg\*.ini</c> files): <c>templates\hwcfg</c>.</summary>
    public string HardwareCatalogDirectory => Path.Combine(TemplatesDirectory, "hwcfg");

    public static CommandContext Create(VisiLogicDatabaseOptions database, bool dryRun = false) =>
        new(database, Path.Combine(AppContext.BaseDirectory, "templates"), dryRun);

    /// <summary>Path from the option, or the default file from the templates directory (must exist).</summary>
    public string ResolveTemplate(string? option, string defaultFileName)
    {
        var path = option ?? Path.Combine(TemplatesDirectory, defaultFileName);
        return File.Exists(path)
            ? path
            : throw new FileNotFoundException(Msg.Format(CliText.Error_TemplateMissing, path), path);
    }
}
