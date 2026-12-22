using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Common;

/// <summary>A single input file validation error: location (e.g. <c>rung 2, element 1</c>) and description.</summary>
public sealed record DefinitionIssue(string Location, string Message)
{
    /// <summary>Text in the established <c>location: message</c> format (without a location: the message alone).</summary>
    public override string ToString() => string.IsNullOrEmpty(Location) ? Message : $"{Location}: {Message}";
}

/// <summary>Aggregate input file validation error: carries all detected problems at once.</summary>
// [ARCHITECTURE AND ADR]
// The base is Exception because System.IO.InvalidDataException is sealed (CS0509).
// Exception handlers must therefore catch DefinitionException explicitly, separately from InvalidDataException.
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

    /// <summary>Errors as <c>location: message</c> texts (backward compatibility).</summary>
    public IReadOnlyList<string> Errors { get; }

    /// <summary>Structured errors: location and message kept separately.</summary>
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
        var summary = Msg.Format(CoreText.Common_DefinitionErrorSummary, context, issues.Count);
        return $"{summary}{Environment.NewLine}  - {string.Join(Environment.NewLine + "  - ", lines)}";
    }
}

/// <summary>Collector of validation errors with their location (e.g. the entry number in an array).</summary>
public sealed class DefinitionErrors
{
    private readonly List<DefinitionIssue> _issues = [];

    public int Count => _issues.Count;

    /// <summary>Errors as <c>location: message</c> texts.</summary>
    public IReadOnlyList<string> Items => _issues.Select(i => i.ToString()).ToArray();

    /// <summary>Structured errors (location and message kept separately).</summary>
    public IReadOnlyList<DefinitionIssue> Issues => _issues;

    public void Add(string location, string message) => _issues.Add(new DefinitionIssue(location, message));

    /// <summary>Throws <see cref="DefinitionException"/> if any error has been collected.</summary>
    public void ThrowIfAny(string context)
    {
        if (_issues.Count > 0)
        {
            throw new DefinitionException(context, _issues.ToArray());
        }
    }
}
