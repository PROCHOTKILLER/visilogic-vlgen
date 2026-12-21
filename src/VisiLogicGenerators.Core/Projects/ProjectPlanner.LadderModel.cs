namespace VisiLogicGenerators.Core.Projects;

public static partial class ProjectPlanner
{
    /// <summary>Pierwszy tymczasowy numer sekwencji nowych szczebli z sekcji <c>ladder</c> (potem <c>ApplyOrder</c> w writerze).</summary>
    public const int LadderSequenceBase = 31000;

    // [ARCHITEKTURA I ADR]
    // Model w pamięci jednego edytowanego szczebla. Operacje element/rebind działają na nim po kolei (kolejna widzi wynik
    // poprzedniej), a dopiero na końcu różnica względem stanu początkowego zamieniana jest na rekordy planu.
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

        /// <summary>Kierunek przepływu (<c>LineFlowDirection</c>) zapisywany dla nowych linii 101; dla pozostałych 0 (linia 100 dostaje flow w writerze).</summary>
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

        /// <summary><c>LdrStrips.Height</c> ze snapshotu.</summary>
        public int OriginalHeight { get; } = originalHeight;

        /// <summary>Nowa wysokość szczebla po edycji geometrii (null = bez zmiany).</summary>
        public int? NewHeight { get; set; }

        public List<LadderElement> Elements { get; } = [];

        /// <summary>Zmieniła się liczba lub typ styków zboczowych: indeksy <c>RiseFallTbl</c> trzeba przeliczyć.</summary>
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

        /// <summary>Szczeble przeniesione do innego podprogramu (<c>move</c> z <c>toSubroutine</c>).</summary>
        public int Transferred { get; set; }
    }

    /// <summary>Operacja rozwiązana względem szczebli pliku źródłowego (odwołania sprawdzone, kotwica Return zamieniona na koniec).</summary>
    /// <param name="Target">Przeniesienie między podprogramami: kontekst podprogramu docelowego, względem którego rozwiązano kotwicę (null = operacja lokalna).</param>
    private sealed record LadderStep(ResolvedLadderOperation Op, string Place, SnapshotStrip? Strip, SnapshotStrip? Anchor, LadderPlacement Placement, LadderContext? Target = null);

    /// <summary>Podprogram edytowany sekcją <c>ladder</c>: szczeble źródła w kolejności pliku (numer = indeks + 1) i kroki.</summary>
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

        /// <summary>Zmienny stan planowania tego podprogramu; wypełniany także przez kroki przeniesienia z innych podprogramów.</summary>
        public LadderWork Work { get; } = new();

        /// <summary>Kontekst utworzony wyłącznie jako cel przeniesień (podprogram bez własnej pozycji <c>ladder</c>).</summary>
        public bool IsImplicit { get; init; }

        /// <summary>Liczba szczebli przeniesionych do tego podprogramu z innych podprogramów.</summary>
        public int InboundTransfers { get; set; }

        /// <summary>Konteksty źródłowe, które przenoszą szczeble do tego podprogramu.</summary>
        public HashSet<LadderContext> Sources { get; } = [];

        public int NumberOf(SnapshotStrip strip) => Strips.IndexOf(strip) + 1;
    }
}
