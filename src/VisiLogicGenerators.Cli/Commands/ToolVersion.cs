using System.Reflection;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>Wersja narzędzia z atrybutu <see cref="AssemblyInformationalVersionAttribute"/> (z <c>Version</c> w Directory.Build.props).</summary>
internal static class ToolVersion
{
    public static string Current { get; } = Resolve();

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // SDK dopisuje do wersji informacyjnej sufiks "+<hash commitu>"; w kopercie JSON zostaje sama wersja.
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
