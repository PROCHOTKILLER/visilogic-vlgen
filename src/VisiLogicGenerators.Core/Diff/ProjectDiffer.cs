using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Core.Diff;

/// <summary>Raport porównania razem z ustaleniami odczytu obu plików (kody INS…).</summary>
public sealed record ProjectDiffResult(ProjectDiffReport Report, IReadOnlyList<ToolIssue> Issues);

/// <summary>
/// Fasada polecenia <c>diff</c>: odczyt dwóch plików (tylko odczyt, kopie robocze jak w <c>inspect</c>) i porównanie
/// przez <see cref="ProjectDiffBuilder"/>.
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

    // [ARCHITEKTURA I ADR]
    // Diff potrzebuje szczegółów elementów wszystkich ekranów, a lista Id ekranów jest znana dopiero po odczycie Pages. Dlatego
    // czytamy bazę raz z DisplayDetails=true (Binary elementów wczytywany tylko, gdy sekcja displays jest potrzebna), a do
    // InspectionBuilder przekazujemy Id wszystkich stron jako "displays".
    private static InspectionResult Read(VisiLogicDatabaseOptions database, string path, DiffSections sections)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Brak pliku: {path}", path);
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

/// <summary>Serializacja <see cref="ProjectDiffReport"/> do <see cref="JsonNode"/> (camelCase, bez pól null).</summary>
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
            ?? throw new InvalidOperationException("Serializacja raportu zwróciła null.");
    }
}
