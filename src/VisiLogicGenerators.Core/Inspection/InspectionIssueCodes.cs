namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Finding codes of the <c>inspect</c> command (INS prefix).</summary>
public static class InspectionIssueCodes
{
    /// <summary>Info: a table is missing from the database (normal for .vlx/.vld).</summary>
    public const string MissingTable = "INS001";

    /// <summary>Warning: orphaned ladder rungs or elements.</summary>
    public const string Orphans = "INS002";

    /// <summary>Warning: unknown operand type codes.</summary>
    public const string UnknownOperandTypes = "INS003";

    /// <summary>Warning: section read error (the schema depends on the VisiLogic version).</summary>
    public const string ReadError = "INS004";

    /// <summary>Warning: corrupt property bag (Binary column) of a screen element; the element is reported without bag fields.</summary>
    public const string CorruptPropertyBag = "INS005";

    /// <summary>Info: the mirror columns of an element (touch, visibility, variable) differ from the HMI_Operands rows.</summary>
    public const string MirrorColumnMismatch = "INS006";

    /// <summary>Usage error: the --display option points to a screen that is not in the project (exit code 1).</summary>
    public const string UnknownDisplay = "INS007";
}
