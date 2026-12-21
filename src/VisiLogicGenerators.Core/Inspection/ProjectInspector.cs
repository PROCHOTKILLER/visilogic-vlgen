using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Inspection.Xref;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Fasada poleceń <c>inspect</c> i <c>xref</c>: wydobycie bazy do katalogu roboczego, odczyt i agregacja (plik źródłowy nie jest zmieniany).</summary>
public static class ProjectInspector
{
    /// <param name="subroutine">Opcjonalna nazwa funkcji ograniczająca sekcję <c>ladder</c>.</param>
    /// <param name="displays">Opcjonalna lista ekranów (Id albo nazwa) ze szczegółami elementów w sekcji <c>displays</c>.</param>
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

    /// <summary>Wyszukuje użycia operandów (drabinka, HMI, trendy) w pliku projektu (tylko odczyt).</summary>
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
            throw new FileNotFoundException($"Brak pliku: {path}", path);
        }
    }
}
