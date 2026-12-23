using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Graph;

/// <summary>JSON form of <see cref="ImpactReport"/> (camelCase, null fields omitted).</summary>
public static class ImpactJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    public static JsonNode ToJson(ImpactReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return JsonSerializer.SerializeToNode(report, Options)
            ?? throw new InvalidOperationException(CoreText.Common_SerializationNull);
    }
}
