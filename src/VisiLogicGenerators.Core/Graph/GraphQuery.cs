using VisiLogicGenerators.Core.Inspection.Xref;

namespace VisiLogicGenerators.Core.Graph;

/// <summary>Selection of a part of the graph; empty lists select the whole graph.</summary>
/// <param name="Operands">Start operands or ranges.</param>
/// <param name="Subroutines">Start subroutines by name or function id.</param>
/// <param name="Displays">Start screens by id or name.</param>
/// <param name="Depth">Number of data-flow steps from the start nodes.</param>
public sealed record GraphQuery(
    IReadOnlyList<XrefOperandSpec> Operands,
    IReadOnlyList<string> Subroutines,
    IReadOnlyList<string> Displays,
    int Depth = 1);
