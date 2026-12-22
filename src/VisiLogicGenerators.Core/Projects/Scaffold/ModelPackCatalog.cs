using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>Description of a model pack found in the directory (without row data).</summary>
/// <param name="Id">Pack identifier.</param>
/// <param name="Cpu">Unit model or null.</param>
/// <param name="Io">I/O configuration or null.</param>
/// <param name="PlcModel">Model name for display.</param>
/// <param name="DatabaseVersion">Database version or null.</param>
/// <param name="ManifestSupported">Whether the schema meets the manifest write requirements.</param>
/// <param name="MissingForManifest">Missing tables and columns ("Table" or "Table.Column").</param>
/// <param name="Path">Full path of the pack file.</param>
/// <param name="Bytes">Size of the pack file.</param>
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

/// <summary>Result of scanning the pack directory: the packs found and the files that could not be loaded.</summary>
public sealed record ModelPackListing(IReadOnlyList<ModelPackInfo> Packs, IReadOnlyList<string> Problems);

/// <summary>Lookup of model packs in a directory (by default <c>&lt;templates&gt;\models\</c>).</summary>
public sealed class ModelPackCatalog
{
    public ModelPackCatalog(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        Directory = System.IO.Path.GetFullPath(directory);
    }

    /// <summary>The directory with the packs.</summary>
    public string Directory { get; }

    // [ERROR HANDLING AND EDGE CASES]
    // A missing directory means an empty list (a fresh installation without packs); a damaged file goes to Problems and does not stop the scan.
    /// <summary>Loads the packs from the directory (files <c>*.vlmodel.json.gz</c>) sorted by Id.</summary>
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

    /// <summary>Description of a loaded pack, including the assessment of manifest support.</summary>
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
            // [ERROR HANDLING AND EDGE CASES]
            // The size is auxiliary information; its absence does not invalidate the pack.
        }

        return new ModelPackInfo(pack.Id, pack.Cpu, pack.Io, pack.PlcModel, pack.DatabaseVersion, missing.Count == 0, missing, path, bytes);
    }

    // [INTENT AND RATIONALE]
    // First the exact Id (e.g. V350-35-R34 is also an Io), only then Cpu or Io. Several packs with the same Cpu
    // (e.g. V-1210 with different snap-ins) have no unambiguous result, so an error with the list of candidates is returned.
    /// <summary>Finds a pack by Id, Cpu or Io (case-insensitive); no match and an ambiguous match give an <see cref="ArgumentException"/>.</summary>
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
            var available = listing.Packs.Count == 0 ? ProjectText.Scaffold_NoPacks : string.Join(", ", listing.Packs.Select(p => p.Id));
            throw new ArgumentException(Msg.Format(ProjectText.Scaffold_PackNotFound, name, Directory, available));
        }

        throw new ArgumentException(
            Msg.Format(ProjectText.Scaffold_AmbiguousModel, name, string.Join(", ", candidates.Select(p => p.Id))));
    }

    /// <summary>Loads the pack described by <paramref name="info"/>.</summary>
    public static ModelPack Load(ModelPackInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return ModelPackSerializer.Load(info.Path);
    }
}
