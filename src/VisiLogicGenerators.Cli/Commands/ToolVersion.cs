using System.Reflection;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>Tool version from <see cref="AssemblyInformationalVersionAttribute"/> (from <c>Version</c> in Directory.Build.props).</summary>
internal static class ToolVersion
{
    public static string Current { get; } = Resolve();

    // [ERROR HANDLING AND EDGE CASES]
    // The SDK appends the suffix "+<commit hash>" to the informational version; the JSON envelope keeps only the version.
    private static string Resolve()
    {
        var version = typeof(ToolVersion).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(version))
        {
            return "0.0.0";
        }

        var plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus >= 0 ? version[..plus] : version;
    }
}
