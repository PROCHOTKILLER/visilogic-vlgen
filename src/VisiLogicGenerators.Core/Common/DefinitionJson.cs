using System.Text.Json;
using System.Text.Json.Serialization;

namespace VisiLogicGenerators.Core.Common;

/// <summary>Wspólne wczytywanie plików definicji JSON (komentarze i końcowe przecinki dozwolone, literówki w nazwach pól są błędem).</summary>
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
                ?? throw new InvalidDataException($"{sourceName}: plik JSON jest pusty.");
        }
        catch (JsonException ex)
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Numery linii z System.Text.Json liczone są od zera; użytkownikowi podajemy numer od jedynki.
            var line = ex.LineNumber is { } n ? $" (linia {n + 1})" : string.Empty;
            throw new InvalidDataException($"{sourceName}: niepoprawny JSON{line}: {ex.Message}", ex);
        }
    }
}

/// <summary>Akceptuje tekst albo liczbę JSON jako tekst (np. stała <c>50</c> i <c>"50"</c>).</summary>
public sealed class FlexibleTextConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Number => System.Text.Encoding.UTF8.GetString(reader.ValueSpan),
            JsonTokenType.Null => null,
            _ => throw new JsonException("Oczekiwano tekstu lub liczby."),
        };

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value);
    }
}
