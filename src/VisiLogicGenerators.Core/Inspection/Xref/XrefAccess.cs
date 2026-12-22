using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Inspection.Xref;

/// <summary>Kind of element access to an operand; <see cref="Inferred"/> means the direction was inferred from the pin for an unknown element code.</summary>
public readonly record struct XrefAccessInfo(string Access, bool Inferred);

/// <summary>
/// Classifier of the access (read, write, read and write, call) of a ladder element to the operand on a given pin.
/// </summary>
/// <remarks>
/// [ALGORITHM AND MATH]
/// Known families: contact and compare read the input operands; a coil writes the output operand; math, MOV (900) and LIN (1300)
/// read the inputs and write the result; INC and DEC change the operand in place (read and write); CALL and Load HMI have the "call" access.
/// Unknown element code (e.g. 1217, 1218, 1844): direction from the pin (<c>InIdx &gt; 0</c> is a read, <c>OutIdx &gt; 0</c> is a write) with <c>Inferred = true</c>.
/// An element without any operand pin (e.g. 1400) gives no use (null result).
/// </remarks>
public static class XrefAccess
{
    public const string Read = "read";
    public const string Write = "write";
    public const string ReadWrite = "read-write";
    public const string Call = "call";
    public const string Unknown = "unknown";

    private const int LoadHmi = 603;

    /// <summary>Whether the element code has known access semantics (otherwise the classifier infers from the pin).</summary>
    public static bool IsKnownElement(int elementType) =>
        VlxElementNames.FamilyOf(elementType) != VlxElementFamily.None
        || elementType is (int)VlxOpcode.Store or (int)VlxOpcode.Linearize or (int)VlxOpcode.Inc or (int)VlxOpcode.Dec
            or (int)VlxOpcode.CallSub or (int)VlxOpcode.Return or LoadHmi
        || VlxElementNames.IsWire(elementType);

    /// <summary>Classifies the access; null when the element is unknown and has no operand pin.</summary>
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
