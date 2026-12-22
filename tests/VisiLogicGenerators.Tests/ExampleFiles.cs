namespace VisiLogicGenerators.Tests;

/// <summary>Locates the sample files <c>examples/*.json</c> relative to the test run directory.</summary>
internal static class ExampleFiles
{
    // [INTENT AND RATIONALE]
    // Sample files are not copied to the output directory; they are searched for up the directory tree,
    // so the tests work both from Visual Studio and from the command line.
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

        throw new FileNotFoundException($"Sample file examples/{fileName} not found above {AppContext.BaseDirectory}.");
    }
}
