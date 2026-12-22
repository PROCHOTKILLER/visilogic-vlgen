using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Inspection.Xref;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Facade of the <c>inspect</c> and <c>xref</c> commands: extracts the database to a work directory, reads and aggregates it (the source file is not modified).</summary>
public static class ProjectInspector
{
    /// <param name="subroutine">Optional function name limiting the <c>ladder</c> section.</param>
    /// <param name="displays">Optional list of screens (Id or name) with element details in the <c>displays</c> section.</param>
    public static InspectionResult Inspect(
        VisiLogicDatabaseOptions database,
        string path,
        InspectSections sections,
        string? subroutine = null,
        IReadOnlyList<string>? displays = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        EnsureFileExists(path);

        var work = HmiVldArchive.CreateWorkDirectory("vlgen_inspect");
        try
        {
            var source = VisiLogicContainer.Extract(path, work);
            var options = displays is { Count: > 0 } && sections.HasFlag(InspectSections.Displays)
                ? new InspectionReadOptions { DisplayDetails = true }
                : null;
            var snapshot = InspectionReader.Read(database, source.DatabasePath, source.Kind, sections.HasFlag(InspectSections.Ladder), options);
            return InspectionBuilder.Build(Path.GetFullPath(path), source, snapshot, sections, subroutine, displays);
        }
        finally
        {
            HmiVldArchive.TryDeleteDirectory(work);
        }
    }

    /// <summary>Finds operand uses (ladder, HMI, trends) in a project file (read-only).</summary>
    public static XrefResult CrossReference(VisiLogicDatabaseOptions database, string path, IReadOnlyList<XrefOperandSpec> queries)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        EnsureFileExists(path);

        var work = HmiVldArchive.CreateWorkDirectory("vlgen_xref");
        try
        {
            var source = VisiLogicContainer.Extract(path, work);
            var snapshot = InspectionReader.Read(
                database,
                source.DatabasePath,
                source.Kind,
                includeLadder: true,
                options: new InspectionReadOptions { OperandRefs = true });
            return XrefBuilder.Build(Path.GetFullPath(path), InspectionBuilder.KindName(source.Kind), snapshot, queries);
        }
        finally
        {
            HmiVldArchive.TryDeleteDirectory(work);
        }
    }

    private static void EnsureFileExists(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(Msg.Format(CoreText.Common_FileMissing, path), path);
        }
    }
}
