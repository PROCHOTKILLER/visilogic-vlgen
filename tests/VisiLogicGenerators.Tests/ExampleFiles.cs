namespace VisiLogicGenerators.Tests;

/// <summary>Lokalizuje pliki przykładowe <c>examples/*.json</c> względem katalogu uruchomienia testów.</summary>
internal static class ExampleFiles
{
    // [INTENCJA I POWÓD DZIAŁANIA]
    // Pliki przykładowe nie są kopiowane do katalogu wyjściowego; szukamy ich w górę drzewa katalogów,
    // dzięki czemu testy działają zarówno z Visual Studio, jak i z wiersza poleceń.
    public static string Path(string fileName)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = System.IO.Path.Combine(directory.FullName, "examples", fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException($"Nie znaleziono pliku przykładowego examples/{fileName} powyżej {AppContext.BaseDirectory}.");
    }
}
