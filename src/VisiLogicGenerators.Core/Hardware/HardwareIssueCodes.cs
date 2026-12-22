namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Problem codes of the hardware catalog and of the <c>vlgen hardware</c> command (prefix HWC).</summary>
public static class HardwareIssueCodes
{
    /// <summary>Error: the directory with <c>*.ini</c> files does not exist.</summary>
    public const string CatalogMissing = "HWC001";

    /// <summary>Warning: an ini file is unreadable or has a parse error (unparsable number, damaged section header).</summary>
    public const string FileUnreadable = "HWC002";

    /// <summary>Warning: the same <c>ElementModel</c> in more than one file (the first one in name order stays).</summary>
    public const string DuplicateModel = "HWC003";

    /// <summary>Warning: <c>MemoryLinkedIOsCount</c> differs from the number of Memory Linked IO sections in the file.</summary>
    public const string MemoryLinkedCountMismatch = "HWC004";

    /// <summary>Error: the model was not found in the catalog.</summary>
    public const string ModelNotFound = "HWC010";

    /// <summary>Error: invalid value of the <c>--type</c> option.</summary>
    public const string InvalidType = "HWC011";
}
