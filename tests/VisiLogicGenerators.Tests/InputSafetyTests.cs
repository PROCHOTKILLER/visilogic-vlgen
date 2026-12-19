using System.IO.Compression;
using System.Text;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Projects;

namespace VisiLogicGenerators.Tests;

public sealed class InputSafetyTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "vlgen_safety_" + Guid.NewGuid().ToString("N"));

    public InputSafetyTests()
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

    private string WriteFile(string name, int length)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllBytes(path, new byte[length]);
        return path;
    }

    private string WriteSourceArchive(int extraEntries)
    {
        var path = Path.Combine(_directory, "zrodlo.vlp");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        using (var stream = archive.CreateEntry("Current_OPLC.udb").Open())
        {
            stream.Write(new byte[16]);
        }

        for (var i = 0; i < extraEntries; i++)
        {
            archive.CreateEntry("dodatki/plik" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".txt");
        }

        return path;
    }

    [Fact]
    public void Repack_TooManyEntries_ThrowsAndLeavesNoOutput()
    {
        var source = WriteSourceArchive(ProjectArchive.MaxArchiveEntries);
        var database = WriteFile("baza.udb", 32);
        var output = Path.Combine(_directory, "wynik.vlp");

        var ex = Assert.Throws<InvalidDataException>(() => ProjectArchive.Repack(source, database, output));

        Assert.Contains(ProjectArchive.MaxArchiveEntries.ToString(System.Globalization.CultureInfo.InvariantCulture), ex.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public void Repack_WithinLimits_ReplacesDatabaseAndKeepsEntries()
    {
        var source = WriteSourceArchive(3);
        var database = WriteFile("baza.udb", 64);
        var output = Path.Combine(_directory, "wynik.vlp");

        ProjectArchive.Repack(source, database, output);

        using var archive = ZipFile.OpenRead(output);
        Assert.Equal(4, archive.Entries.Count);
        Assert.Equal(64L, archive.GetEntry("Current_OPLC.udb")!.Length);
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public void Create_IgnoresPreplantedPredictableTemporaryName()
    {
        // [INTENCJA I POWÓD DZIAŁANIA]
        // Katalog o dawnej, przewidywalnej nazwie "<cel>.tmp" blokowałby zapis; losowa nazwa go omija i go nie rusza.
        var database = WriteFile("baza.udb", 128);
        var output = Path.Combine(_directory, "wynik.vlp");
        Directory.CreateDirectory(output + ".tmp");

        ProjectArchive.Create(database, output);

        Assert.True(File.Exists(output));
        Assert.True(Directory.Exists(output + ".tmp"));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public void TempFiles_SiblingPath_IsUniqueAndInTargetDirectory()
    {
        var target = Path.Combine(_directory, "wynik.vlp");

        var first = TempFiles.SiblingPath(target);
        var second = TempFiles.SiblingPath(target);

        Assert.NotEqual(first, second);
        Assert.Equal(_directory, Path.GetDirectoryName(first));
        Assert.StartsWith(target + ".", first, StringComparison.Ordinal);
        Assert.EndsWith(".tmp", first, StringComparison.Ordinal);
    }

    [Fact]
    public void LimitedReadStream_StopsDecompressionBombAtLimit()
    {
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(new byte[1024 * 1024]);
        }

        compressed.Position = 0;
        using var source = new GZipStream(compressed, CompressionMode.Decompress, leaveOpen: true);
        using var limited = new LimitedReadStream(source, 64 * 1024, "Test");

        var ex = Assert.Throws<InvalidDataException>(() => limited.CopyTo(Stream.Null));
        Assert.Contains("65536", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LimitedReadStream_WithinLimit_ReadsEverything()
    {
        var data = Encoding.UTF8.GetBytes("{\"a\":1}");
        using var limited = new LimitedReadStream(new MemoryStream(data), data.Length, "Test");
        using var copy = new MemoryStream();

        limited.CopyTo(copy);

        Assert.Equal(data, copy.ToArray());
        Assert.Equal((long)data.Length, limited.BytesRead);
    }

    [Theory]
    [InlineData(@"\\serwer\udzial\podprogram.json")]
    [InlineData("//serwer/udzial/podprogram.json")]
    [InlineData(@"\\?\C:\dane\podprogram.json")]
    [InlineData(@"\\.\COM1")]
    [InlineData("NUL.json")]
    [InlineData("con")]
    [InlineData(@"dane\COM1.json")]
    [InlineData("LPT1. ")]
    public void ResolveRelative_NetworkOrDevicePath_IsRejected(string file)
    {
        var ex = Assert.Throws<DefinitionException>(() => InputFilePaths.ResolveRelative(_directory, file, "file"));

        var issue = Assert.Single(ex.Issues);
        Assert.Equal("file", issue.Location);
    }

    [Theory]
    [InlineData("podprogram.json")]
    [InlineData(@"..\inne\podprogram.json")]
    [InlineData(@"podkatalog\console.json")]
    [InlineData(@"C:\dane\podprogram.json")]
    public void ResolveRelative_LocalPath_IsAccepted(string file)
    {
        var full = InputFilePaths.ResolveRelative(_directory, file, "file");

        Assert.Equal(Path.GetFullPath(Path.Combine(_directory, file)), full);
    }

    [Fact]
    public void Manifest_SubroutineFileOnNetworkShare_IsRejectedWithSectionLocation()
    {
        const string json = """{"subroutines":[{"file":"\\\\serwer\\udzial\\p.json"}]}""";

        var ex = Assert.Throws<DefinitionException>(() => ProjectManifest.Parse(json).Resolve(_directory));

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Odrzucony jedyny podprogram zostawia manifest bez sekcji, więc obok błędu ścieżki pojawia się też "pusty manifest".
        var issue = Assert.Single(ex.Issues, i => i.Location == "subroutines, pozycja 1, file");
        Assert.Contains("UNC", issue.Message, StringComparison.Ordinal);
        Assert.Contains(ex.Issues, i => i.Location == "manifest");
    }

    [Fact]
    public void Manifest_SubroutineFileWithParentDirectory_IsLoaded()
    {
        var nested = Path.Combine(_directory, "manifest");
        Directory.CreateDirectory(nested);
        File.WriteAllText(
            Path.Combine(_directory, "p.json"),
            """{"name":"P1","rungs":[{"elements":[{"type":"contact","kind":"no","operand":"MB 1"}],"output":{"type":"coil","kind":"direct","operand":"MB 2"}}]}""");
        const string json = """{"subroutines":[{"file":"..\\p.json"}]}""";

        var resolved = ProjectManifest.Parse(json).Resolve(nested);

        Assert.Equal("P1", Assert.Single(resolved.Subroutines).Name);
    }
}
