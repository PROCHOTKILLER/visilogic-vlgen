namespace VisiLogicGenerators.Core.Common;

/// <summary>Pliki tymczasowe zapisu atomowego: plik roboczy obok celu, potem <see cref="File.Move(string, string, bool)"/>.</summary>
public static class TempFiles
{
    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Nazwa jest losowa, a plik otwiera się wyłącznie przez FileMode.CreateNew. Przewidywalna nazwa "<cel>.tmp"
    // otwierana przez FileMode.Create pozwalała innemu procesowi podstawić wcześniej plik lub dowiązanie o tej nazwie
    // (CWE-377), a dwa równoległe zapisy do tego samego celu nadpisywały sobie nawzajem plik roboczy.
    /// <summary>Zwraca losową ścieżkę pliku roboczego w katalogu pliku <paramref name="fullPath"/>.</summary>
    public static string SiblingPath(string fullPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        return fullPath + "." + Path.GetRandomFileName() + ".tmp";
    }

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Plik, który już istnieje, kończy się IOException i nie jest ani nadpisywany, ani usuwany przez wywołującego,
    // bo strumień powstaje przed blokiem try, w którym sprząta się plik roboczy.
    /// <summary>Tworzy nowy plik roboczy obok <paramref name="fullPath"/>; zwraca strumień zapisu i ścieżkę pliku.</summary>
    public static (FileStream Stream, string Path) CreateSibling(string fullPath)
    {
        var path = SiblingPath(fullPath);
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        return (stream, path);
    }

    /// <summary>Usuwa plik roboczy po błędzie, nie zastępując pierwotnego wyjątku.</summary>
    public static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Zablokowanego pliku roboczego nie da się teraz usunąć; pierwotny błąd jest ważniejszy.
        }
        catch (UnauthorizedAccessException)
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Brak uprawnień do usunięcia pliku roboczego nie może zastąpić pierwotnego błędu.
        }
    }
}
