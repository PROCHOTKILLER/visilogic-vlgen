using VisiLogicGenerators.Core.Database;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>Wspólny kontekst poleceń: konfiguracja bazy, katalog szablonów obok vlgen.exe i tryb <c>--dry-run</c>.</summary>
internal sealed record CommandContext(VisiLogicDatabaseOptions Database, string TemplatesDirectory, bool DryRun = false)
{
    /// <summary>Katalog paczek modeli: <c>templates\models</c>.</summary>
    public string ModelsDirectory => Path.Combine(TemplatesDirectory, "models");

    /// <summary>Katalog katalogu sprzętu (pliki <c>HW Cfg\*.ini</c> z VisiLogic): <c>templates\hwcfg</c>.</summary>
    public string HardwareCatalogDirectory => Path.Combine(TemplatesDirectory, "hwcfg");

    public static CommandContext Create(VisiLogicDatabaseOptions database, bool dryRun = false) =>
        new(database, Path.Combine(AppContext.BaseDirectory, "templates"), dryRun);

    /// <summary>Ścieżka z opcji albo domyślny plik z katalogu szablonów (musi istnieć).</summary>
    public string ResolveTemplate(string? option, string defaultFileName)
    {
        var path = option ?? Path.Combine(TemplatesDirectory, defaultFileName);
        return File.Exists(path)
            ? path
            : throw new FileNotFoundException($"Brak szablonu: {path}", path);
    }
}
