using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Diff;

/// <summary>Text form of a project together with the read findings.</summary>
public sealed record ProjectTextResult(string Text, IReadOnlyList<ToolIssue> Issues);

/// <summary>Facade of <c>textconv</c>: reads a VisiLogic file (read only) and renders it with <see cref="ProjectTextWriter"/>.</summary>
public static class ProjectTextConverter
{
    /// <summary>Text files need no conversion, so only VisiLogic files are accepted.</summary>
    public static ProjectTextResult Convert(VisiLogicDatabaseOptions database, string path)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (GitDiffer.KindOf(path) != FileDiffKind.Semantic)
        {
            throw new InvalidDataException(Msg.Format(CoreText.TextConv_Unsupported, System.IO.Path.GetExtension(path)));
        }

        var reading = ProjectReading.Read(database, path, InspectSections.All | InspectSections.Ladder);
        return new ProjectTextResult(ProjectTextWriter.Write(reading.Report), reading.Issues);
    }
}
