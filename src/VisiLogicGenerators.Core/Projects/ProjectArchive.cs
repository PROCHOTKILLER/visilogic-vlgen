using System.IO.Compression;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Inspection;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Pakowanie projektu .vlp: kopia archiwum źródłowego z podmienioną bazą <c>Current_OPLC.udb</c>.</summary>
public static class ProjectArchive
{
    // [ARCHITEKTURA I ADR]
    // Pozostałe wpisy archiwum (np. dodatkowe pliki projektu) są przenoszone bez zmian i w oryginalnej kolejności,
    // żeby VisiLogic otworzył wynik tak samo jak źródło; podmieniany jest wyłącznie wpis bazy.
    /// <summary>Tworzy <paramref name="outputPath"/> z <paramref name="sourcePath"/>, zastępując bazę plikiem <paramref name="databasePath"/>.</summary>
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
                // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
                // Projekt VisiLogic ma kilka wpisów; tysiące wpisów albo gigabajty po rozpakowaniu to archiwum spreparowane
                // (bomba ZIP), które zapełniłoby dysk przy przepakowaniu.
                if (input.Entries.Count > MaxArchiveEntries)
                {
                    throw new InvalidDataException($"Archiwum źródłowe ma {input.Entries.Count} wpisów; dozwolone jest najwyżej {MaxArchiveEntries}.");
                }

                var databaseEntry = VisiLogicContainer.SelectEntryName(input.Entries.Select(e => e.FullName), VisiLogicFileKind.Project)
                    ?? throw new InvalidDataException("Archiwum źródłowe nie zawiera bazy .udb (oczekiwano wpisu w katalogu głównym).");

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

    /// <summary>Najwięcej wpisów archiwum źródłowego przyjmowanych przy przepakowaniu.</summary>
    public const int MaxArchiveEntries = 1024;

    /// <summary>Najwięcej bajtów po rozpakowaniu, łącznie dla wpisów przenoszonych ze źródła (bez podmienianej bazy).</summary>
    public const long MaxArchiveCopiedBytes = 1024L * 1024 * 1024;

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Projekt zbudowany od zera nie ma archiwum źródłowego do skopiowania: powstaje ZIP z jednym wpisem bazy.
    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Zapis przez plik .tmp i File.Move, żeby przerwany zapis nie zostawił uszkodzonego .vlp.
    /// <summary>Tworzy archiwum <paramref name="outputPath"/> z jednym wpisem <paramref name="entryName"/> zawierającym bazę <paramref name="databasePath"/>.</summary>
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

    // [OPTYMALIZACJA WYDAJNOŚCI (PERFORMANCE)]
    // Kopiowanie strumieniowe z limitem liczonym w trakcie (nagłówek ZIP może kłamać o rozmiarze).
    // Limit wpisu to mniejsza z wartości: limit pojedynczej bazy i pozostały budżet całego archiwum.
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
                    ? $"Wpisy archiwum źródłowego przekraczają łącznie dozwolone {MaxArchiveCopiedBytes} bajtów po rozpakowaniu (przerwano na '{name}')."
                    : $"Wpis archiwum '{name}' przekracza dozwolone {HmiVldArchive.MaxDatabaseBytes} bajtów.");
            }

            destination.Write(buffer, 0, read);
        }

        return copied;
    }
}
