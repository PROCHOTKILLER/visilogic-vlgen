using System.Text.Json;
using System.Text.Json.Serialization;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Common;

/// <summary>Shared loading of JSON definition files (comments and trailing commas allowed, misspelled field names are an error).</summary>
public static class DefinitionJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static T Load<T>(string path)
        where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Parse<T>(File.ReadAllText(path, System.Text.Encoding.UTF8), Path.GetFileName(path));
    }

    public static T Parse<T>(string json, string sourceName)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options)
                ?? throw new InvalidDataException(Msg.Format(CoreText.Common_JsonEmpty, sourceName));
        }
        catch (JsonException ex)
        {
            // [ERROR HANDLING AND EDGE CASES]
            // System.Text.Json line numbers are zero based; the user gets one based numbers.
            var line = ex.LineNumber is { } n ? Msg.Format(CoreText.Common_JsonLine, n + 1) : string.Empty;
            throw new InvalidDataException(Msg.Format(CoreText.Common_JsonInvalid, sourceName, line, ex.Message), ex);
        }
    }
}

/// <summary>Accepts a JSON string or number as text (e.g. the constant <c>50</c> and <c>"50"</c>).</summary>
public sealed class FlexibleTextConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Number => System.Text.Encoding.UTF8.GetString(reader.ValueSpan),
            JsonTokenType.Null => null,
            _ => throw new JsonException(CoreText.Common_JsonTextOrNumberExpected),
        };

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value);
    }
}
