using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Inspection.Xref;

/// <summary>Rodzaj dostępu elementu do operandu; <see cref="Inferred"/> oznacza kierunek wywnioskowany z pinu dla nieznanego kodu elementu.</summary>
public readonly record struct XrefAccessInfo(string Access, bool Inferred);

/// <summary>
/// Klasyfikator dostępu (odczyt, zapis, odczyt i zapis, wywołanie) elementu drabinki do operandu na danym pinie.
/// </summary>
/// <remarks>
/// [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
/// Znane rodziny: styk i porównanie czytają operandy wejściowe; cewka zapisuje operand wyjściowy; matematyka, MOV (900) i LIN (1300)
/// czytają wejścia i zapisują wynik; INC i DEC zmieniają operand w miejscu (odczyt i zapis); CALL i Load HMI mają dostęp „call”.
/// Nieznany kod elementu (np. 1217, 1218, 1844): kierunek z pinu (<c>InIdx &gt; 0</c> to odczyt, <c>OutIdx &gt; 0</c> to zapis) z <c>Inferred = true</c>.
/// Element bez żadnego pinu operandu (np. 1400) nie daje użycia (wynik null).
/// </remarks>
public static class XrefAccess
{
    public const string Read = "read";
    public const string Write = "write";
    public const string ReadWrite = "read-write";
    public const string Call = "call";
    public const string Unknown = "unknown";

    private const int LoadHmi = 603;

    /// <summary>Czy kod elementu ma znaną semantykę dostępu (inaczej klasyfikator wnioskuje z pinu).</summary>
    public static bool IsKnownElement(int elementType) =>
        VlxElementNames.FamilyOf(elementType) != VlxElementFamily.None
        || elementType is (int)VlxOpcode.Store or (int)VlxOpcode.Linearize or (int)VlxOpcode.Inc or (int)VlxOpcode.Dec
            or (int)VlxOpcode.CallSub or (int)VlxOpcode.Return or LoadHmi
        || VlxElementNames.IsWire(elementType);

    /// <summary>Klasyfikuje dostęp; null, gdy element nieznany i bez pinu operandu.</summary>
    public static XrefAccessInfo? Classify(int elementType, int inIdx, int outIdx)
    {
        switch (VlxElementNames.FamilyOf(elementType))
        {
            case VlxElementFamily.Contact:
            case VlxElementFamily.Compare:
                return new XrefAccessInfo(inIdx > 0 ? Read : Unknown, false);
            case VlxElementFamily.Coil:
                return new XrefAccessInfo(outIdx > 0 ? Write : Unknown, false);
            case VlxElementFamily.Math:
                return FromPin(inIdx, outIdx, inferred: false);
        }

        return elementType switch
        {
            (int)VlxOpcode.Store or (int)VlxOpcode.Linearize => FromPin(inIdx, outIdx, inferred: false),
            (int)VlxOpcode.Inc or (int)VlxOpcode.Dec => new XrefAccessInfo(ReadWrite, false),
            (int)VlxOpcode.CallSub or LoadHmi => new XrefAccessInfo(Call, false),
            (int)VlxOpcode.Return => new XrefAccessInfo(Unknown, false),
            _ when VlxElementNames.IsWire(elementType) => new XrefAccessInfo(Unknown, false),
            _ => FromPin(inIdx, outIdx, inferred: true),
        };
    }

    private static XrefAccessInfo? FromPin(int inIdx, int outIdx, bool inferred)
    {
        if (outIdx > 0)
        {
            return new XrefAccessInfo(Write, inferred);
        }

        return inIdx > 0 ? new XrefAccessInfo(Read, inferred) : null;
    }
}
