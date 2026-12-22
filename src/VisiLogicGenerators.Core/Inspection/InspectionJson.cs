using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Serialization of <see cref="InspectionReport"/> to <see cref="JsonNode"/> (camelCase, null fields omitted).</summary>
public static class InspectionJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    public static JsonNode ToJson(InspectionReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return JsonSerializer.SerializeToNode(report, Options)
            ?? throw new InvalidOperationException(CoreText.Common_SerializationNull);
    }

    /// <summary>Serialization of the <c>xref</c> report with the same options (camelCase, null fields omitted).</summary>
    public static JsonNode ToJson(Xref.XrefReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return JsonSerializer.SerializeToNode(report, Options)
            ?? throw new InvalidOperationException(CoreText.Common_SerializationNull);
    }
}
