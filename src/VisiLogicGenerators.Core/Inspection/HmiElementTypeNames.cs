using System.Globalization;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Nazwy kodów <c>HMI_Elements.Type</c>, <c>VarType</c> i celów <c>HMI_Operands.OprndPurpose</c> w raportach inspect i xref.</summary>
public static class HmiElementTypeNames
{
    /// <summary>Nazwa typu elementu; nieznany kod daje <c>type&lt;n&gt;</c>.</summary>
    public static string TypeName(int code) => code switch
    {
        1 => "rectangle",
        2 => "line",
        4 => "label",
        5 => "variable",
        11 => "button",
        _ => string.Create(CultureInfo.InvariantCulture, $"type{code}"),
    };

    /// <summary>Nazwa rodzaju zmiennej (<c>VarType</c>); nieznany kod daje <c>type&lt;n&gt;</c>.</summary>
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

    /// <summary>Nazwa celu operandu HMI (<c>OprndPurpose</c>); nieznany kod daje <c>unknown</c>.</summary>
    public static string PurposeName(int purpose) => purpose switch
    {
        1 => "variable",
        2 => "touch",
        3 => "limits",
        5 => "visibility",
        _ => "unknown",
    };
}
