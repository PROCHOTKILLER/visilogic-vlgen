namespace VisiLogicGenerators.Core.Projects;

public static partial class ProjectPlanner
{
    /// <summary>First temporary sequence number of new rungs from the <c>ladder</c> section (later <c>ApplyOrder</c> in the writer).</summary>
    public const int LadderSequenceBase = 31000;

    // [ARCHITECTURE AND ADR]
    // In-memory model of one edited rung. The element/rebind operations act on it one after another (each sees the result
    // of the previous one), and only at the end the difference from the initial state is turned into plan records.
    private sealed class LadderBinding
    {
        public int Type { get; set; }

        public int Address { get; set; }

        public int InIdx { get; init; }

        public int OutIdx { get; init; }

        public int OriginalType { get; init; }

        public int OriginalAddress { get; init; }
    }

    private sealed class LadderElement
    {
        public int Id { get; init; }

        public int Type { get; set; }

        public int Xs { get; set; }

        public int Ys { get; set; }

        public int Dx { get; set; }

        public int Dy { get; set; }

        /// <summary>Flow direction (<c>LineFlowDirection</c>) written for new 101 lines; 0 for the others (a 100 line gets its flow in the writer).</summary>
        public int Flow { get; init; }

        public int OriginalType { get; init; }

        public int OriginalXs { get; init; }

        public int OriginalYs { get; init; }

        public int OriginalDx { get; init; }

        public int OriginalDy { get; init; }

        public bool IsNew { get; init; }

        public bool Deleted { get; set; }

        public int? RiseFallId { get; init; }

        public List<LadderBinding> Bindings { get; } = [];
    }

    private sealed class LadderStripModel(int stripId, int originalHeight)
    {
        public int StripId { get; } = stripId;

        /// <summary><c>LdrStrips.Height</c> from the snapshot.</summary>
        public int OriginalHeight { get; } = originalHeight;

        /// <summary>New rung height after a geometry edit (null = no change).</summary>
        public int? NewHeight { get; set; }

        public List<LadderElement> Elements { get; } = [];

        /// <summary>The number or type of edge contacts changed: the <c>RiseFallTbl</c> indexes must be recalculated.</summary>
        public bool RiseDirty { get; set; }
    }

    private sealed class LadderStats
    {
        public int Deleted { get; set; }

        public int Moved { get; set; }

        public int Inserted { get; set; }

        public int Replaced { get; set; }

        public int ElementsEdited { get; set; }

        public int CommentsChanged { get; set; }

        /// <summary>Rungs moved to another subroutine (<c>move</c> with <c>toSubroutine</c>).</summary>
        public int Transferred { get; set; }
    }

    /// <summary>Operation resolved against the rungs of the source file (references checked, a Return anchor turned into the end).</summary>
    /// <param name="Target">Transfer between subroutines: context of the target subroutine against which the anchor was resolved (null = local operation).</param>
    private sealed record LadderStep(ResolvedLadderOperation Op, string Place, SnapshotStrip? Strip, SnapshotStrip? Anchor, LadderPlacement Placement, LadderContext? Target = null);

    /// <summary>Subroutine edited by the <c>ladder</c> section: source rungs in file order (number = index + 1) and the steps.</summary>
    private sealed class LadderContext(ResolvedLadderEntry entry, SnapshotFunction function, List<SnapshotStrip> strips)
    {
        public ResolvedLadderEntry Entry { get; } = entry;

        public SnapshotFunction Function { get; } = function;

        public List<SnapshotStrip> Strips { get; } = strips;

        public List<LadderStep> Steps { get; } = [];

        public HashSet<int> Deleted { get; } = [];

        public HashSet<int> Replaced { get; } = [];

        public HashSet<int> Moved { get; } = [];

        public bool Valid { get; set; } = true;

        /// <summary>Mutable planning state of this subroutine; also filled by transfer steps from other subroutines.</summary>
        public LadderWork Work { get; } = new();

        /// <summary>Context created only as a transfer target (a subroutine without its own <c>ladder</c> entry).</summary>
        public bool IsImplicit { get; init; }

        /// <summary>Number of rungs moved to this subroutine from other subroutines.</summary>
        public int InboundTransfers { get; set; }

        /// <summary>Source contexts that move rungs to this subroutine.</summary>
        public HashSet<LadderContext> Sources { get; } = [];

        public int NumberOf(SnapshotStrip strip) => Strips.IndexOf(strip) + 1;
    }
}
