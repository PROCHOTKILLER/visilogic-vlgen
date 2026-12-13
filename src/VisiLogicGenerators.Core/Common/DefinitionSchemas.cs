using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization.Metadata;
using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Operands;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Common;

/// <summary>Schematy JSON (draft 2020-12) plików wejściowych generatorów, wyprowadzone z klas definicji.</summary>
/// <remarks>
/// [ARCHITEKTURA I ADR]
/// Schemat powstaje z tych samych klas, które deserializują wejście (JsonSchemaExporter), więc nie rozjeżdża się z kodem.
/// Opisy pól pochodzą z atrybutów <see cref="DescriptionAttribute"/> na klasach definicji.
/// </remarks>
public static class DefinitionSchemas
{
    private const string SchemaUri = "https://json-schema.org/draft/2020-12/schema";

    private static readonly Dictionary<string, Type> Types = new(StringComparer.Ordinal)
    {
        ["operands"] = typeof(OperandsDefinition),
        ["subroutine"] = typeof(SubroutineDefinition),
        ["datatable"] = typeof(DataTableDefinition),
        ["display"] = typeof(HmiDisplayDefinition),
        ["project"] = typeof(ProjectManifest),
    };

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Deserializacja jest bez rozróżniania wielkości liter, więc w schemacie wystarczy jedna, camelCase'owa pisownia pól.
    private static readonly JsonSerializerOptions SchemaOptions = new(DefinitionJson.Options)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    private static readonly JsonSchemaExporterOptions ExporterOptions = new()
    {
        TransformSchemaNode = TransformNode,
    };

    /// <summary>Nazwy dostępnych schematów (argument polecenia <c>vlgen schema</c>).</summary>
    public static IReadOnlyList<string> Names { get; } = ["operands", "subroutine", "datatable", "display", "project"];

    /// <summary>Zwraca nowy schemat dla podanej nazwy; nieznana nazwa to <see cref="ArgumentException"/> z listą dozwolonych.</summary>
    public static JsonObject Get(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!Types.TryGetValue(name, out var type))
        {
            throw new ArgumentException($"Nieznany schemat '{name}' (dozwolone: {string.Join(", ", Names)}).", nameof(name));
        }

        var generated = JsonSchemaExporter.GetJsonSchemaAsNode(SchemaOptions, type, ExporterOptions);
        var source = generated as JsonObject ?? new JsonObject();

        // Nagłówek (`$schema`, `title`) na początku obiektu; pozostałe węzły przenoszone, bo JsonNode ma jednego rodzica.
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
        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Schemat logiczny `true` (JsonElement, własne konwertery) zamieniamy na pusty obiekt, by dało się dopisać opis i typy.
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

        return provider.GetCustomAttributes(typeof(DescriptionAttribute), inherit: true)
            .OfType<DescriptionAttribute>()
            .Select(a => a.Description)
            .FirstOrDefault(d => !string.IsNullOrEmpty(d));
    }
}
