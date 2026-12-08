using System.IO.Compression;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <summary>Pakowanie i bezpieczne rozpakowanie archiwum .vld (ZIP z jedną bazą <c>HMIBufferColorPages.udb</c>).</summary>
public static class HmiVldArchive
{
    public const string DatabaseEntryName = "HMIBufferColorPages.udb";
    public const long MaxDatabaseBytes = 512L * 1024 * 1024;

    /// <summary>Tworzy .vld z jednym wpisem; istniejący plik wynikowy jest zastępowany.</summary>
    public static void Pack(string databasePath, string vldPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(vldPath);

        var directory = Path.GetDirectoryName(Path.GetFullPath(vldPath));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (File.Exists(vldPath))
        {
            File.Delete(vldPath);
        }

        using var archive = ZipFile.Open(vldPath, ZipArchiveMode.Create);
        archive.CreateEntryFromFile(databasePath, DatabaseEntryName, CompressionLevel.Optimal);
    }

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Zip Slip: nie używamy ExtractToDirectory ani nazw wpisów ze ścieżek archiwum; szukany jest wyłącznie wpis o znanej
    // nazwie (bez separatorów), a plik trafia pod ścieżkę wskazaną przez wywołującego. Rozmiar ograniczony (zip bomb).
    /// <summary>Wypakowuje bazę .udb do <paramref name="destinationPath"/>; zwraca false, gdy archiwum nie zawiera wymaganego wpisu.</summary>
    public static bool TryExtractDatabase(string vldPath, string destinationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(vldPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        using var archive = ZipFile.OpenRead(vldPath);
        var entry = archive.Entries.FirstOrDefault(e => string.Equals(e.FullName, DatabaseEntryName, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            return false;
        }

        if (entry.Length > MaxDatabaseBytes)
        {
            throw new InvalidDataException($"Baza w archiwum przekracza dozwolone {MaxDatabaseBytes} bajtów.");
        }

        using var source = entry.Open();
        using var target = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
        var copied = 0L;
        var buffer = new byte[81920];
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            copied += read;
            if (copied > MaxDatabaseBytes)
            {
                throw new InvalidDataException($"Baza w archiwum przekracza dozwolone {MaxDatabaseBytes} bajtów.");
            }

            target.Write(buffer, 0, read);
        }

        return true;
    }

    /// <summary>Tworzy prywatny katalog tymczasowy z unikalnym sufiksem.</summary>
    public static string CreateWorkDirectory(string prefix)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{prefix}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    public static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (IOException)
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Sprzątanie katalogu tymczasowego jest best-effort: zablokowany plik nie może maskować pierwotnego błędu.
        }
        catch (UnauthorizedAccessException)
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Brak uprawnień do usunięcia katalogu tymczasowego nie jest błędem operacji; katalog usunie system.
        }
    }
}
