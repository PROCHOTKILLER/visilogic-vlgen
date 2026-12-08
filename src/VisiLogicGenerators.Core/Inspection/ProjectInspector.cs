using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.HmiDisplays;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Fasada polecenia <c>inspect</c>: wydobycie bazy do katalogu roboczego, odczyt i agregacja (plik źródłowy nie jest zmieniany).</summary>
public static class ProjectInspector
{
    /// <param name="subroutine">Opcjonalna nazwa funkcji ograniczająca sekcję <c>ladder</c>.</param>
    public static InspectionResult Inspect(VisiLogicDatabaseOptions database, string path, InspectSections sections, string? subroutine = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Brak pliku: {path}", path);
        }

        var work = HmiVldArchive.CreateWorkDirectory("vlgen_inspect");
        try
        {
            var source = VisiLogicContainer.Extract(path, work);
            var snapshot = InspectionReader.Read(database, source.DatabasePath, source.Kind, sections.HasFlag(InspectSections.Ladder));
            return InspectionBuilder.Build(Path.GetFullPath(path), source, snapshot, sections, subroutine);
        }
        finally
        {
            HmiVldArchive.TryDeleteDirectory(work);
        }
    }
}
