using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Serializacja <see cref="InspectionReport"/> do <see cref="JsonNode"/> (camelCase, bez pól null).</summary>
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
            ?? throw new InvalidOperationException("Serializacja raportu zwróciła null.");
    }

    /// <summary>Serializacja raportu <c>xref</c> tymi samymi opcjami (camelCase, bez pól null).</summary>
    public static JsonNode ToJson(Xref.XrefReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return JsonSerializer.SerializeToNode(report, Options)
            ?? throw new InvalidOperationException("Serializacja raportu zwróciła null.");
    }
}
