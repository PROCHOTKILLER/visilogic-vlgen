namespace VisiLogicGenerators.Cli.Commands;

/// <summary>Opcje globalne rozpoznawane w dowolnym miejscu wiersza poleceń: <c>--json</c> i <c>--dry-run</c>.</summary>
/// <param name="Json">Wynik jako jedna koperta JSON na stdout.</param>
/// <param name="DryRun">Pełna walidacja i planowanie bez zapisu plików wynikowych.</param>
internal sealed record GlobalOptions(bool Json, bool DryRun)
{
    private const string JsonFlag = "--json";
    private const string DryRunFlag = "--dry-run";

    /// <summary>Wyodrębnia opcje globalne; <paramref name="rest"/> zawiera pozostałe argumenty w niezmienionej kolejności.</summary>
    public static GlobalOptions Extract(string[] args, out string[] rest)
    {
        ArgumentNullException.ThrowIfNull(args);
        var json = false;
        var dryRun = false;
        var remaining = new List<string>(args.Length);
        foreach (var arg in args)
        {
            if (string.Equals(arg, JsonFlag, StringComparison.OrdinalIgnoreCase))
            {
                json = true;
            }
            else if (string.Equals(arg, DryRunFlag, StringComparison.OrdinalIgnoreCase))
            {
                dryRun = true;
            }
            else
            {
                remaining.Add(arg);
            }
        }

        rest = remaining.ToArray();
        return new GlobalOptions(json, dryRun);
    }
}
