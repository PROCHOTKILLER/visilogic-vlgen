using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Core.Inspection.Xref;

/// <summary>An operand use in the ladder: where (subroutine, rung, element, pin) and how (read, write, read and write, call).</summary>
/// <param name="Subroutine">Subroutine (function) name.</param>
/// <param name="FuncId">Function Id.</param>
/// <param name="Rung">Rung number within the subroutine (from 1, as in <c>inspect --section ladder</c>).</param>
/// <param name="StripId">Rung Id in the database.</param>
/// <param name="Element">Element type name (e.g. <c>contact-no</c>, <c>coil-direct</c>).</param>
/// <param name="X">Element column in the grid.</param>
/// <param name="Y">Element row in the grid.</param>
/// <param name="Pin">Operand pin (<c>in1</c>, <c>in2</c>, <c>out1</c>).</param>
/// <param name="Access">read, write, read-write, call or unknown.</param>
/// <param name="Inferred">True when the direction was inferred from the pin for an unknown element code.</param>
public sealed record XrefLadderUse(
    string Subroutine,
    int FuncId,
    int Rung,
    int StripId,
    string Element,
    int X,
    int Y,
    string Pin,
    string Access,
    bool? Inferred);

/// <summary>An operand use in the HMI (screen element), trends or curves.</summary>
/// <param name="Source">Source table (HMI_Operands, HMI_Elements, Pages, HMIJumps, Trends, Curves).</param>
/// <param name="Purpose">Purpose of the use: variable, touch, limits, visibility or a column role (enabled, isDisplayed, ...).</param>
/// <param name="Access">read, write, read-write or unknown.</param>
/// <param name="Screen">Screen number (null for trends and curves).</param>
/// <param name="ScreenName">Screen name.</param>
/// <param name="ElementId">Screen element Id (only when the use belongs to an element).</param>
/// <param name="ElementType">Screen element type name.</param>
/// <param name="OwnerId">Owner Id for sources other than an element (trend, curve, screen).</param>
public sealed record XrefHmiUse(
    string Source,
    string Purpose,
    string Access,
    int? Screen,
    string? ScreenName,
    int? ElementId,
    string? ElementType,
    int? OwnerId);

/// <summary>Summary of operand uses: the number of reads and writes in the ladder and the number of HMI uses.</summary>
public sealed record XrefUsageSummary(int Reads, int Writes, int HmiUses);

/// <summary>Result for one address: description, power-up, hardware assignment and all uses.</summary>
public sealed record XrefItem(
    string Operand,
    int Address,
    string? Description,
    string? PowerUp,
    bool HardwareIo,
    XrefUsageSummary Summary,
    IReadOnlyList<XrefLadderUse> Ladder,
    IReadOnlyList<XrefHmiUse> Hmi);

/// <summary>Result of one <c>--operand</c> query (a single address or a range).</summary>
public sealed record XrefQueryResult(
    string Query,
    string Type,
    int From,
    int To,
    XrefUsageSummary Summary,
    IReadOnlyList<XrefItem> Items);

/// <summary>The <c>xref</c> report: file, container kind and query results.</summary>
public sealed record XrefReport(string File, string Kind, IReadOnlyList<XrefQueryResult> Queries);

/// <summary>The report together with the XRF001-XRF005 findings and the read warnings.</summary>
public sealed record XrefResult(XrefReport Report, IReadOnlyList<ToolIssue> Issues);
