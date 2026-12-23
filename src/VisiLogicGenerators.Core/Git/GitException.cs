namespace VisiLogicGenerators.Core.Git;

/// <summary>Stable codes of the git findings (<c>diff --ref</c>); part of the JSON contract.</summary>
public static class GitIssueCodes
{
    public const string GitMissing = "GIT001";
    public const string NotARepository = "GIT002";
    public const string UnknownRef = "GIT003";
    public const string FileNotInRef = "GIT004";
    public const string GitFailed = "GIT005";
    public const string FileSkipped = "GIT006";
    public const string FileDiffFailed = "GIT007";
}

/// <summary>Failure of a read-only git operation; <see cref="Code"/> is one of <see cref="GitIssueCodes"/>.</summary>
public sealed class GitException(string code, string message, Exception? inner = null) : Exception(message, inner)
{
    public string Code { get; } = code;
}
