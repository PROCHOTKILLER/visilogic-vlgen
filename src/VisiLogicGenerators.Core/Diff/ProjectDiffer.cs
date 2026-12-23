using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Diff;

/// <summary>Comparison report together with the read findings of both files (INS… codes).</summary>
public sealed record ProjectDiffResult(ProjectDiffReport Report, IReadOnlyList<ToolIssue> Issues);

/// <summary>
/// Facade of the <c>diff</c> command: reads two files (read only, working copies as in <c>inspect</c>) and compares them
/// with <see cref="ProjectDiffBuilder"/>.
/// </summary>
public static class ProjectDiffer
{
    public static ProjectDiffResult Diff(VisiLogicDatabaseOptions database, string basePath, string filePath, DiffSections sections)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(basePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var inspect = ToInspectSections(sections);
        var before = ProjectReading.Read(database, basePath, inspect);
        var after = ProjectReading.Read(database, filePath, inspect);

        return new ProjectDiffResult(
            ProjectDiffBuilder.Build(before.Report, after.Report, sections),
            ProjectReading.MergeIssues(before, after));
    }

    private static InspectSections ToInspectSections(DiffSections sections)
    {
        var inspect = InspectSections.None;
        if (sections.HasFlag(DiffSections.Operands))
        {
            inspect |= InspectSections.Operands;
        }

        if (sections.HasFlag(DiffSections.Ladder))
        {
            inspect |= InspectSections.Ladder;
        }

        if (sections.HasFlag(DiffSections.Displays))
        {
            inspect |= InspectSections.Displays;
        }

        if (sections.HasFlag(DiffSections.Hardware))
        {
            inspect |= InspectSections.Hardware;
        }

        return inspect;
    }
}

/// <summary>Serialization of <see cref="ProjectDiffReport"/> to <see cref="JsonNode"/> (camelCase, without null fields).</summary>
public static class ProjectDiffJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    public static JsonNode ToJson(ProjectDiffReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return Serialize(report);
    }

    public static JsonNode ToJson(TextDiffReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return Serialize(report);
    }

    /// <summary><c>{ref, commit, files}</c>; the findings belong to the envelope, not to the data.</summary>
    public static JsonNode ToJson(GitTreeDiff diff)
    {
        ArgumentNullException.ThrowIfNull(diff);
        return new JsonObject
        {
            ["ref"] = diff.Reference,
            ["commit"] = diff.Commit,
            ["files"] = Serialize(diff.Files),
        };
    }

    private static JsonNode Serialize<T>(T value) =>
        JsonSerializer.SerializeToNode(value, Options)
        ?? throw new InvalidOperationException(CoreText.Common_SerializationNull);
}
