namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Dodatkowe, droższe odczyty bazy poza podstawowym zestawem sekcji <c>inspect</c>.</summary>
public sealed record InspectionReadOptions
{
    /// <summary>Szczegóły elementów HMI (pozycja, kolory, tekst, blob Binary); potrzebne dla <c>--display</c>.</summary>
    public bool DisplayDetails { get; init; }

    /// <summary>Operandy z kolumn HMI, trendów i krzywych oraz typ elementów HMI; potrzebne dla <c>xref</c>.</summary>
    public bool OperandRefs { get; init; }
}
