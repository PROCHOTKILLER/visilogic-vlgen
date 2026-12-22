using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Localization;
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

        var before = Read(database, basePath, sections);
        var after = Read(database, filePath, sections);

        var issues = new List<ToolIssue>();
        foreach (var issue in before.Issues)
        {
            issues.Add(issue with { Message = "[base] " + issue.Message });
        }

        foreach (var issue in after.Issues)
        {
            issues.Add(issue with { Message = "[file] " + issue.Message });
        }

        return new ProjectDiffResult(ProjectDiffBuilder.Build(before.Report, after.Report, sections), issues);
    }

    // [ARCHITECTURE AND ADR]
    // Diff needs the element details of all screens, and the list of screen Ids is known only after reading Pages. Therefore
    // the database is read once with DisplayDetails=true (element Binary is loaded only when the displays section is needed), and
    // the Ids of all pages are passed to InspectionBuilder as "displays".
    private static InspectionResult Read(VisiLogicDatabaseOptions database, string path, DiffSections sections)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(Msg.Format(CoreText.Common_FileMissing, path), path);
        }

        var wantDisplays = sections.HasFlag(DiffSections.Displays);
        var wantLadder = sections.HasFlag(DiffSections.Ladder);
        var inspect = InspectSections.None;
        if (sections.HasFlag(DiffSections.Operands))
        {
            inspect |= InspectSections.Operands;
        }

        if (wantLadder)
        {
            inspect |= InspectSections.Ladder;
        }

        if (wantDisplays)
        {
            inspect |= InspectSections.Displays;
        }

        if (sections.HasFlag(DiffSections.Hardware))
        {
            inspect |= InspectSections.Hardware;
        }

        var work = HmiVldArchive.CreateWorkDirectory("vlgen_diff");
        try
        {
            var source = VisiLogicContainer.Extract(path, work);
            var options = wantDisplays ? new InspectionReadOptions { DisplayDetails = true } : null;
            var snapshot = InspectionReader.Read(database, source.DatabasePath, source.Kind, wantLadder, options);
            var displays = wantDisplays
                ? snapshot.Pages.Select(p => p.Id.ToString(CultureInfo.InvariantCulture)).ToList()
                : null;
            return InspectionBuilder.Build(Path.GetFullPath(path), source, snapshot, inspect, null, displays);
        }
        finally
        {
            HmiVldArchive.TryDeleteDirectory(work);
        }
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
        return JsonSerializer.SerializeToNode(report, Options)
            ?? throw new InvalidOperationException(CoreText.Common_SerializationNull);
    }
}
