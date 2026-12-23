using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace VisiLogicGenerators.Tests;

/// <summary>
/// Every localized resource set must have the same keys in en, de and pl, the same placeholder indices per key and no empty values.
/// </summary>
/// <remarks>
/// [ARCHITECTURE AND ADR]
/// The .resx files are parsed as XML instead of through ResourceManager: the CLI assembly is x86 and cannot be loaded by this
/// AnyCPU test host. Adding a resource set means adding one line to <see cref="ResourceSets"/>.
/// </remarks>
public sealed partial class ResourceParityTests
{
    private static readonly string[] Languages = ["de", "pl"];

    public static TheoryData<string, string> ResourceSets => new()
    {
        { "src/VisiLogicGenerators.Cli/Resources", "CliText" },
        { "src/VisiLogicGenerators.Core/Resources", "CoreText" },
        { "src/VisiLogicGenerators.Core/Resources", "ManifestText" },
        { "src/VisiLogicGenerators.Core/Resources", "ProjectText" },
        { "src/VisiLogicGenerators.Core/Resources", "GraphText" },
    };

    [Theory]
    [MemberData(nameof(ResourceSets))]
    public void Satellites_HaveSameKeysAsNeutralResource(string directory, string baseName)
    {
        var neutral = Load(directory, baseName, null);
        Assert.NotEmpty(neutral);

        foreach (var language in Languages)
        {
            var translated = Load(directory, baseName, language);

            Assert.Empty(neutral.Keys.Except(translated.Keys, StringComparer.Ordinal));
            Assert.Empty(translated.Keys.Except(neutral.Keys, StringComparer.Ordinal));
        }
    }

    [Theory]
    [MemberData(nameof(ResourceSets))]
    public void Satellites_HaveSamePlaceholderIndicesPerKey(string directory, string baseName)
    {
        var neutral = Load(directory, baseName, null);

        foreach (var language in Languages)
        {
            var translated = Load(directory, baseName, language);
            foreach (var (key, value) in neutral)
            {
                if (!translated.TryGetValue(key, out var other))
                {
                    continue;
                }

                Assert.True(
                    Placeholders(value).SetEquals(Placeholders(other)),
                    $"Key '{key}' has different placeholder indices in '{language}'.");
            }
        }
    }

    [Theory]
    [MemberData(nameof(ResourceSets))]
    public void AllLanguages_HaveNoEmptyValues(string directory, string baseName)
    {
        foreach (var language in new string?[] { null, "de", "pl" })
        {
            foreach (var (key, value) in Load(directory, baseName, language))
            {
                Assert.False(string.IsNullOrWhiteSpace(value), $"Key '{key}' is empty in '{language ?? "en"}'.");
            }
        }
    }

    private static HashSet<int> Placeholders(string value) =>
        [.. PlaceholderPattern().Matches(value).Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))];

    private static Dictionary<string, string> Load(string directory, string baseName, string? language)
    {
        var fileName = language is null ? $"{baseName}.resx" : $"{baseName}.{language}.resx";
        var path = Path.Combine(FindRepositoryRoot(), directory.Replace('/', Path.DirectorySeparatorChar), fileName);
        var document = XDocument.Load(path);
        return document.Root!
            .Elements("data")
            .Where(e => e.Attribute("type") is null && e.Attribute("mimetype") is null)
            .ToDictionary(
                e => (string)e.Attribute("name")!,
                e => e.Element("value")?.Value ?? string.Empty,
                StringComparer.Ordinal);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "src", "VisiLogicGenerators.Cli", "Resources")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException($"Resource directory src/VisiLogicGenerators.Cli/Resources not found above {AppContext.BaseDirectory}.");
    }

    [GeneratedRegex(@"\{(\d+)(?:[,:][^}]*)?\}")]
    private static partial Regex PlaceholderPattern();
}
