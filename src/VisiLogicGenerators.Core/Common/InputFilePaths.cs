namespace VisiLogicGenerators.Core.Common;

/// <summary>Ścieżki plików wskazanych w plikach wejściowych (np. pole <c>file</c> manifestu projektu).</summary>
public static class InputFilePaths
{
    private static readonly HashSet<string> ReservedDeviceNames = BuildReservedNames();

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Manifest może pochodzić od innej osoby albo agenta. Ścieżka sieciowa (\\host\udział, //host/udział) wysłałaby
    // przy otwarciu poświadczenia NTLM bieżącego użytkownika do obcego serwera, a ścieżka urządzenia (\\?\, \\.\, CON, COM1)
    // czytałaby z urządzenia zamiast z pliku. Dozwolone są ścieżki lokalne: względne do katalogu manifestu (także z ..\)
    // i bezwzględne z literą dysku. Plik względny w manifeście leżącym na udziale sieciowym zostaje na tym udziale.
    /// <summary>
    /// Zwraca pełną ścieżkę <paramref name="file"/> względem <paramref name="baseDirectory"/>;
    /// ścieżkę sieciową, urządzenia lub niepoprawną zgłasza jako <see cref="DefinitionException"/> z lokalizacją <paramref name="location"/>.
    /// </summary>
    public static string ResolveRelative(string baseDirectory, string file, string location)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);
        ArgumentNullException.ThrowIfNull(location);
        if (string.IsNullOrWhiteSpace(file))
        {
            throw Fail(location, "pusta ścieżka pliku");
        }

        string fullPath;
        string fullBase;
        try
        {
            fullBase = Path.GetFullPath(baseDirectory);
            fullPath = Path.GetFullPath(Path.Combine(fullBase, file));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw Fail(location, $"niepoprawna ścieżka pliku '{file}': {ex.Message}");
        }

        var problem = Problem(file, fullPath, fullBase);
        return problem is null ? fullPath : throw Fail(location, problem);
    }

    /// <summary>Opis powodu odrzucenia ścieżki albo <see langword="null"/>, gdy ścieżka jest dozwolona.</summary>
    public static string? Problem(string file, string fullPath, string fullBaseDirectory)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(fullPath);
        ArgumentNullException.ThrowIfNull(fullBaseDirectory);

        if (IsDevicePath(file) || IsDevicePath(fullPath))
        {
            return $"ścieżka urządzenia '{file}' jest niedozwolona (\\\\?\\, \\\\.\\); podaj ścieżkę lokalną";
        }

        if (IsNetworkPath(file) || (IsNetworkPath(fullPath) && !IsNetworkPath(fullBaseDirectory)))
        {
            return $"ścieżka sieciowa (UNC) '{file}' jest niedozwolona; skopiuj plik na dysk lokalny i podaj ścieżkę lokalną";
        }

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Windows traktuje nazwy CON, NUL, COM1 itd. jako urządzenia także z rozszerzeniem (NUL.json), a końcowe kropki
        // i spacje pomija, więc porównujemy nazwę bez rozszerzenia po obcięciu tych znaków.
        var name = Path.GetFileNameWithoutExtension(fullPath.TrimEnd('.', ' ')).TrimEnd('.', ' ');
        if (ReservedDeviceNames.Contains(name))
        {
            return $"nazwa '{name}' jest zarezerwowana dla urządzenia Windows; zmień nazwę pliku";
        }

        return null;
    }

    private static bool IsDevicePath(string path) =>
        path.StartsWith(@"\\?\", StringComparison.Ordinal)
        || path.StartsWith(@"\\.\", StringComparison.Ordinal)
        || path.StartsWith("//?/", StringComparison.Ordinal)
        || path.StartsWith("//./", StringComparison.Ordinal);

    private static bool IsNetworkPath(string path) =>
        path.StartsWith(@"\\", StringComparison.Ordinal)
        || path.StartsWith("//", StringComparison.Ordinal)
        || path.StartsWith(@"\/", StringComparison.Ordinal)
        || path.StartsWith(@"/\", StringComparison.Ordinal);

    private static DefinitionException Fail(string location, string message) =>
        new("Ścieżka pliku w pliku wejściowym", [new DefinitionIssue(location, message)]);

    private static HashSet<string> BuildReservedNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$" };
        for (var i = 0; i <= 9; i++)
        {
            names.Add("COM" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            names.Add("LPT" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return names;
    }
}
