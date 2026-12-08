namespace VisiLogicGenerators.Core.Common;

/// <summary>Pojedynczy błąd walidacji pliku wejściowego: lokalizacja (np. <c>rung 2, element 1</c>) i opis.</summary>
public sealed record DefinitionIssue(string Location, string Message)
{
    /// <summary>Tekst w dotychczasowym formacie <c>lokalizacja: komunikat</c> (bez lokalizacji: sam komunikat).</summary>
    public override string ToString() => string.IsNullOrEmpty(Location) ? Message : $"{Location}: {Message}";
}

/// <summary>Zbiorczy błąd walidacji pliku wejściowego: zawiera wszystkie wykryte problemy naraz.</summary>
// [ARCHITEKTURA I ADR]
// Bazą jest Exception, bo System.IO.InvalidDataException jest sealed (CS0509).
// Obsługujący wyjątki muszą więc łapać DefinitionException jawnie, osobno od InvalidDataException.
public sealed class DefinitionException : Exception
{
    public DefinitionException(string context, IReadOnlyList<string> errors)
        : this(context, ToIssues(errors))
    {
    }

    public DefinitionException(string context, IReadOnlyList<DefinitionIssue> issues)
        : base(BuildMessage(context, issues))
    {
        Issues = issues;
        Errors = issues.Select(i => i.ToString()).ToArray();
    }

    /// <summary>Błędy jako teksty <c>lokalizacja: komunikat</c> (zgodność wsteczna).</summary>
    public IReadOnlyList<string> Errors { get; }

    /// <summary>Błędy ze strukturą: lokalizacja i komunikat osobno.</summary>
    public IReadOnlyList<DefinitionIssue> Issues { get; }

    private static DefinitionIssue[] ToIssues(IReadOnlyList<string> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        return errors.Select(e => new DefinitionIssue(string.Empty, e)).ToArray();
    }

    private static string BuildMessage(string context, IReadOnlyList<DefinitionIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);
        var lines = issues.Select(i => i.ToString());
        return $"{context}: wykryto błędów: {issues.Count}.{Environment.NewLine}  - {string.Join(Environment.NewLine + "  - ", lines)}";
    }
}

/// <summary>Kolektor błędów walidacji z lokalizacją (np. numer pozycji w tablicy).</summary>
public sealed class DefinitionErrors
{
    private readonly List<DefinitionIssue> _issues = [];

    public int Count => _issues.Count;

    /// <summary>Błędy jako teksty <c>lokalizacja: komunikat</c>.</summary>
    public IReadOnlyList<string> Items => _issues.Select(i => i.ToString()).ToArray();

    /// <summary>Błędy ze strukturą (lokalizacja i komunikat osobno).</summary>
    public IReadOnlyList<DefinitionIssue> Issues => _issues;

    public void Add(string location, string message) => _issues.Add(new DefinitionIssue(location, message));

    /// <summary>Rzuca <see cref="DefinitionException"/>, jeżeli zebrano jakikolwiek błąd.</summary>
    public void ThrowIfAny(string context)
    {
        if (_issues.Count > 0)
        {
            throw new DefinitionException(context, _issues.ToArray());
        }
    }
}
