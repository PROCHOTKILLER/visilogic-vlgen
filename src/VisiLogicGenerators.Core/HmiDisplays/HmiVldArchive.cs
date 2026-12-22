using System.IO.Compression;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <summary>Packing and safe unpacking of the .vld archive (ZIP with a single database <c>HMIBufferColorPages.udb</c>).</summary>
public static class HmiVldArchive
{
    public const string DatabaseEntryName = "HMIBufferColorPages.udb";
    public const long MaxDatabaseBytes = 512L * 1024 * 1024;

    /// <summary>Creates a .vld with one entry; an existing output file is replaced.</summary>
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

    // [WARNINGS AND CONSEQUENCES]
    // Zip Slip: neither ExtractToDirectory nor entry names taken from archive paths are used; only the entry with the known
    // name (no separators) is looked up, and the file goes to the path given by the caller. The size is limited (zip bomb).
    /// <summary>Extracts the .udb database to <paramref name="destinationPath"/>; returns false when the archive has no required entry.</summary>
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
            throw new InvalidDataException(Msg.Format(CoreText.Common_DatabaseInArchiveTooLarge, MaxDatabaseBytes));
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
                throw new InvalidDataException(Msg.Format(CoreText.Common_DatabaseInArchiveTooLarge, MaxDatabaseBytes));
            }

            target.Write(buffer, 0, read);
        }

        return true;
    }

    /// <summary>Creates a private temporary directory with a unique suffix.</summary>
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
            // [ERROR HANDLING AND EDGE CASES]
            // Cleanup of the temporary directory is best-effort: a locked file must not mask the original error.
        }
        catch (UnauthorizedAccessException)
        {
            // [ERROR HANDLING AND EDGE CASES]
            // Missing permission to delete the temporary directory is not an operation error; the system will remove the directory.
        }
    }
}
