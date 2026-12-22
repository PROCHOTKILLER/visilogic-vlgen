namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>Issue codes of the <c>model import</c> and <c>model list</c> commands (prefix MOD).</summary>
public static class ModelIssueCodes
{
    /// <summary>Error: a pack file with this identifier already exists (use --force).</summary>
    public const string PackExists = "MOD001";

    /// <summary>Error: the self-check found differences between the pack and the database built from it and imported again.</summary>
    public const string SelfCheckDifference = "MOD010";

    /// <summary>Warning: the database build reported a remark (e.g. a non-enforced relation written through ADOX instead of DAO).</summary>
    public const string BuilderWarning = "MOD011";

    /// <summary>Warning: the pack schema does not meet the manifest write requirements (project --new with a manifest will fail with PRJ036).</summary>
    public const string ManifestUnsupported = "MOD020";

    /// <summary>Warning: a file in the model directory is not a valid pack and was skipped.</summary>
    public const string PackUnreadable = "MOD030";
}
