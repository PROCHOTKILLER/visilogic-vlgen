namespace VisiLogicGenerators.Core.Verification;

public enum VerificationSeverity
{
    Info,
    Warning,
    Error,
}

/// <summary>A single verifier finding: stable code (e.g. VLX003), description and place in the file.</summary>
public sealed record VerificationIssue(VerificationSeverity Severity, string Code, string Message, string? Location = null)
{
    public override string ToString() =>
        $"[{Severity.ToString().ToUpperInvariant()}] {Code}: {Message}{(string.IsNullOrEmpty(Location) ? string.Empty : $" ({Location})")}";
}

/// <summary>File verification report; valid (<see cref="IsValid"/>) means no errors, warnings are acceptable.</summary>
public sealed class VerificationReport(string target)
{
    private readonly List<VerificationIssue> _issues = [];

    public string Target { get; } = target;

    public IReadOnlyList<VerificationIssue> Issues => _issues;

    public int ErrorCount => _issues.Count(i => i.Severity == VerificationSeverity.Error);

    public int WarningCount => _issues.Count(i => i.Severity == VerificationSeverity.Warning);

    public bool IsValid => ErrorCount == 0;

    public void Info(string code, string message, string? location = null) => Add(VerificationSeverity.Info, code, message, location);

    public void Warning(string code, string message, string? location = null) => Add(VerificationSeverity.Warning, code, message, location);

    public void Error(string code, string message, string? location = null) => Add(VerificationSeverity.Error, code, message, location);

    public bool Has(string code) => _issues.Any(i => string.Equals(i.Code, code, StringComparison.Ordinal));

    private void Add(VerificationSeverity severity, string code, string message, string? location) =>
        _issues.Add(new VerificationIssue(severity, code, message, location));
}
