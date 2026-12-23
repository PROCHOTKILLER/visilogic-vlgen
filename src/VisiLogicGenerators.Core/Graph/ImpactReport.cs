using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Core.Graph;

/// <summary>Values of <see cref="ImpactReport.Risk"/>.</summary>
public static class ImpactRisk
{
    public const string High = "high";
    public const string Medium = "medium";
    public const string Low = "low";
    public const string None = "none";
}

/// <summary>Result of <c>vlgen impact</c> (serialized to camelCase JSON).</summary>
/// <param name="Base">Base file or revision (the "before" side).</param>
/// <param name="File">Compared file (the "after" side).</param>
/// <param name="Risk">One of <see cref="ImpactRisk"/>.</param>
/// <param name="Changes">Changed rungs, screen elements and hardware entries.</param>
/// <param name="Operands">Operands whose value, write order or readers may differ.</param>
/// <param name="Screens">Screens with changed elements or displaying affected values.</param>
/// <param name="Outputs">Physical outputs reached from the changed values.</param>
/// <param name="Conflicts">Full list behind the IMP findings.</param>
/// <param name="Unknown">What could not be determined for the affected part.</param>
public sealed record ImpactReport(
    string Base,
    string File,
    string Risk,
    ImpactChanges Changes,
    IReadOnlyList<ImpactOperand> Operands,
    IReadOnlyList<ImpactScreen> Screens,
    IReadOnlyList<ImpactOutput> Outputs,
    IReadOnlyList<ImpactConflict> Conflicts,
    IReadOnlyList<GraphUnknown> Unknown)
{
    /// <summary>Number of further outputs reached only through more rungs than the requested depth.</summary>
    public int OutputsBeyondDepth { get; init; }
}

/// <param name="Rungs">Rungs with a change other than the comment.</param>
/// <param name="CommentOnly">Number of rungs with a changed comment only.</param>
/// <param name="Elements">Changed screen elements.</param>
/// <param name="Hardware">Number of hardware differences.</param>
public sealed record ImpactChanges(
    IReadOnlyList<ImpactRung> Rungs,
    int CommentOnly,
    IReadOnlyList<ImpactElement> Elements,
    int Hardware);

/// <summary>Changed rung; <see cref="Change"/> is added, removed, changed, moved or transferred.</summary>
public sealed record ImpactRung(int StripId, string Subroutine, int? NumberBefore, int? NumberAfter, string Change);

/// <summary>Changed screen element; <see cref="Change"/> is added, removed or changed.</summary>
public sealed record ImpactElement(int Id, int Screen, string TypeName, string Change);

/// <summary>Place that writes or reads an operand.</summary>
public sealed record ImpactUse(string Node, string Where);

/// <summary>Affected operand.</summary>
/// <param name="Operand">Operand, e.g. <c>MB 23</c>.</param>
/// <param name="Description">Operand description.</param>
/// <param name="Role">value (may differ), order (written at another point of the scan) or use (read elsewhere).</param>
/// <param name="Reasons">ladder-write, hmi-touch, power-up, hardware, rung-order or readers.</param>
public sealed record ImpactOperand(
    string Operand,
    string? Description,
    string Role,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<ImpactUse> ProducersBefore,
    IReadOnlyList<ImpactUse> ProducersAfter,
    IReadOnlyList<ImpactUse> ConsumersBefore,
    IReadOnlyList<ImpactUse> ConsumersAfter);

/// <summary>Affected screen; reasons are changed and displays.</summary>
public sealed record ImpactScreen(int Id, string? Name, IReadOnlyList<string> Reasons, IReadOnlyList<string> Operands);

/// <summary>Affected physical output.</summary>
/// <param name="Operand">Output operand.</param>
/// <param name="Description">Operand description.</param>
/// <param name="Distance">0 = changed value itself; otherwise number of rungs between the change and the output.</param>
/// <param name="Via">Rungs of the shortest path, and the subroutines called on the way.</param>
public sealed record ImpactOutput(string Operand, string? Description, int Distance, IReadOnlyList<string> Via);

/// <summary>One operand behind an IMP finding.</summary>
public sealed record ImpactConflict(string Code, string Operand, IReadOnlyList<string> Nodes);

/// <summary>Impact report with the findings of reading and analyzing.</summary>
public sealed record ImpactResult(ImpactReport Report, IReadOnlyList<ToolIssue> Issues);
