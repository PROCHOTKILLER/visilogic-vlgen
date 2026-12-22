using System.IO.Compression;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>VisiLogic file kind recognized by signature and extension (in JSON: vlp, vlx, vld, udb).</summary>
public enum VisiLogicFileKind
{
    Project,
    Subroutine,
    Displays,
    Database,
}

/// <summary>Jet database extracted from a VisiLogic file into the working directory.</summary>
/// <param name="DatabasePath">Path of the working copy (constant name, not the name from the archive).</param>
/// <param name="Kind">Recognized kind of the source file.</param>
/// <param name="EntryName">Name of the entry in the ZIP archive, or null for a raw database.</param>
public sealed record ExtractedDatabase(string DatabasePath, VisiLogicFileKind Kind, string? EntryName);

/// <summary>Recognition of the VisiLogic file container and safe extraction of the Jet database (the source file is only read).</summary>
public static class VisiLogicContainer
{
    /// <summary>Constant name of the database working copy in the working directory.</summary>
    public const string WorkDatabaseName = "inspect.udb";

    /// <summary>Project database entry in the .vlp archive.</summary>
    public const string ProjectEntryName = "Current_OPLC.udb";

    private const string DatabaseExtension = ".udb";

    // [WARNINGS AND CONSEQUENCES]
    // Entries with a path separator are ignored (Zip Slip); the output file name is constant and does not come from the archive.
    private static readonly char[] PathSeparators = ['/', '\\'];

    // [PERFORMANCE]
    // The compiler embeds the new byte[] { constants } pattern for ReadOnlySpan<byte> in assembly data (no allocation) and it can be returned from a property.
    private static ReadOnlySpan<byte> ZipSignature => new byte[] { 0x50, 0x4B, 0x03, 0x04 };

    private static ReadOnlySpan<byte> JetSignature => new byte[] { 0x00, 0x01, 0x00, 0x00 };

    /// <summary>Recognizes the file kind: ZIP (.vlp/.vld) or a raw Jet database (.vlx/.udb); another signature is an <see cref="InvalidDataException"/>.</summary>
    public static VisiLogicFileKind Detect(string path, ReadOnlySpan<byte> header)
    {
        ArgumentNullException.ThrowIfNull(path);
        var extension = Path.GetExtension(path);

        if (header.StartsWith(ZipSignature))
        {
            return string.Equals(extension, ".vld", StringComparison.OrdinalIgnoreCase)
                ? VisiLogicFileKind.Displays
                : VisiLogicFileKind.Project;
        }

        if (header.StartsWith(JetSignature))
        {
            return string.Equals(extension, ".vlx", StringComparison.OrdinalIgnoreCase)
                ? VisiLogicFileKind.Subroutine
                : VisiLogicFileKind.Database;
        }

        throw new InvalidDataException(Msg.Format(CoreText.Inspection_UnknownFormat, path));
    }

    /// <summary>Selects the database entry: first the name known for the file kind, then the first .udb entry; null when none.</summary>
    public static string? SelectEntryName(IEnumerable<string> entryFullNames, VisiLogicFileKind kind)
    {
        ArgumentNullException.ThrowIfNull(entryFullNames);
        var safe = entryFullNames
            .Where(name => !string.IsNullOrEmpty(name) && name.IndexOfAny(PathSeparators) < 0)
            .ToList();

        var preferred = kind == VisiLogicFileKind.Displays ? HmiVldArchive.DatabaseEntryName : ProjectEntryName;
        // [ERROR HANDLING AND EDGE CASES]
        // ZIP allows names that differ only in letter case: first the exact name, only then case-insensitively.
        var exact = safe.FirstOrDefault(name => string.Equals(name, preferred, StringComparison.Ordinal))
            ?? safe.FirstOrDefault(name => string.Equals(name, preferred, StringComparison.OrdinalIgnoreCase));
        return exact ?? safe.FirstOrDefault(name => name.EndsWith(DatabaseExtension, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Copies the database from the file to <paramref name="workDirectory"/>; the source file is opened for reading only.</summary>
    public static ExtractedDatabase Extract(string path, string workDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(workDirectory);
        Directory.CreateDirectory(workDirectory);
        var target = Path.Combine(workDirectory, WorkDatabaseName);

        // [WARNINGS AND CONSEQUENCES]
        // FileShare.ReadWrite | Delete: the project may be open in VisiLogic; the source file is never modified.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var header = new byte[4];
        var read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
        var kind = Detect(path, header.AsSpan(0, read));
        stream.Position = 0;

        if (kind is VisiLogicFileKind.Project or VisiLogicFileKind.Displays)
        {
            return ExtractFromZip(stream, kind, target);
        }

        CopyLimited(stream, target);
        return new ExtractedDatabase(target, kind, null);
    }

    private static ExtractedDatabase ExtractFromZip(Stream stream, VisiLogicFileKind kind, string target)
    {
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var selected = SelectEntryName(archive.Entries.Select(e => e.FullName), kind)
            ?? throw new InvalidDataException(CoreText.Inspection_NoUdbInArchive);
        var entry = archive.Entries.First(e => string.Equals(e.FullName, selected, StringComparison.Ordinal));

        if (entry.Length > HmiVldArchive.MaxDatabaseBytes)
        {
            throw new InvalidDataException(Msg.Format(CoreText.Common_DatabaseInArchiveTooLarge, HmiVldArchive.MaxDatabaseBytes));
        }

        using var source = entry.Open();
        CopyLimited(source, target);
        return new ExtractedDatabase(target, kind, selected);
    }

    // [PERFORMANCE]
    // The limit is counted while copying (the ZIP header can lie about the size); streaming copy without loading everything into RAM.
    private static void CopyLimited(Stream source, string target)
    {
        using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None);
        var copied = 0L;
        var buffer = new byte[81920];
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            copied += read;
            if (copied > HmiVldArchive.MaxDatabaseBytes)
            {
                throw new InvalidDataException(Msg.Format(CoreText.Inspection_DatabaseFileTooLarge, HmiVldArchive.MaxDatabaseBytes));
            }

            output.Write(buffer, 0, read);
        }
    }
}
