namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>Opis paczki modelu znalezionej w katalogu (bez danych wierszy).</summary>
/// <param name="Id">Identyfikator paczki.</param>
/// <param name="Cpu">Model jednostki albo null.</param>
/// <param name="Io">Konfiguracja I/O albo null.</param>
/// <param name="PlcModel">Nazwa modelu do wyświetlania.</param>
/// <param name="DatabaseVersion">Wersja bazy albo null.</param>
/// <param name="ManifestSupported">Czy schemat spełnia wymagania zapisu manifestu.</param>
/// <param name="MissingForManifest">Brakujące tabele i kolumny („Tabela” lub „Tabela.Kolumna”).</param>
/// <param name="Path">Pełna ścieżka pliku paczki.</param>
/// <param name="Bytes">Rozmiar pliku paczki.</param>
public sealed record ModelPackInfo(
    string Id,
    string? Cpu,
    string? Io,
    string PlcModel,
    int? DatabaseVersion,
    bool ManifestSupported,
    IReadOnlyList<string> MissingForManifest,
    string Path,
    long Bytes);

/// <summary>Wynik przeglądu katalogu paczek: znalezione paczki i pliki, których nie udało się wczytać.</summary>
public sealed record ModelPackListing(IReadOnlyList<ModelPackInfo> Packs, IReadOnlyList<string> Problems);

/// <summary>Wyszukiwanie paczek modelu w katalogu (domyślnie <c>&lt;templates&gt;\models\</c>).</summary>
public sealed class ModelPackCatalog
{
    public ModelPackCatalog(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        Directory = System.IO.Path.GetFullPath(directory);
    }

    /// <summary>Katalog z paczkami.</summary>
    public string Directory { get; }

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Brak katalogu to pusta lista (świeża instalacja bez paczek); uszkodzony plik trafia do Problems i nie przerywa przeglądu.
    /// <summary>Wczytuje paczki z katalogu (pliki <c>*.vlmodel.json.gz</c>) posortowane po Id.</summary>
    public ModelPackListing List()
    {
        var packs = new List<ModelPackInfo>();
        var problems = new List<string>();
        if (!System.IO.Directory.Exists(Directory))
        {
            return new ModelPackListing(packs, problems);
        }

        foreach (var file in System.IO.Directory.EnumerateFiles(Directory, "*" + ModelPackId.FileExtension).Order(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var pack = ModelPackSerializer.Load(file);
                packs.Add(Describe(pack, file));
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                problems.Add($"{System.IO.Path.GetFileName(file)}: {ex.Message}");
            }
        }

        packs.Sort((a, b) => string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase));
        return new ModelPackListing(packs, problems);
    }

    /// <summary>Opis wczytanej paczki wraz z oceną obsługi manifestu.</summary>
    public static ModelPackInfo Describe(ModelPack pack, string path)
    {
        ArgumentNullException.ThrowIfNull(pack);
        var missing = ProjectSchemaRequirements.FindMissing(pack.Schema, pack.DatabaseVersion);
        long bytes = 0;
        try
        {
            bytes = new FileInfo(path).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Rozmiar jest informacją pomocniczą; jego brak nie unieważnia paczki.
        }

        return new ModelPackInfo(pack.Id, pack.Cpu, pack.Io, pack.PlcModel, pack.DatabaseVersion, missing.Count == 0, missing, path, bytes);
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Najpierw dokładny Id (np. V350-35-R34 jest zarazem Io), dopiero potem Cpu lub Io. Kilka paczek z tym samym Cpu
    // (np. V-1210 z różnymi snap-inami) nie ma jednoznacznego wyniku, więc zwracamy błąd z listą kandydatów.
    /// <summary>Znajduje paczkę po Id, Cpu lub Io (bez rozróżniania wielkości liter); brak i niejednoznaczność to <see cref="ArgumentException"/>.</summary>
    public ModelPackInfo Resolve(string query)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        var listing = List();
        var name = query.Trim();

        var byId = listing.Packs.Where(p => string.Equals(p.Id, name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (byId.Count == 1)
        {
            return byId[0];
        }

        var candidates = byId.Count > 1
            ? byId
            : listing.Packs.Where(p =>
                string.Equals(p.Cpu, name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.Io, name, StringComparison.OrdinalIgnoreCase)).ToList();

        if (candidates.Count == 1)
        {
            return candidates[0];
        }

        if (candidates.Count == 0)
        {
            var available = listing.Packs.Count == 0 ? "(brak paczek)" : string.Join(", ", listing.Packs.Select(p => p.Id));
            throw new ArgumentException($"Nie znaleziono paczki modelu '{name}' w {Directory}. Dostępne Id: {available}.");
        }

        throw new ArgumentException(
            $"Model '{name}' jest niejednoznaczny; podaj jedno z Id: {string.Join(", ", candidates.Select(p => p.Id))}.");
    }

    /// <summary>Wczytuje paczkę opisaną przez <paramref name="info"/>.</summary>
    public static ModelPack Load(ModelPackInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return ModelPackSerializer.Load(info.Path);
    }
}
