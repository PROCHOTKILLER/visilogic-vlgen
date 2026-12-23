using System.Globalization;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>One complete read of a VisiLogic file: the report for comparisons and texts, and the raw rows for the dependency graph.</summary>
internal sealed record ProjectReading(InspectionReport Report, InspectionSnapshot Snapshot, IReadOnlyList<ToolIssue> Issues)
{
    // [ARCHITECTURE AND ADR]
    // Comparisons need the element details of all screens, and the list of screen Ids is known only after reading Pages. Therefore
    // the database is read once with DisplayDetails=true (element Binary is loaded only when the displays section is needed), and
    // the Ids of all pages are passed to InspectionBuilder as "displays".

    /// <summary>Reads the file through a working copy in %TEMP%; the source file is opened for reading only.</summary>
    /// <param name="database">Database provider options.</param>
    /// <param name="path">Path of a .vlp, .vlx, .vld or .udb file.</param>
    /// <param name="sections">Report sections to build; <see cref="InspectSections.Displays"/> includes the details of all elements.</param>
    /// <param name="operandRefs">Also reads the operands from the HMI, trend and curve columns (needed for <c>xref</c> and the graph).</param>
    public static ProjectReading Read(VisiLogicDatabaseOptions database, string path, InspectSections sections, bool operandRefs = false)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(Msg.Format(CoreText.Common_FileMissing, path), path);
        }

        var wantDisplays = sections.HasFlag(InspectSections.Displays);
        var work = HmiVldArchive.CreateWorkDirectory("vlgen_read");
        try
        {
            var source = VisiLogicContainer.Extract(path, work);
            var options = wantDisplays || operandRefs
                ? new InspectionReadOptions { DisplayDetails = wantDisplays, OperandRefs = operandRefs }
                : null;
            var snapshot = InspectionReader.Read(database, source.DatabasePath, source.Kind, sections.HasFlag(InspectSections.Ladder), options);
            var displays = wantDisplays
                ? snapshot.Pages.Select(p => p.Id.ToString(CultureInfo.InvariantCulture)).ToList()
                : null;
            var result = InspectionBuilder.Build(Path.GetFullPath(path), source, snapshot, sections, null, displays);
            return new ProjectReading(result.Report, snapshot, result.Issues);
        }
        finally
        {
            HmiVldArchive.TryDeleteDirectory(work);
        }
    }

    /// <summary>Joins the read findings of a compared pair; the prefix says which file a finding belongs to.</summary>
    public static IReadOnlyList<ToolIssue> MergeIssues(ProjectReading before, ProjectReading after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        return
        [
            .. before.Issues.Select(issue => issue with { Message = "[base] " + issue.Message }),
            .. after.Issues.Select(issue => issue with { Message = "[file] " + issue.Message }),
        ];
    }
}
