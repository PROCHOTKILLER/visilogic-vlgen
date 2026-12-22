namespace VisiLogicGenerators.Core.Common;

/// <summary>Temporary files for atomic writes: a working file next to the target, then <see cref="File.Move(string, string, bool)"/>.</summary>
public static class TempFiles
{
    // [WARNINGS AND CONSEQUENCES]
    // The name is random and the file is opened only with FileMode.CreateNew. A predictable "<target>.tmp" name
    // opened with FileMode.Create let another process plant a file or link of that name beforehand
    // (CWE-377), and two parallel writes to the same target overwrote each other's working file.
    /// <summary>Returns a random working file path in the directory of <paramref name="fullPath"/>.</summary>
    public static string SiblingPath(string fullPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        return fullPath + "." + Path.GetRandomFileName() + ".tmp";
    }

    // [ERROR HANDLING AND EDGE CASES]
    // An already existing file ends in IOException and is neither overwritten nor deleted by the caller,
    // because the stream is created before the try block that cleans up the working file.
    /// <summary>Creates a new working file next to <paramref name="fullPath"/>; returns the write stream and the file path.</summary>
    public static (FileStream Stream, string Path) CreateSibling(string fullPath)
    {
        var path = SiblingPath(fullPath);
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        return (stream, path);
    }

    /// <summary>Deletes the working file after an error without replacing the original exception.</summary>
    public static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // [ERROR HANDLING AND EDGE CASES]
            // A locked working file cannot be removed now; the original error matters more.
        }
        catch (UnauthorizedAccessException)
        {
            // [ERROR HANDLING AND EDGE CASES]
            // Missing permission to delete the working file must not replace the original error.
        }
    }
}
