using System.Globalization;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Names of the <c>HMI_Elements.Type</c> and <c>VarType</c> codes and of the <c>HMI_Operands.OprndPurpose</c> purposes in the inspect and xref reports.</summary>
public static class HmiElementTypeNames
{
    /// <summary>Element type name; an unknown code gives <c>type&lt;n&gt;</c>.</summary>
    public static string TypeName(int code) => code switch
    {
        1 => "rectangle",
        2 => "line",
        4 => "label",
        5 => "variable",
        11 => "button",
        _ => string.Create(CultureInfo.InvariantCulture, $"type{code}"),
    };

    /// <summary>Variable kind name (<c>VarType</c>); an unknown code gives <c>type&lt;n&gt;</c>.</summary>
    public static string VarTypeName(int code) => code switch
    {
        0 => "none",
        2 => "binary-text",
        8 => "numeric",
        21 => "gauge",
        23 => "trend",
        24 => "bargraph",
        25 => "tank",
        _ => string.Create(CultureInfo.InvariantCulture, $"type{code}"),
    };

    /// <summary>HMI operand purpose name (<c>OprndPurpose</c>); an unknown code gives <c>unknown</c>.</summary>
    public static string PurposeName(int purpose) => purpose switch
    {
        1 => "variable",
        2 => "touch",
        3 => "limits",
        5 => "visibility",
        _ => "unknown",
    };
}
