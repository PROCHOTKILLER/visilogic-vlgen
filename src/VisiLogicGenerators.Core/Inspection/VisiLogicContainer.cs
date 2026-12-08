using System.IO.Compression;
using VisiLogicGenerators.Core.HmiDisplays;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Rodzaj pliku VisiLogic rozpoznany po sygnaturze i rozszerzeniu (w JSON: vlp, vlx, vld, udb).</summary>
public enum VisiLogicFileKind
{
    Project,
    Subroutine,
    Displays,
    Database,
}

/// <summary>Baza Jet wydobyta z pliku VisiLogic do katalogu roboczego.</summary>
/// <param name="DatabasePath">Ścieżka kopii roboczej (stała nazwa, nie nazwa z archiwum).</param>
/// <param name="Kind">Rozpoznany rodzaj pliku źródłowego.</param>
/// <param name="EntryName">Nazwa wpisu w archiwum ZIP albo null dla surowej bazy.</param>
public sealed record ExtractedDatabase(string DatabasePath, VisiLogicFileKind Kind, string? EntryName);

/// <summary>Rozpoznawanie kontenera pliku VisiLogic i bezpieczne wydobycie bazy Jet (tylko odczyt pliku źródłowego).</summary>
public static class VisiLogicContainer
{
    /// <summary>Stała nazwa kopii roboczej bazy w katalogu roboczym.</summary>
    public const string WorkDatabaseName = "inspect.udb";

    /// <summary>Wpis bazy projektu w archiwum .vlp.</summary>
    public const string ProjectEntryName = "Current_OPLC.udb";

    private const string DatabaseExtension = ".udb";

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Wpisy z separatorem ścieżki są ignorowane (Zip Slip); nazwa pliku wynikowego jest stała i nie pochodzi z archiwum.
    private static readonly char[] PathSeparators = ['/', '\\'];

    // [OPTYMALIZACJA WYDAJNOŚCI (PERFORMANCE)]
    // Wzorzec new byte[] { stałe } dla ReadOnlySpan<byte> kompilator osadza w danych zestawu (bez alokacji) i można go zwrócić z właściwości.
    private static ReadOnlySpan<byte> ZipSignature => new byte[] { 0x50, 0x4B, 0x03, 0x04 };

    private static ReadOnlySpan<byte> JetSignature => new byte[] { 0x00, 0x01, 0x00, 0x00 };

    /// <summary>Rozpoznaje rodzaj pliku: ZIP (.vlp/.vld) albo surowa baza Jet (.vlx/.udb); inna sygnatura to <see cref="InvalidDataException"/>.</summary>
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

        throw new InvalidDataException($"Nieznany format pliku (sygnatura nie jest ZIP ani bazą Jet): {path}");
    }

    /// <summary>Wybiera wpis z bazą: najpierw nazwa znana dla rodzaju pliku, potem pierwszy wpis .udb; null, gdy brak.</summary>
    public static string? SelectEntryName(IEnumerable<string> entryFullNames, VisiLogicFileKind kind)
    {
        ArgumentNullException.ThrowIfNull(entryFullNames);
        var safe = entryFullNames
            .Where(name => !string.IsNullOrEmpty(name) && name.IndexOfAny(PathSeparators) < 0)
            .ToList();

        var preferred = kind == VisiLogicFileKind.Displays ? HmiVldArchive.DatabaseEntryName : ProjectEntryName;
        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // ZIP dopuszcza nazwy różniące się tylko wielkością liter: najpierw dokładna nazwa, dopiero potem bez rozróżniania wielkości.
        var exact = safe.FirstOrDefault(name => string.Equals(name, preferred, StringComparison.Ordinal))
            ?? safe.FirstOrDefault(name => string.Equals(name, preferred, StringComparison.OrdinalIgnoreCase));
        return exact ?? safe.FirstOrDefault(name => name.EndsWith(DatabaseExtension, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Kopiuje bazę z pliku do <paramref name="workDirectory"/>; plik źródłowy jest otwierany tylko do odczytu.</summary>
    public static ExtractedDatabase Extract(string path, string workDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(workDirectory);
        Directory.CreateDirectory(workDirectory);
        var target = Path.Combine(workDirectory, WorkDatabaseName);

        // [OSTRZEŻENIA I KONSEKWENCJE]
        // FileShare.ReadWrite | Delete: projekt może być otwarty w VisiLogic; plik źródłowy nigdy nie jest modyfikowany.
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
            ?? throw new InvalidDataException("Archiwum nie zawiera bazy .udb (oczekiwano wpisu w katalogu głównym).");
        var entry = archive.Entries.First(e => string.Equals(e.FullName, selected, StringComparison.Ordinal));

        if (entry.Length > HmiVldArchive.MaxDatabaseBytes)
        {
            throw new InvalidDataException($"Baza w archiwum przekracza dozwolone {HmiVldArchive.MaxDatabaseBytes} bajtów.");
        }

        using var source = entry.Open();
        CopyLimited(source, target);
        return new ExtractedDatabase(target, kind, selected);
    }

    // [OPTYMALIZACJA WYDAJNOŚCI (PERFORMANCE)]
    // Limit liczony w trakcie kopiowania (nagłówek ZIP może kłamać o rozmiarze), kopiowanie strumieniowe bez ładowania całości do RAM.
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
                throw new InvalidDataException($"Baza w pliku przekracza dozwolone {HmiVldArchive.MaxDatabaseBytes} bajtów.");
            }

            output.Write(buffer, 0, read);
        }
    }
}
