using VisiLogicGenerators.Cli.Resources;

namespace VisiLogicGenerators.Cli.Commands;

/// <summary>Exit codes of the <c>vlgen</c> process.</summary>
internal static class ExitCodes
{
    public const int Ok = 0;
    public const int Usage = 1;
    public const int NotImplemented = 2;
    public const int Error = 3;
}

/// <summary>Command usage error (missing required option); ends the process with <see cref="ExitCodes.Usage"/>.</summary>
internal sealed class UsageException(string message) : Exception(message);

/// <summary>Command-line options: <c>--key value</c>, flags without a value and positional arguments.</summary>
internal sealed class CliOptions
{
    private readonly Dictionary<string, string?> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _positional = [];

    public IReadOnlyList<string> Positional => _positional;

    /// <param name="args">Command arguments (without the command name).</param>
    /// <param name="flags">Names of options without a value (e.g. <c>--auto-name</c>).</param>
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
                throw new ArgumentException(Msg.Format(CliText.Error_OptionRequiresValue, arg));
            }

            options._values[arg] = args[++i];
        }

        return options;
    }

    /// <summary>
    /// Moves the values of a repeatable option to <paramref name="values"/> and returns the remaining arguments,
    /// because <see cref="Parse"/> keeps a single value per option.
    /// </summary>
    /// <param name="args">Command arguments (without the command name).</param>
    /// <param name="name">Name of the repeatable option.</param>
    /// <param name="values">Receives the values in the order of the command line.</param>
    /// <exception cref="UsageException">The option is the last argument and has no value.</exception>
    public static string[] TakeRepeated(string[] args, string name, List<string> values)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(values);
        var rest = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (!string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                rest.Add(args[i]);
                continue;
            }

            if (i + 1 >= args.Length)
            {
                throw new UsageException(Msg.Format(CliText.Error_OptionRequiresValue, name));
            }

            values.Add(args[++i]);
        }

        return [.. rest];
    }

    public bool Has(string name) => _values.ContainsKey(name);

    public string? Get(string name) => _values.TryGetValue(name, out var value) ? value : null;

    public string Require(string name) =>
        Get(name) ?? throw new UsageException(Msg.Format(CliText.Error_OptionMissing, name));

    public int GetInt(string name, int defaultValue)
    {
        var text = Get(name);
        if (text is null)
        {
            return defaultValue;
        }

        return int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new ArgumentException(Msg.Format(CliText.Error_OptionNonNegativeInt, name, text));
    }
}
