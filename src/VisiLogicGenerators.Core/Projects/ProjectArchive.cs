using System.IO.Compression;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Packing of a .vlp project: a copy of the source archive with the <c>Current_OPLC.udb</c> database replaced.</summary>
public static class ProjectArchive
{
    // [ARCHITECTURE AND ADR]
    // The other archive entries (e.g. additional project files) are carried over unchanged and in their original order,
    // so that VisiLogic opens the result the same way as the source; only the database entry is replaced.
    /// <summary>Creates <paramref name="outputPath"/> from <paramref name="sourcePath"/>, replacing the database with the file <paramref name="databasePath"/>.</summary>
    public static void Repack(string sourcePath, string databasePath, string outputPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);

        var fullOutput = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullOutput);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var (target, tempPath) = TempFiles.CreateSibling(fullOutput);
        try
        {
            using (target)
            using (var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var input = new ZipArchive(source, ZipArchiveMode.Read))
            using (var output = new ZipArchive(target, ZipArchiveMode.Create))
            {
                // [ERROR HANDLING AND EDGE CASES]
                // A VisiLogic project has a few entries; thousands of entries or gigabytes after decompression mean a crafted
                // archive (ZIP bomb) that would fill the disk during repacking.
                if (input.Entries.Count > MaxArchiveEntries)
                {
                    throw new InvalidDataException(Msg.Format(ProjectText.Archive_TooManyEntries, input.Entries.Count, MaxArchiveEntries));
                }

                var databaseEntry = VisiLogicContainer.SelectEntryName(input.Entries.Select(e => e.FullName), VisiLogicFileKind.Project)
                    ?? throw new InvalidDataException(ProjectText.Archive_NoDatabase);

                var budget = MaxArchiveCopiedBytes;
                foreach (var entry in input.Entries)
                {
                    var created = output.CreateEntry(entry.FullName, CompressionLevel.Optimal);
                    created.LastWriteTime = entry.LastWriteTime;
                    if (entry.FullName.EndsWith('/'))
                    {
                        continue;
                    }

                    using var destination = created.Open();
                    if (string.Equals(entry.FullName, databaseEntry, StringComparison.Ordinal))
                    {
                        using var database = new FileStream(databasePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                        database.CopyTo(destination);
                    }
                    else
                    {
                        using var content = entry.Open();
                        budget -= CopyLimited(content, destination, entry.FullName, budget);
                    }
                }
            }

            File.Move(tempPath, fullOutput, overwrite: true);
        }
        catch
        {
            TempFiles.TryDelete(tempPath);
            throw;
        }
    }

    /// <summary>The maximum number of source archive entries accepted when repacking.</summary>
    public const int MaxArchiveEntries = 1024;

    /// <summary>The maximum number of bytes after decompression, in total for the entries carried over from the source (without the replaced database).</summary>
    public const long MaxArchiveCopiedBytes = 1024L * 1024 * 1024;

    // [INTENT AND RATIONALE]
    // A project built from scratch has no source archive to copy: a ZIP with a single database entry is created.
    // [WARNINGS AND CONSEQUENCES]
    // Writing through a .tmp file and File.Move, so that an interrupted write does not leave a damaged .vlp.
    /// <summary>Creates the archive <paramref name="outputPath"/> with a single entry <paramref name="entryName"/> containing the database <paramref name="databasePath"/>.</summary>
    public static void Create(string databasePath, string outputPath, string entryName = VisiLogicContainer.ProjectEntryName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(entryName);

        var fullOutput = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullOutput);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var (target, tempPath) = TempFiles.CreateSibling(fullOutput);
        try
        {
            using (target)
            using (var output = new ZipArchive(target, ZipArchiveMode.Create))
            {
                var created = output.CreateEntry(entryName, CompressionLevel.Optimal);
                using var destination = created.Open();
                using var database = new FileStream(databasePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                database.CopyTo(destination);
            }

            File.Move(tempPath, fullOutput, overwrite: true);
        }
        catch
        {
            TempFiles.TryDelete(tempPath);
            throw;
        }
    }

    // [PERFORMANCE]
    // Streaming copy with a limit counted on the fly (the ZIP header can lie about the size).
    // The entry limit is the smaller of: the limit of a single database and the remaining budget of the whole archive.
    private static long CopyLimited(Stream source, Stream destination, string name, long budget)
    {
        var limit = Math.Min(HmiVldArchive.MaxDatabaseBytes, budget);
        var copied = 0L;
        var buffer = new byte[81920];
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            copied += read;
            if (copied > limit)
            {
                throw new InvalidDataException(limit < HmiVldArchive.MaxDatabaseBytes
                    ? Msg.Format(ProjectText.Archive_TotalLimit, MaxArchiveCopiedBytes, name)
                    : Msg.Format(ProjectText.Archive_EntryLimit, name, HmiVldArchive.MaxDatabaseBytes));
            }

            destination.Write(buffer, 0, read);
        }

        return copied;
    }
}
