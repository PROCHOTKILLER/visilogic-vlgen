namespace VisiLogicGenerators.Core.Subroutines;

/// <summary>Constants of the ladder rung grid geometry (VisiLogic column units) and element widths.</summary>
public static class VlxGeometry
{
    /// <summary>Grid row holding all elements of a logic rung.</summary>
    public const int RungRow = 4;

    /// <summary>Row of the Return element in the last rung.</summary>
    public const int ReturnRow = 5;

    // [ARCHITECTURE AND ADR]
    // Native VisiLogic grid: series elements touch each other (no wires between them), the coil sits in column 30
    // (occupies 30..36), and the right edge of the rung is column 36, to which output blocks are aligned.

    /// <summary>Output coil column (occupies columns 30..36).</summary>
    public const int CoilColumn = 30;

    /// <summary>Right edge of the rung (end of the coil); output blocks are aligned to it.</summary>
    public const int RungEnd = 36;

    /// <summary>Bus column of mixed outputs (coils together with blocks in one rung).</summary>
    public const int MixedBusColumn = 22;

    public const int ContactWidth = 6;
    public const int CoilWidth = 6;
    public const int BlockWidth = 13;

    /// <summary>Width of a subroutine call (CALL 601).</summary>
    public const int CallWidth = 12;

    public const int LinearizeWidth = 17;

    /// <summary>Rung height stored in <c>Height</c>.</summary>
    public const int StripHeight = 14;

    /// <summary>Width of the element with the given opcode; <see langword="null"/> for wires and elements without a fixed width.</summary>
    public static int? WidthOf(int opcode) => opcode switch
    {
        >= (int)VlxOpcode.ContactNo and <= (int)VlxOpcode.ContactFalling => ContactWidth,
        >= (int)VlxOpcode.CoilDirect and <= (int)VlxOpcode.CoilToggle => CoilWidth,
        (int)VlxOpcode.Linearize => LinearizeWidth,
        >= VlxCompareRange.FirstCompare and <= VlxCompareRange.LastCompare => BlockWidth,
        >= (int)VlxOpcode.MathSub and <= (int)VlxOpcode.MathMod => BlockWidth,
        (int)VlxOpcode.CallSub => CallWidth,
        (int)VlxOpcode.Store or (int)VlxOpcode.Inc or (int)VlxOpcode.Dec => BlockWidth,
        _ => null,
    };

    /// <summary>Coil output (coils and timers, opcodes 204..212): always in column <see cref="CoilColumn"/>.</summary>
    public static bool IsCoilOutput(int opcode) =>
        opcode is >= (int)VlxOpcode.CoilDirect and <= (int)VlxOpcode.CoilToggle;

    /// <summary>Box output (store, inc, dec, call): block with its right edge aligned to <see cref="RungEnd"/>.</summary>
    public static bool IsBoxOutput(int opcode) =>
        opcode is (int)VlxOpcode.Store or (int)VlxOpcode.Inc or (int)VlxOpcode.Dec or (int)VlxOpcode.CallSub;

    /// <summary>Inline output (math, linearization): the element sits right after the conditions, with no wire after it.</summary>
    public static bool IsInlineOutput(int opcode) =>
        opcode is >= (int)VlxOpcode.MathSub and <= (int)VlxOpcode.MathMod or (int)VlxOpcode.Linearize;

    /// <summary>X column of an output aligned to the right edge: coil 30, a block of the given width at <see cref="RungEnd"/> minus the width.</summary>
    public static int OutputColumnOf(int opcode, int width) =>
        IsCoilOutput(opcode) ? CoilColumn : RungEnd - width;

    /// <summary>Current flow direction in a vertical wire: branch join (current from the lower row upwards).</summary>
    public const int FlowJoin = 1;

    /// <summary>Current flow direction in a vertical wire: branching (current from the upper row downwards).</summary>
    public const int FlowBranch = 2;

    /// <summary>Current flow direction in a vertical wire: both directions (several rows fed from the left, outputs split in the same column).</summary>
    public const int FlowBoth = 5;

    /// <summary>Flow stored for a horizontal wire (100).</summary>
    public const int FlowHorizontal = 3;

    /// <summary>Row margin below the last rung element counted into <c>LdrStrips.Height</c>.</summary>
    public const int StripHeightMargin = 3;

    /// <summary>Height (number of grid rows) occupied by the element with the given opcode.</summary>
    /// <remarks>
    /// [INTENT AND RATIONALE]
    /// The spacing of a parallel row equals the height of the elements in the row above (observation from K9). For unknown
    /// and large elements 14 is assumed: a larger spacing is safe, a smaller one would make elements overlap.
    /// </remarks>
    public static int HeightOf(int opcode) => opcode switch
    {
        >= (int)VlxOpcode.ContactNo and <= (int)VlxOpcode.ContactFalling => 7,
        >= (int)VlxOpcode.CoilDirect and <= (int)VlxOpcode.CoilToggle => 7,
        (int)VlxOpcode.Store or (int)VlxOpcode.Inc or (int)VlxOpcode.Dec or (int)VlxOpcode.CallSub => 7,
        >= VlxCompareRange.FirstCompare and <= VlxCompareRange.LastCompare => 10,
        _ => 14,
    };

    public static bool IsKnownOpcode(int opcode) => Enum.IsDefined(typeof(VlxOpcode), opcode);
}
