using VisiLogicGenerators.Core.Projects.Scaffold;
using static VisiLogicGenerators.Tests.ScaffoldTestData;

namespace VisiLogicGenerators.Tests;

public sealed class ModelPackCatalogTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "vlgen_catalog_" + Guid.NewGuid().ToString("N"));

    public ModelPackCatalogTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private void Save(string id, string? cpu, string? io, ModelPackSchema? schema = null)
    {
        var pack = Pack(id, cpu, io, schema);
        ModelPackSerializer.Save(pack, Path.Combine(_directory, ModelPackId.ToFileName(id)));
    }

    [Fact]
    public void List_MissingDirectory_ReturnsEmptyListing()
    {
        var listing = new ModelPackCatalog(Path.Combine(_directory, "brak")).List();

        Assert.Empty(listing.Packs);
        Assert.Empty(listing.Problems);
    }

    [Fact]
    public void List_ReturnsPacksSortedByIdAndReportsBrokenFiles()
    {
        Save("V570-57", "V570-57", null);
        Save("V350-35-R34", "V350-35", "V350-35-R34");
        File.WriteAllBytes(Path.Combine(_directory, "uszkodzona" + ModelPackId.FileExtension), [1, 2, 3]);

        var listing = new ModelPackCatalog(_directory).List();

        Assert.Equal(new[] { "V350-35-R34", "V570-57" }, listing.Packs.Select(p => p.Id));
        Assert.Single(listing.Problems);
    }

    [Theory]
    [InlineData("V350-35-R34")]
    [InlineData("v350-35-r34")]
    [InlineData("V350-35")]
    [InlineData("  v350-35  ")]
    public void Resolve_FindsPackByIdOrCpuIgnoringCase(string query)
    {
        Save("V350-35-R34", "V350-35", "V350-35-R34");

        var info = new ModelPackCatalog(_directory).Resolve(query);

        Assert.Equal("V350-35-R34", info.Id);
    }

    [Fact]
    public void Resolve_FindsPackByIoOfSnapInModel()
    {
        Save("V-1210_V200-18-E1", "V-1210", "V200-18-E1");

        var info = new ModelPackCatalog(_directory).Resolve("v200-18-e1");

        Assert.Equal("V-1210_V200-18-E1", info.Id);
    }

    [Fact]
    public void Resolve_PrefersExactIdOverCpuMatches()
    {
        Save("V350-35", "V350-35", null);
        Save("V350-35-R34", "V350-35", "V350-35-R34");

        var info = new ModelPackCatalog(_directory).Resolve("V350-35");

        Assert.Equal("V350-35", info.Id);
    }

    [Fact]
    public void Resolve_AmbiguousCpu_ThrowsWithCandidateList()
    {
        Save("V-1210_V200-18-E1", "V-1210", "V200-18-E1");
        Save("V-1210_V200-18-E4", "V-1210", "V200-18-E4");

        var exception = Assert.Throws<ArgumentException>(() => new ModelPackCatalog(_directory).Resolve("V-1210"));

        Assert.Contains("V-1210_V200-18-E1", exception.Message, StringComparison.Ordinal);
        Assert.Contains("V-1210_V200-18-E4", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Resolve_Unknown_ThrowsWithAvailableIds()
    {
        Save("V570-57", "V570-57", null);

        var exception = Assert.Throws<ArgumentException>(() => new ModelPackCatalog(_directory).Resolve("V999"));

        Assert.Contains("V570-57", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void List_FlagsManifestSupportFromSchema()
    {
        Save("PELNY", "PELNY", null, FullRequirementsSchema());
        Save("PUSTY", "PUSTY", null);

        var packs = new ModelPackCatalog(_directory).List().Packs.ToDictionary(p => p.Id);

        Assert.True(packs["PELNY"].ManifestSupported);
        Assert.Empty(packs["PELNY"].MissingForManifest);
        Assert.False(packs["PUSTY"].ManifestSupported);
        Assert.NotEmpty(packs["PUSTY"].MissingForManifest);
    }

    [Theory]
    [InlineData("V350-35", "V350-35-R34", "V350-35-R34")]
    [InlineData("v350-35", "V350-35-R34", "V350-35-R34")]
    [InlineData("V-1210", "V200-18-E1", "V-1210_V200-18-E1")]
    [InlineData("V570-57", null, "V570-57")]
    [InlineData("V570-57", "  ", "V570-57")]
    [InlineData(null, "V200-18-E1", "V200-18-E1")]
    public void ModelPackId_Compose_FollowsIdentifierRule(string? cpu, string? io, string expected)
    {
        Assert.Equal(expected, ModelPackId.Compose(cpu, io));
    }

    [Fact]
    public void ModelPackId_Compose_WithoutAnyModel_Throws()
    {
        Assert.Throws<ArgumentException>(() => ModelPackId.Compose(null, null));
    }

    [Fact]
    public void ModelPackId_ToFileName_ReplacesInvalidCharacters()
    {
        var name = ModelPackId.ToFileName("V1/2:3");

        Assert.Equal("V1_2_3" + ModelPackId.FileExtension, name);
    }
}
