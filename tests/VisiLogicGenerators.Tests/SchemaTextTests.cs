using System.ComponentModel;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Localization;

namespace VisiLogicGenerators.Tests;

/// <summary>
/// Translations of the schema descriptions: SchemaText.de/pl must cover every <c>[Description]</c> of the localized Core areas.
/// English stays in the attribute, so there is deliberately no neutral SchemaText.resx.
/// </summary>
[Collection("UiLanguage")]
public sealed class SchemaTextTests
{
    private static readonly string[] Languages = ["de", "pl"];

    // [TODO]
    // These areas still carry Polish attribute texts; remove an entry when its stage adds the translations.
    private static readonly string[] NotYetLocalizedNamespaces =
    [
        "VisiLogicGenerators.Core.Projects",
        "VisiLogicGenerators.Core.HmiDisplays",
    ];

    [Fact]
    public void Satellites_HaveSameKeysAndNoEmptyValues()
    {
        var german = Load("de");
        var polish = Load("pl");

        Assert.NotEmpty(german);
        Assert.Empty(german.Select(e => e.Key).Except(polish.Select(e => e.Key), StringComparer.Ordinal));
        Assert.Empty(polish.Select(e => e.Key).Except(german.Select(e => e.Key), StringComparer.Ordinal));
        Assert.All(german.Concat(polish), e => Assert.False(string.IsNullOrWhiteSpace(e.Value), $"Key '{e.Key}' is empty."));
    }

    [Fact]
    public void Satellites_CoverEveryDescriptionWithoutOrphans()
    {
        var expected = DescriptionKeys();
        Assert.NotEmpty(expected);

        foreach (var language in Languages)
        {
            var actual = Load(language).Select(e => e.Key).ToArray();

            Assert.Empty(expected.Except(actual, StringComparer.Ordinal));
            Assert.Empty(actual.Except(expected, StringComparer.Ordinal));
        }
    }

    [Fact]
    public void Satellites_HaveUniqueKeys()
    {
        foreach (var language in Languages)
        {
            var keys = Load(language).Select(e => e.Key).ToArray();

            Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
        }
    }

    [Theory]
    [InlineData("de")]
    [InlineData("pl")]
    public void Schema_UnderOtherLanguage_TranslatesDescriptionsOnly(string language)
    {
        try
        {
            UiLanguage.Apply("en");
            var english = DefinitionSchemas.Get("operands");

            UiLanguage.Apply(language);
            var translated = DefinitionSchemas.Get("operands");

            var englishTexts = Descriptions(english);
            var translatedTexts = Descriptions(translated);
            Assert.NotEmpty(englishTexts);
            Assert.Equal(englishTexts.Count, translatedTexts.Count);
            Assert.All(englishTexts.Zip(translatedTexts), pair => Assert.NotEqual(pair.First, pair.Second));
            Assert.Equal(WithoutDescriptions(english), WithoutDescriptions(translated));
        }
        finally
        {
            UiLanguage.Apply("en");
        }
    }

    private static List<string> Descriptions(JsonNode? node) => node switch
    {
        JsonObject obj => [.. obj.SelectMany(p => p.Key == "description" && p.Value is JsonValue value
            ? [value.GetValue<string>()]
            : Descriptions(p.Value))],
        JsonArray array => [.. array.SelectMany(Descriptions)],
        _ => [],
    };

    /// <summary>Schema text with every textual "description" keyword removed; a property that is named description stays.</summary>
    private static string WithoutDescriptions(JsonNode node)
    {
        var copy = node.DeepClone();
        Strip(copy);
        return copy.ToJsonString();

        static void Strip(JsonNode? current)
        {
            switch (current)
            {
                case JsonObject obj:
                    if (obj["description"] is JsonValue)
                    {
                        obj.Remove("description");
                    }

                    foreach (var property in obj)
                    {
                        Strip(property.Value);
                    }

                    break;
                case JsonArray array:
                    foreach (var item in array)
                    {
                        Strip(item);
                    }

                    break;
            }
        }
    }

    private static List<string> DescriptionKeys()
    {
        var types = typeof(DefinitionSchemas).Assembly.GetTypes()
            .Where(t => !NotYetLocalizedNamespaces.Any(n =>
                t.Namespace == n || (t.Namespace?.StartsWith(n + ".", StringComparison.Ordinal) ?? false)));

        var keys = new List<string>();
        foreach (var type in types)
        {
            if (type.GetCustomAttribute<DescriptionAttribute>(inherit: false) is not null)
            {
                keys.Add(type.Name);
            }

            keys.AddRange(type
                .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(p => p.GetCustomAttribute<DescriptionAttribute>(inherit: false) is not null)
                .Select(p => $"{type.Name}_{p.Name}"));
        }

        return keys;
    }

    private static List<KeyValuePair<string, string>> Load(string language)
    {
        var path = Path.Combine(FindRepositoryRoot(), "src", "VisiLogicGenerators.Core", "Resources", $"SchemaText.{language}.resx");
        return [.. XDocument.Load(path).Root!
            .Elements("data")
            .Select(e => new KeyValuePair<string, string>((string)e.Attribute("name")!, e.Element("value")?.Value ?? string.Empty))];
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "src", "VisiLogicGenerators.Core", "Resources")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException($"Resource directory src/VisiLogicGenerators.Core/Resources not found above {AppContext.BaseDirectory}.");
    }
}
