using System.IO.Compression;
using VisiLogicGenerators.Core.Projects;

namespace VisiLogicGenerators.Tests;

public sealed class ProjectArchiveCreateTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "vlgen_archive_" + Guid.NewGuid().ToString("N"));

    public ProjectArchiveCreateTests()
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

    private string WriteDatabase(int length)
    {
        var path = Path.Combine(_directory, "baza.udb");
        var bytes = new byte[length];
        new Random(12345).NextBytes(bytes);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public void Create_WritesSingleEntryWithIdenticalBytes()
    {
        var database = WriteDatabase(200_000);
        var output = Path.Combine(_directory, "wynik.vlp");

        ProjectArchive.Create(database, output);

        using var archive = ZipFile.OpenRead(output);
        var entry = Assert.Single(archive.Entries);
        Assert.Equal("Current_OPLC.udb", entry.FullName);
        using var stream = entry.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        Assert.Equal(File.ReadAllBytes(database), memory.ToArray());
    }

    [Fact]
    public void Create_UsesCustomEntryName()
    {
        var database = WriteDatabase(1_000);
        var output = Path.Combine(_directory, "wynik.vlp");

        ProjectArchive.Create(database, output, "Inna.udb");

        using var archive = ZipFile.OpenRead(output);
        Assert.Equal("Inna.udb", Assert.Single(archive.Entries).FullName);
    }

    [Fact]
    public void Create_OverwritesExistingFileAndLeavesNoTemporaryFile()
    {
        var database = WriteDatabase(1_000);
        var output = Path.Combine(_directory, "wynik.vlp");
        File.WriteAllText(output, "stara zawartosc");

        ProjectArchive.Create(database, output);

        using var archive = ZipFile.OpenRead(output);
        Assert.Single(archive.Entries);
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public void Create_MissingDatabase_ThrowsAndDoesNotCreateOutput()
    {
        var output = Path.Combine(_directory, "wynik.vlp");

        Assert.ThrowsAny<IOException>(() => ProjectArchive.Create(Path.Combine(_directory, "brak.udb"), output));

        Assert.False(File.Exists(output));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }
}
