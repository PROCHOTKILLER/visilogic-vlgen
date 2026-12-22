using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization.Metadata;
using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Operands;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Common;

/// <summary>JSON schemas (draft 2020-12) of the generator input files, derived from the definition classes.</summary>
/// <remarks>
/// [ARCHITECTURE AND ADR]
/// The schema is produced from the same classes that deserialize the input (JsonSchemaExporter), so it cannot drift from the code.
/// Field descriptions come from the <see cref="DescriptionAttribute"/> attributes on the definition classes (English); other UI
/// languages are looked up in the SchemaText satellite resources.
/// </remarks>
public static class DefinitionSchemas
{
    private const string SchemaUri = "https://json-schema.org/draft/2020-12/schema";

    // [ARCHITECTURE AND ADR]
    // There is deliberately no neutral SchemaText.resx: the attribute text is the English source and must not be duplicated.
    private static readonly ResourceManager SchemaText =
        new("VisiLogicGenerators.Core.Resources.SchemaText", typeof(DefinitionSchemas).Assembly);

    private static readonly Dictionary<string, Type> Types = new(StringComparer.Ordinal)
    {
        ["operands"] = typeof(OperandsDefinition),
        ["subroutine"] = typeof(SubroutineDefinition),
        ["datatable"] = typeof(DataTableDefinition),
        ["display"] = typeof(HmiDisplayDefinition),
        ["project"] = typeof(ProjectManifest),
    };

    // [INTENT AND RATIONALE]
    // Deserialization is case-insensitive, so the schema only needs one, camelCase spelling of the fields.
    private static readonly JsonSerializerOptions SchemaOptions = new(DefinitionJson.Options)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    private static readonly JsonSchemaExporterOptions ExporterOptions = new()
    {
        TransformSchemaNode = TransformNode,
    };

    /// <summary>Names of the available schemas (argument of the <c>vlgen schema</c> command).</summary>
    public static IReadOnlyList<string> Names { get; } = ["operands", "subroutine", "datatable", "display", "project"];

    /// <summary>Returns a new schema for the given name; an unknown name is an <see cref="ArgumentException"/> listing the allowed ones.</summary>
    public static JsonObject Get(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!Types.TryGetValue(name, out var type))
        {
            throw new ArgumentException(Msg.Format(CoreText.Common_UnknownSchema, name, string.Join(", ", Names)), nameof(name));
        }

        var generated = JsonSchemaExporter.GetJsonSchemaAsNode(SchemaOptions, type, ExporterOptions);
        var source = generated as JsonObject ?? new JsonObject();

        // Header (`$schema`, `title`) goes first; the remaining nodes are moved because a JsonNode has a single parent.
        var root = new JsonObject
        {
            ["$schema"] = SchemaUri,
            ["title"] = $"vlgen {name} input",
        };
        foreach (var (key, value) in source.ToArray())
        {
            if (key is "$schema" or "title")
            {
                continue;
            }

            source.Remove(key);
            root[key] = value;
        }

        return root;
    }

    private static JsonObject TransformNode(JsonSchemaExporterContext context, JsonNode node)
    {
        // [ERROR HANDLING AND EDGE CASES]
        // A boolean `true` schema (JsonElement, custom converters) becomes an empty object so a description and types can be added.
        var schema = node as JsonObject ?? new JsonObject();

        if (context.PropertyInfo?.CustomConverter is FlexibleTextConverter)
        {
            schema["type"] = new JsonArray("string", "number", "null");
        }

        var description = ReadDescription(context.PropertyInfo?.AttributeProvider)
            ?? ReadDescription(context.TypeInfo.Type);
        if (description is not null)
        {
            schema["description"] = description;
        }

        return schema;
    }

    private static string? ReadDescription(ICustomAttributeProvider? provider)
    {
        if (provider is null)
        {
            return null;
        }

        var english = provider.GetCustomAttributes(typeof(DescriptionAttribute), inherit: true)
            .OfType<DescriptionAttribute>()
            .Select(a => a.Description)
            .FirstOrDefault(d => !string.IsNullOrEmpty(d));
        return english is null ? null : Translate(provider) ?? english;
    }

    // [ERROR HANDLING AND EDGE CASES]
    // A missing satellite assembly or key falls back to the English attribute text and never throws. Parents are walked
    // explicitly (de-DE -> de), because tryParents would also probe the non-existing neutral resource.
    private static string? Translate(ICustomAttributeProvider provider)
    {
        var key = provider switch
        {
            Type type => type.Name,
            MemberInfo member => $"{member.DeclaringType!.Name}_{member.Name}",
            _ => null,
        };
        if (key is null)
        {
            return null;
        }

        for (var culture = CultureInfo.CurrentUICulture;
             culture.Name.Length > 0 && culture.TwoLetterISOLanguageName != "en";
             culture = culture.Parent)
        {
            try
            {
                var text = SchemaText.GetResourceSet(culture, createIfNotExists: true, tryParents: false)?.GetString(key);
                if (!string.IsNullOrEmpty(text))
                {
                    return text;
                }
            }
            catch (MissingManifestResourceException)
            {
                return null;
            }
        }

        return null;
    }
}
