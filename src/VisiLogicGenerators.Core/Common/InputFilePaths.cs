using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Common;

/// <summary>File paths referenced from input files (e.g. the <c>file</c> field of the project manifest).</summary>
public static class InputFilePaths
{
    private static readonly HashSet<string> ReservedDeviceNames = BuildReservedNames();

    // [WARNINGS AND CONSEQUENCES]
    // The manifest may come from another person or an agent. A network path (\\host\share, //host/share) would send the
    // current user's NTLM credentials to a foreign server on open, and a device path (\\?\, \\.\, CON, COM1) would read
    // from a device instead of a file. Local paths are allowed: relative to the manifest directory (also with ..\)
    // and absolute with a drive letter. A relative file in a manifest located on a network share stays on that share.
    /// <summary>
    /// Returns the full path of <paramref name="file"/> relative to <paramref name="baseDirectory"/>;
    /// a network, device or invalid path is reported as a <see cref="DefinitionException"/> with location <paramref name="location"/>.
    /// </summary>
    public static string ResolveRelative(string baseDirectory, string file, string location)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);
        ArgumentNullException.ThrowIfNull(location);
        if (string.IsNullOrWhiteSpace(file))
        {
            throw Fail(location, CoreText.Common_PathEmpty);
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
            throw Fail(location, Msg.Format(CoreText.Common_PathInvalid, file, ex.Message));
        }

        var problem = Problem(file, fullPath, fullBase);
        return problem is null ? fullPath : throw Fail(location, problem);
    }

    /// <summary>The reason for rejecting a path, or <see langword="null"/> when the path is allowed.</summary>
    public static string? Problem(string file, string fullPath, string fullBaseDirectory)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(fullPath);
        ArgumentNullException.ThrowIfNull(fullBaseDirectory);

        if (IsDevicePath(file) || IsDevicePath(fullPath))
        {
            return Msg.Format(CoreText.Common_PathDevice, file);
        }

        if (IsNetworkPath(file) || (IsNetworkPath(fullPath) && !IsNetworkPath(fullBaseDirectory)))
        {
            return Msg.Format(CoreText.Common_PathUnc, file);
        }

        // [ERROR HANDLING AND EDGE CASES]
        // Windows treats CON, NUL, COM1 etc. as devices even with an extension (NUL.json) and ignores trailing dots
        // and spaces, so the name without extension is compared after trimming those characters.
        var name = Path.GetFileNameWithoutExtension(fullPath.TrimEnd('.', ' ')).TrimEnd('.', ' ');
        if (ReservedDeviceNames.Contains(name))
        {
            return Msg.Format(CoreText.Common_PathReservedName, name);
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
        new(CoreText.Common_PathContext, [new DefinitionIssue(location, message)]);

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
