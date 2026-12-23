using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Diff;
using VisiLogicGenerators.Core.Inspection;

namespace VisiLogicGenerators.Core.Graph;

/// <summary>Facade of <c>vlgen impact</c>.</summary>
public static class ProjectImpact
{
    private const InspectSections Sections =
        InspectSections.Operands | InspectSections.Ladder | InspectSections.Displays | InspectSections.Hardware;

    /// <param name="database">Database access options.</param>
    /// <param name="basePath">Base project (the "before" side).</param>
    /// <param name="filePath">Compared project (the "after" side).</param>
    /// <param name="depth">Number of rungs followed from a changed value towards the outputs.</param>
    /// <param name="baseName">Name shown as the base instead of the file path, e.g. a revision of a temporary file.</param>
    public static ImpactResult Analyze(
        VisiLogicDatabaseOptions database, string basePath, string filePath, int depth = 2, string? baseName = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(basePath);
        ArgumentNullException.ThrowIfNull(filePath);
        ArgumentOutOfRangeException.ThrowIfNegative(depth);

        var before = ProjectReading.Read(database, basePath, Sections, operandRefs: true);
        var after = ProjectReading.Read(database, filePath, Sections, operandRefs: true);
        var diff = ProjectDiffBuilder.Build(before.Report, after.Report, DiffSections.All);
        var result = ImpactAnalyzer.Analyze(before, after, diff, depth);
        var report = baseName is null ? result.Report : result.Report with { Base = baseName };

        // [INTENT AND RATIONALE] What the file cannot prove must be visible as findings, not only as a number in the summary.
        return new ImpactResult(
            report,
            [.. ProjectReading.MergeIssues(before, after), .. result.Issues, .. ProjectGrapher.Findings(report.Unknown)]);
    }
}
