using System.Text.Json;
using System.Text.Json.Nodes;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Subroutines;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Tests;

/// <summary>Contract for the AI agent: input schemas, JSON result envelope and validation error locations.</summary>
public sealed class AgentContractTests
{
    public static TheoryData<string, string[]> SchemaProperties => new()
    {
        { "operands", ["operands"] },
        { "subroutine", ["name", "rungs"] },
        { "datatable", ["tables"] },
        { "display", ["displays"] },
        { "project", ["operands", "subroutines", "append", "displays", "trends", "dataTables"] },
    };

    [Theory]
    [MemberData(nameof(SchemaProperties))]
    public void Schema_HasDraftHeaderAndCamelCaseProperties(string name, string[] expectedProperties)
    {
        var schema = DefinitionSchemas.Get(name);

        Assert.NotNull(schema["$schema"]);
        var properties = Assert.IsType<JsonObject>(schema["properties"]);
        foreach (var expected in expectedProperties)
        {
            Assert.True(properties.ContainsKey(expected), $"Schema '{name}' does not contain the property '{expected}'.");
        }
    }

    [Fact]
    public void Names_AllResolveToSchemas()
    {
        foreach (var name in DefinitionSchemas.Names)
        {
            Assert.IsType<JsonObject>(DefinitionSchemas.Get(name));
        }
    }

    [Fact]
    public void SubroutineSchema_LeftAllowsNumberAndString_AndTypeHasDescription()
    {
        var schema = DefinitionSchemas.Get("subroutine");

        var left = FindProperties(schema, "left").ToList();
        Assert.NotEmpty(left);
        Assert.Contains(left, node => TypeNames(node).Contains("number") && TypeNames(node).Contains("string"));

        var type = FindProperties(schema, "type").ToList();
        Assert.NotEmpty(type);
        Assert.Contains(type, node => node is JsonObject o && o["description"] is not null);
    }

    [Fact]
    public void Get_UnknownName_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => DefinitionSchemas.Get("nieznany"));
    }

    [Fact]
    public void Serialize_ErrorResult_ProducesEnvelopeAndOnlyAscii()
    {
        var result = new ToolResult("subroutine") { ExitCode = 3 };
        result.Issues.Add(new ToolIssue(ToolIssueSeverity.Error, ToolIssueCodes.InputInvalid, "zażółć gęślą jaźń", "rungs[0]"));
        result.Messages.Add("Błąd: zażółć gęślą jaźń");

        var json = ToolResultJson.Serialize(result, "2.0.0-test");

        Assert.All(json, c => Assert.True(c < 128, $"Non-ASCII character (U+{(int)c:X4}) in the JSON envelope."));
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal(ToolResult.SchemaVersion, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("vlgen", root.GetProperty("tool").GetString());
        Assert.Equal("en", root.GetProperty("language").GetString());
        Assert.False(root.GetProperty("ok").GetBoolean());
        Assert.Equal(3, root.GetProperty("exitCode").GetInt32());
        var issue = root.GetProperty("issues")[0];
        Assert.Equal("error", issue.GetProperty("severity").GetString());
        Assert.Equal("INPUT_INVALID", issue.GetProperty("code").GetString());
        Assert.Equal("rungs[0]", issue.GetProperty("location").GetString());
    }

    [Fact]
    public void Resolve_EmptyRungs_ReportsIssueWithLocation()
    {
        var definition = SubroutineDefinition.Parse("""{"name":"X","rungs":[]}""");

        var ex = Assert.Throws<DefinitionException>(() => definition.Resolve());

        Assert.Contains(ex.Issues, issue => issue.Location == "rungs");
    }

    [Fact]
    public void AddVerification_ReportWithError_SetsExitCode3AndCarriesCode()
    {
        var report = new VerificationReport("plik.vlx");
        report.Error("VLX001", "brak pliku", "plik.vlx");
        var result = new ToolResult("verify");

        result.AddVerification(report);

        Assert.Equal(3, result.ExitCode);
        Assert.False(result.Ok);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("VLX001", issue.Code);
        Assert.Equal(ToolIssueSeverity.Error, issue.Severity);
    }

    private static IEnumerable<JsonNode> FindProperties(JsonNode? node, string propertyName)
    {
        if (node is JsonObject obj)
        {
            foreach (var (key, value) in obj)
            {
                if (key == "properties" && value is JsonObject properties && properties[propertyName] is { } found)
                {
                    yield return found;
                }

                foreach (var nested in FindProperties(value, propertyName))
                {
                    yield return nested;
                }
            }
        }
        else if (node is JsonArray array)
        {
            foreach (var item in array)
            {
                foreach (var nested in FindProperties(item, propertyName))
                {
                    yield return nested;
                }
            }
        }
    }

    private static List<string> TypeNames(JsonNode node)
    {
        var names = new List<string>();
        if (node is JsonObject obj)
        {
            if (obj["type"] is JsonArray array)
            {
                names.AddRange(array.Select(item => item?.GetValue<string>() ?? string.Empty));
            }
            else if (obj["type"] is JsonValue value && value.TryGetValue<string>(out var single))
            {
                names.Add(single);
            }
        }

        return names;
    }
}
