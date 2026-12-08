namespace VisiLogicGenerators.Cli.Commands;

/// <summary>Kody wyjścia procesu <c>vlgen</c>.</summary>
internal static class ExitCodes
{
    public const int Ok = 0;
    public const int Usage = 1;
    public const int NotImplemented = 2;
    public const int Error = 3;
}

/// <summary>Błąd użycia polecenia (brak wymaganej opcji); kończy proces kodem <see cref="ExitCodes.Usage"/>.</summary>
internal sealed class UsageException(string message) : Exception(message);

/// <summary>Opcje wiersza poleceń: <c>--klucz wartość</c>, flagi bez wartości oraz argumenty pozycyjne.</summary>
internal sealed class CliOptions
{
    private readonly Dictionary<string, string?> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _positional = [];

    public IReadOnlyList<string> Positional => _positional;

    /// <param name="args">Argumenty polecenia (bez nazwy polecenia).</param>
    /// <param name="flags">Nazwy opcji bez wartości (np. <c>--auto-name</c>).</param>
    public static CliOptions Parse(string[] args, params string[] flags)
    {
        ArgumentNullException.ThrowIfNull(args);
        var options = new CliOptions();
        var flagSet = new HashSet<string>(flags, StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                options._positional.Add(arg);
                continue;
            }

            if (flagSet.Contains(arg))
            {
                options._values[arg] = null;
                continue;
            }

            if (i + 1 >= args.Length)
            {
                throw new ArgumentException($"Opcja '{arg}' wymaga wartości.");
            }

            options._values[arg] = args[++i];
        }

        return options;
    }

    public bool Has(string name) => _values.ContainsKey(name);

    public string? Get(string name) => _values.TryGetValue(name, out var value) ? value : null;

    public string Require(string name) =>
        Get(name) ?? throw new UsageException($"Brak wymaganej opcji {name}.");

    public int GetInt(string name, int defaultValue)
    {
        var text = Get(name);
        if (text is null)
        {
            return defaultValue;
        }

        return int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new ArgumentException($"Opcja {name} wymaga nieujemnej liczby całkowitej, podano '{text}'.");
    }
}
