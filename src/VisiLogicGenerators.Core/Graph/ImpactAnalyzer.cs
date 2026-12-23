using System.Globalization;
using VisiLogicGenerators.Core.Diff;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Inspection.Xref;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Graph;

/// <summary>Effects of the differences between two versions of a project; no OleDb, testable.</summary>
/// <remarks>
/// [WARNINGS AND CONSEQUENCES]
/// The outputs are followed through operands and subroutine calls. Rungs skipped by a jump or by a return from a subroutine,
/// and rungs that only changed their order, are not followed to the outputs.
/// </remarks>
internal static class ImpactAnalyzer
{
    public static ImpactResult Analyze(ProjectReading before, ProjectReading after, ProjectDiffReport diff, int depth)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(diff);
        ArgumentOutOfRangeException.ThrowIfNegative(depth);
        return new Analysis(new Side(before), new Side(after), diff, depth).Run();
    }

    private static string OperandId(int type, int address) => "operand:" + OperandFormat.Format(type, address);

    private static string RungId(int stripId) => "rung:" + stripId.ToString(CultureInfo.InvariantCulture);

    /// <summary>One version of the project with the lookups of its graph.</summary>
    private sealed class Side
    {
        public Side(ProjectReading reading)
        {
            Snapshot = reading.Snapshot;
            Graph = ProjectGraphBuilder.Build(reading.Snapshot, reading.Report.Displays);
            Index = new XrefBuilder.SnapshotIndex(reading.Snapshot);
            Nodes = Graph.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
            Into = Graph.Edges.ToLookup(e => e.To, StringComparer.Ordinal);
            OutOf = Graph.Edges.ToLookup(e => e.From, StringComparer.Ordinal);
            Hardware = HardwareSignatures(reading.Snapshot);
        }

        public InspectionSnapshot Snapshot { get; }

        public ProjectGraph Graph { get; }

        public XrefBuilder.SnapshotIndex Index { get; }

        public Dictionary<string, GraphNode> Nodes { get; }

        public ILookup<string, GraphEdge> Into { get; }

        public ILookup<string, GraphEdge> OutOf { get; }

        /// <summary>Hardware assignment of each operand, comparable between two files.</summary>
        public Dictionary<string, HashSet<string>> Hardware { get; }

        public List<string> Producers(string operand) => Into[operand]
            .Where(e => e.Kind is GraphEdgeKinds.Write or GraphEdgeKinds.Touch or GraphEdgeKinds.Io)
            .Select(e => e.From)
            .ToList();

        public List<string> Consumers(string operand) => OutOf[operand]
            .Where(e => e.Kind is GraphEdgeKinds.Read or GraphEdgeKinds.Display or GraphEdgeKinds.Io or GraphEdgeKinds.Unknown)
            .Select(e => e.To)
            .ToList();

        public List<ImpactUse> Uses(List<string> ids) => ids.ConvertAll(id => new ImpactUse(id, Nodes[id].Label));

        private static Dictionary<string, HashSet<string>> HardwareSignatures(InspectionSnapshot snapshot)
        {
            var elements = new Dictionary<int, string>();
            foreach (var element in snapshot.HwElements)
            {
                if (element.ElementId is { } elementId)
                {
                    elements.TryAdd(
                        elementId,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{element.GeneralType}/{element.RailIndex}/{element.ElementPosition}/{element.Model}"));
                }
            }

            var result = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (var row in snapshot.HwOperands)
            {
                var id = OperandId(row.TypeCode, row.Address);
                if (!result.TryGetValue(id, out var signatures))
                {
                    signatures = new HashSet<string>(StringComparer.Ordinal);
                    result[id] = signatures;
                }

                var element = elements.GetValueOrDefault(row.ElementId ?? 0, string.Empty);
                signatures.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{element}|{row.IoId}|{row.IoGeneralType}|{row.IoGeneralIndex}|{row.IoType}|{row.OperandIndex}|{row.FilterType}|{row.Units}|{row.NetworkId}"));
            }

            return result;
        }
    }

    private sealed class Analysis
    {
        private const string Added = "added";
        private const string Removed = "removed";
        private const string Changed = "changed";
        private const string Moved = "moved";
        private const string Transferred = "transferred";

        private const string RoleValue = "value";
        private const string RoleOrder = "order";
        private const string RoleUse = "use";

        private const string ReasonDisplays = "displays";
        private const string CoilDirect = "coil-direct";

        private const int MaxListed = 10;

        private readonly Side before;
        private readonly Side after;
        private readonly ProjectDiffReport diff;
        private readonly int depth;

        private readonly List<ImpactRung> rungs = [];
        private readonly HashSet<int> listedStrips = new();
        private readonly HashSet<string> contentBefore = new(StringComparer.Ordinal);
        private readonly HashSet<string> contentAfter = new(StringComparer.Ordinal);
        private readonly HashSet<string> orderRungs = new(StringComparer.Ordinal);
        private readonly HashSet<string> visitedRungs = new(StringComparer.Ordinal);
        private readonly Dictionary<string, (int Type, int Address)> keys = new(StringComparer.Ordinal);
        private readonly HashSet<string> physicalOutputs = new(StringComparer.Ordinal);
        private readonly List<ImpactConflict> conflicts = [];
        private int commentOnly;
        private int outputsBeyondDepth;

        public Analysis(Side before, Side after, ProjectDiffReport diff, int depth)
        {
            this.before = before;
            this.after = after;
            this.diff = diff;
            this.depth = depth;
        }

        public ImpactResult Run()
        {
            CollectRungs();
            CollectKeys();
            var elements = CollectElements();
            var hardware = HardwareCount();
            var operands = CollectOperands();
            var values = operands.Where(o => o.Value.Role == RoleValue).Select(o => o.Key).ToList();
            var screens = CollectScreens(elements, values);
            var outputs = CollectOutputs(values);
            CollectConflicts(operands, outputs);

            var changed = rungs.Count > 0 || elements.Count > 0 || hardware > 0 || operands.Count > 0 || screens.Count > 0;
            var report = new ImpactReport(
                diff.Base,
                diff.File,
                Risk(changed),
                new ImpactChanges(rungs, commentOnly, elements, hardware),
                operands.ConvertAll(o => o.Value),
                screens,
                outputs,
                conflicts,
                CollectUnknown(operands.ConvertAll(o => o.Key)))
            {
                OutputsBeyondDepth = outputsBeyondDepth,
            };
            return new ImpactResult(report, Findings());
        }

        // ------------------------------------------------------------ changes

        private void CollectRungs()
        {
            var ladder = diff.Ladder;
            if (ladder is null)
            {
                return;
            }

            foreach (var subroutine in ladder.Subroutines)
            {
                foreach (var rung in subroutine.Added)
                {
                    AddRung(new ImpactRung(rung.StripId, subroutine.Name, null, rung.Number, Added));
                    contentAfter.Add(RungId(rung.StripId));
                }

                foreach (var rung in subroutine.Removed)
                {
                    AddRung(new ImpactRung(rung.StripId, subroutine.Name, rung.Number, null, Removed));
                    contentBefore.Add(RungId(rung.StripId));
                }

                foreach (var rung in subroutine.Changed)
                {
                    AddRung(new ImpactRung(rung.StripId, subroutine.Name, rung.NumberBefore, rung.NumberAfter, Changed));
                    contentBefore.Add(RungId(rung.StripId));
                    contentAfter.Add(RungId(rung.StripId));
                }
            }

            // The diff only counts the rungs of added and removed subroutines, so they come from the snapshots.
            AddWholeSubroutines(ladder.AddedSubroutines, after, Added, contentAfter);
            AddWholeSubroutines(ladder.RemovedSubroutines, before, Removed, contentBefore);

            foreach (var rung in ladder.Transferred)
            {
                AddRung(new ImpactRung(rung.StripId, rung.ToSubroutine, rung.FromNumber, rung.ToNumber, Transferred));
                if (rung.Changed)
                {
                    contentBefore.Add(RungId(rung.StripId));
                    contentAfter.Add(RungId(rung.StripId));
                }
                else
                {
                    orderRungs.Add(RungId(rung.StripId));
                }
            }

            foreach (var subroutine in ladder.Subroutines)
            {
                foreach (var rung in subroutine.Moved)
                {
                    if (!listedStrips.Contains(rung.StripId))
                    {
                        AddRung(new ImpactRung(rung.StripId, subroutine.Name, rung.From, rung.To, Moved));
                        orderRungs.Add(RungId(rung.StripId));
                    }
                }
            }

            foreach (var subroutine in ladder.Subroutines)
            {
                commentOnly += subroutine.CommentChanged.Count(c => !listedStrips.Contains(c.StripId));
            }
        }

        private void AddRung(ImpactRung rung)
        {
            listedStrips.Add(rung.StripId);
            rungs.Add(rung);
        }

        private void AddWholeSubroutines(
            IReadOnlyList<DiffSubroutineRef> subroutines, Side side, string change, HashSet<string> content)
        {
            if (subroutines.Count == 0)
            {
                return;
            }

            var names = new HashSet<string>(subroutines.Select(s => s.Name), StringComparer.Ordinal);
            var strips = side.Index.Strips.Values
                .Where(s => names.Contains(side.Index.FunctionNames.GetValueOrDefault(s.FuncId, string.Empty)))
                .OrderBy(s => s.FuncId)
                .ThenBy(s => side.Index.RungByStrip[s.StripId]);
            foreach (var strip in strips)
            {
                var number = side.Index.RungByStrip[strip.StripId];
                AddRung(new ImpactRung(
                    strip.StripId,
                    side.Index.FunctionNames[strip.FuncId],
                    change == Removed ? number : null,
                    change == Added ? number : null,
                    change));
                content.Add(RungId(strip.StripId));
            }
        }

        private List<ImpactElement> CollectElements()
        {
            var result = new List<ImpactElement>();
            var displays = diff.Displays;
            if (displays is null)
            {
                return result;
            }

            var seen = new HashSet<(int Id, string Change)>();
            void Add(int id, int screen, string typeName, string change)
            {
                if (seen.Add((id, change)))
                {
                    result.Add(new ImpactElement(id, screen, typeName, change));
                }
            }

            foreach (var element in displays.ElementsAdded)
            {
                Add(element.Id, element.Screen, element.TypeName, Added);
            }

            foreach (var element in displays.ElementsRemoved)
            {
                Add(element.Id, element.Screen, element.TypeName, Removed);
            }

            foreach (var element in displays.ElementsChanged)
            {
                var row = after.Index.HmiElements.GetValueOrDefault(element.Id);
                Add(element.Id, element.Screen, HmiElementTypeNames.TypeName(row?.Type ?? 0), Changed);
            }

            var addedScreens = displays.Added.Select(d => d.Id).ToHashSet();
            foreach (var row in after.Snapshot.HmiElements.Where(e => addedScreens.Contains(e.DisplayId)))
            {
                Add(row.Id, row.DisplayId, HmiElementTypeNames.TypeName(row.Type ?? 0), Added);
            }

            var removedScreens = displays.Removed.Select(d => d.Id).ToHashSet();
            foreach (var row in before.Snapshot.HmiElements.Where(e => removedScreens.Contains(e.DisplayId)))
            {
                Add(row.Id, row.DisplayId, HmiElementTypeNames.TypeName(row.Type ?? 0), Removed);
            }

            return result.OrderBy(e => e.Screen).ThenBy(e => e.Id).ThenBy(e => e.Change, StringComparer.Ordinal).ToList();
        }

        private int HardwareCount()
        {
            var hardware = diff.Hardware;
            return hardware is null
                ? 0
                : (hardware.PlcModel is null ? 0 : 1)
                    + hardware.ElementsAdded.Count + hardware.ElementsRemoved.Count + hardware.ElementsChanged.Count
                    + hardware.AssignmentsAdded.Count + hardware.AssignmentsRemoved.Count + hardware.AssignmentsChanged.Count;
        }

        // ------------------------------------------------------------ operands

        private void CollectKeys()
        {
            foreach (var side in new[] { before, after })
            {
                foreach (var key in side.Graph.OperandKeys)
                {
                    keys.TryAdd(key.Key, key.Value);
                }

                foreach (var edge in side.Graph.Edges)
                {
                    if (edge.Kind == GraphEdgeKinds.Io && side.Graph.OperandKeys.ContainsKey(edge.From))
                    {
                        physicalOutputs.Add(edge.From);
                    }
                }
            }

            foreach (var (id, key) in keys)
            {
                if (key.Type == OperandTypeCodes.Output)
                {
                    physicalOutputs.Add(id);
                }
            }
        }

        private static Dictionary<string, string> PowerUps(Side side, Dictionary<string, (int Type, int Address)> keys)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (key, row) in side.Index.Operands)
            {
                if (!row.PowerUpEnabled || OperandTypeCodes.IsIgnored(key.Type) || OperandFormat.IsNone(key.Type, key.Address))
                {
                    continue;
                }

                var id = OperandId(key.Type, key.Address);
                keys.TryAdd(id, key);
                result[id] = InspectionBuilder.CleanText(row.PowerUp) ?? string.Empty;
            }

            return result;
        }

        private static HashSet<string> Written(Side side, HashSet<string> from)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            foreach (var edge in side.Graph.Edges)
            {
                if (edge.Kind == GraphEdgeKinds.Write && from.Contains(edge.From))
                {
                    result.Add(edge.To);
                }
            }

            return result;
        }

        private static Dictionary<string, HashSet<string>> Touches(Side side)
        {
            var result = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (var edge in side.Graph.Edges)
            {
                if (edge.Kind != GraphEdgeKinds.Touch)
                {
                    continue;
                }

                if (!result.TryGetValue(edge.To, out var sources))
                {
                    sources = new HashSet<string>(StringComparer.Ordinal);
                    result[edge.To] = sources;
                }

                sources.Add(edge.From);
            }

            return result;
        }

        private static bool SameSet(Dictionary<string, HashSet<string>> left, Dictionary<string, HashSet<string>> right, string id)
        {
            var hasLeft = left.TryGetValue(id, out var first);
            var hasRight = right.TryGetValue(id, out var second);
            return hasLeft == hasRight && (!hasLeft || first!.SetEquals(second!));
        }

        private List<KeyValuePair<string, ImpactOperand>> CollectOperands()
        {
            var writtenBefore = Written(before, contentBefore);
            var writtenAfter = Written(after, contentAfter);
            var reorderedBefore = Written(before, orderRungs);
            var reorderedAfter = Written(after, orderRungs);
            var touchesBefore = Touches(before);
            var touchesAfter = Touches(after);
            var powerBefore = PowerUps(before, keys);
            var powerAfter = PowerUps(after, keys);

            var result = new List<KeyValuePair<string, ImpactOperand>>();
            foreach (var (id, key) in keys.OrderBy(k => k.Value.Type).ThenBy(k => k.Value.Address))
            {
                var reasons = new List<string>();
                if (writtenBefore.Contains(id) || writtenAfter.Contains(id))
                {
                    reasons.Add("ladder-write");
                }

                if (!SameSet(touchesBefore, touchesAfter, id))
                {
                    reasons.Add("hmi-touch");
                }

                if (!string.Equals(powerBefore.GetValueOrDefault(id), powerAfter.GetValueOrDefault(id), StringComparison.Ordinal))
                {
                    reasons.Add("power-up");
                }

                if (!SameSet(before.Hardware, after.Hardware, id))
                {
                    reasons.Add("hardware");
                }

                var producersBefore = before.Producers(id);
                var producersAfter = after.Producers(id);
                var consumersBefore = before.Consumers(id);
                var consumersAfter = after.Consumers(id);

                string role;
                if (reasons.Count > 0)
                {
                    role = RoleValue;
                }
                else if (reorderedBefore.Contains(id) || reorderedAfter.Contains(id))
                {
                    role = RoleOrder;
                    reasons.Add("rung-order");
                }
                else if (!consumersBefore.ToHashSet(StringComparer.Ordinal).SetEquals(consumersAfter))
                {
                    role = RoleUse;
                    reasons.Add("readers");
                }
                else
                {
                    continue;
                }

                var description = InspectionBuilder.CleanText(after.Index.Operands.GetValueOrDefault(key)?.Description)
                    ?? InspectionBuilder.CleanText(before.Index.Operands.GetValueOrDefault(key)?.Description);
                result.Add(KeyValuePair.Create(id, new ImpactOperand(
                    OperandFormat.Format(key.Type, key.Address),
                    description,
                    role,
                    reasons,
                    before.Uses(producersBefore),
                    after.Uses(producersAfter),
                    before.Uses(consumersBefore),
                    after.Uses(consumersAfter))));
            }

            return result;
        }

        // ------------------------------------------------------------ screens and outputs

        private List<ImpactScreen> CollectScreens(List<ImpactElement> elements, List<string> values)
        {
            var changedScreens = elements.Select(e => e.Screen).ToHashSet();
            if (diff.Displays is { } displays)
            {
                changedScreens.UnionWith(displays.Added.Select(d => d.Id));
                changedScreens.UnionWith(displays.Removed.Select(d => d.Id));
            }

            var displayed = new SortedDictionary<int, List<string>>();
            foreach (var id in values)
            {
                foreach (var edge in after.OutOf[id])
                {
                    if (edge.Kind != GraphEdgeKinds.Display || after.Nodes[edge.To].Screen is not { } screen)
                    {
                        continue;
                    }

                    if (!displayed.TryGetValue(screen, out var operands))
                    {
                        operands = [];
                        displayed[screen] = operands;
                    }

                    var text = after.Nodes[id].Operand!;
                    if (operands.Count == 0 || operands[^1] != text)
                    {
                        operands.Add(text);
                    }
                }
            }

            var result = new List<ImpactScreen>();
            foreach (var screen in changedScreens.Union(displayed.Keys).Order())
            {
                var reasons = new List<string>();
                if (changedScreens.Contains(screen))
                {
                    reasons.Add(Changed);
                }

                if (displayed.TryGetValue(screen, out var operands))
                {
                    reasons.Add(ReasonDisplays);
                }

                var name = XrefBuilder.ScreenName(after.Index, screen) ?? XrefBuilder.ScreenName(before.Index, screen);
                result.Add(new ImpactScreen(screen, name, reasons, operands ?? []));
            }

            return result;
        }

        private List<ImpactOutput> CollectOutputs(List<string> values)
        {
            var distance = new Dictionary<string, int>(StringComparer.Ordinal);
            var parent = new Dictionary<string, (string Rung, string Source)>(StringComparer.Ordinal);
            var queue = new Queue<string>();
            foreach (var id in values.Concat(CalledByChangedRungs()))
            {
                if (distance.TryAdd(id, 0))
                {
                    queue.Enqueue(id);
                }
            }

            // [ALGORITHM AND MATH]
            // Breadth first over the new version. A source is an operand, whose readers are expanded, or a called subroutine,
            // whose rungs run only when it is called, so all of them are expanded. Every step has the same weight (one rung),
            // so the first path found is a shortest one.
            while (queue.TryDequeue(out var source))
            {
                var next = distance[source] + 1;
                foreach (var step in after.OutOf[source])
                {
                    if (step.Kind is not (GraphEdgeKinds.Read or GraphEdgeKinds.Unknown or GraphEdgeKinds.Contains)
                        || after.Nodes[step.To].Kind != GraphNodeKinds.Rung)
                    {
                        continue;
                    }

                    if (next <= depth)
                    {
                        visitedRungs.Add(step.To);
                    }

                    foreach (var effect in after.OutOf[step.To])
                    {
                        if (effect.Kind is GraphEdgeKinds.Write or GraphEdgeKinds.Call && distance.TryAdd(effect.To, next))
                        {
                            parent[effect.To] = (step.To, source);
                            queue.Enqueue(effect.To);
                        }
                    }
                }
            }

            var result = new List<ImpactOutput>();
            // An output whose only change is its power-up value has no I/O edge and no use, so the type decides as well.
            var reached = distance
                .Where(d => physicalOutputs.Contains(d.Key)
                    || (keys.TryGetValue(d.Key, out var known) && known.Type == OperandTypeCodes.Output))
                .OrderBy(d => d.Value)
                .ThenBy(d => keys[d.Key].Type)
                .ThenBy(d => keys[d.Key].Address);
            foreach (var (id, steps) in reached)
            {
                if (steps > depth)
                {
                    outputsBeyondDepth++;
                    continue;
                }

                var via = new List<string>();
                var current = id;
                while (parent.TryGetValue(current, out var origin))
                {
                    via.Add(origin.Rung);
                    if (!keys.ContainsKey(origin.Source))
                    {
                        via.Add(origin.Source);
                    }

                    current = origin.Source;
                }

                via.Reverse();
                var key = keys[id];
                var description = InspectionBuilder.CleanText(after.Index.Operands.GetValueOrDefault(key)?.Description)
                    ?? InspectionBuilder.CleanText(before.Index.Operands.GetValueOrDefault(key)?.Description);
                result.Add(new ImpactOutput(OperandFormat.Format(key.Type, key.Address), description, steps, via));
            }

            return result;
        }

        /// <summary>Subroutines whose calling condition may differ, because a changed rung calls or called them.</summary>
        private List<string> CalledByChangedRungs() => before.Graph.Edges
            .Where(e => e.Kind == GraphEdgeKinds.Call && contentBefore.Contains(e.From))
            .Concat(after.Graph.Edges.Where(e => e.Kind == GraphEdgeKinds.Call && contentAfter.Contains(e.From)))
            .Select(e => e.To)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // ------------------------------------------------------------ findings

        private void Conflict(string code, string operand, List<string> nodes)
        {
            var key = keys[operand];
            conflicts.Add(new ImpactConflict(code, OperandFormat.Format(key.Type, key.Address), nodes));
        }

        private static HashSet<string> CoilRungs(Side side, string operand) => side.Into[operand]
            .Where(e => e.Kind == GraphEdgeKinds.Write && e.Uses.Any(u => u.Element == CoilDirect))
            .Select(e => e.From)
            .ToHashSet(StringComparer.Ordinal);

        private static List<string> Neighbors(Side side, string operand) =>
            side.Producers(operand).Concat(side.Consumers(operand)).Distinct(StringComparer.Ordinal).ToList();

        private static bool HasWriteAndTouch(Side side, string operand) =>
            side.Into[operand].Any(e => e.Kind == GraphEdgeKinds.Write)
            && side.Into[operand].Any(e => e.Kind == GraphEdgeKinds.Touch);

        private void CollectConflicts(List<KeyValuePair<string, ImpactOperand>> operands, List<ImpactOutput> outputs)
        {
            var writtenByContent = Written(before, contentBefore);
            var writerNodes = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var (side, content) in new[] { (before, contentBefore), (after, contentAfter) })
            {
                foreach (var edge in side.Graph.Edges)
                {
                    if (edge.Kind != GraphEdgeKinds.Write || !content.Contains(edge.From))
                    {
                        continue;
                    }

                    if (!writerNodes.TryGetValue(edge.To, out var nodes))
                    {
                        nodes = [];
                        writerNodes[edge.To] = nodes;
                    }

                    if (!nodes.Contains(edge.From))
                    {
                        nodes.Add(edge.From);
                    }
                }
            }

            writtenByContent.UnionWith(Written(after, contentAfter));

            var rungsWithOutputBefore = before.Graph.Edges
                .Where(e => e.Kind == GraphEdgeKinds.Write && keys[e.To].Type == OperandTypeCodes.Output)
                .Select(e => e.From)
                .ToHashSet(StringComparer.Ordinal);

            foreach (var (id, key) in keys.OrderBy(k => k.Value.Type).ThenBy(k => k.Value.Address))
            {
                if (physicalOutputs.Contains(id) && writtenByContent.Contains(id))
                {
                    Conflict(ImpactIssueCodes.OutputWrittenByChange, id, writerNodes[id]);
                }

                var coilsAfter = CoilRungs(after, id);
                if (coilsAfter.Count >= 2 && !coilsAfter.IsSubsetOf(CoilRungs(before, id)))
                {
                    Conflict(ImpactIssueCodes.CoilConflict, id, coilsAfter.Order(StringComparer.Ordinal).ToList());
                }

                if (key.Type == OperandTypeCodes.Output)
                {
                    var newWriters = after.Into[id]
                        .Where(e => e.Kind == GraphEdgeKinds.Write && !rungsWithOutputBefore.Contains(e.From))
                        .Select(e => e.From)
                        .ToList();
                    if (newWriters.Count > 0)
                    {
                        Conflict(ImpactIssueCodes.NewOutputWriter, id, newWriters);
                    }
                }

                CheckFlow(id, key);
            }

            foreach (var output in outputs)
            {
                if (output.Distance > 0)
                {
                    conflicts.Add(new ImpactConflict(ImpactIssueCodes.OutputReachedIndirectly, output.Operand, output.Via));
                }
            }

            CheckIndirectReach(operands);

            var sorted = conflicts.OrderBy(c => c.Code, StringComparer.Ordinal).ToList();
            conflicts.Clear();
            conflicts.AddRange(sorted);
        }

        private void CheckFlow(string id, (int Type, int Address) key)
        {
            var producersBefore = before.Producers(id);
            var producersAfter = after.Producers(id);
            var consumersBefore = before.Consumers(id);
            var consumersAfter = after.Consumers(id);
            var system = XrefBuilder.SystemTypes.Contains(key.Type);
            var unknownAccess = after.OutOf[id].Any(e => e.Kind == GraphEdgeKinds.Unknown);

            if (producersBefore.Count > 0 && producersAfter.Count == 0 && consumersAfter.Count > 0
                && !system && !unknownAccess && key.Type != OperandTypeCodes.Input && !after.Hardware.ContainsKey(id))
            {
                Conflict(ImpactIssueCodes.ProducerLost, id, consumersAfter);
            }

            if (consumersBefore.Count > 0 && consumersAfter.Count == 0 && producersAfter.Count > 0
                && !system && !physicalOutputs.Contains(id))
            {
                Conflict(ImpactIssueCodes.ConsumerLost, id, producersAfter);
            }

            if (key.Type is OperandTypeCodes.Input or OperandTypeCodes.Output
                && after.Snapshot.HwOperands.Count > 0
                && !after.Hardware.ContainsKey(id)
                && UsedByProgram(after, id)
                && !UsedByProgram(before, id))
            {
                Conflict(ImpactIssueCodes.UnassignedIo, id, Neighbors(after, id));
            }

            if (HasWriteAndTouch(after, id) && !HasWriteAndTouch(before, id))
            {
                Conflict(ImpactIssueCodes.LadderAndHmiWrite, id, producersAfter);
            }
        }

        private static bool UsedByProgram(Side side, string operand) =>
            side.Into[operand].Any(e => e.Kind != GraphEdgeKinds.Io) || side.OutOf[operand].Any(e => e.Kind != GraphEdgeKinds.Io);

        private void CheckIndirectReach(List<KeyValuePair<string, ImpactOperand>> operands)
        {
            var first = before.Graph.IndirectBlocks.Concat(after.Graph.IndirectBlocks)
                .GroupBy(b => b.Type)
                .ToDictionary(g => g.Key, g => g.OrderBy(b => b.Address).ThenBy(b => b.Node, StringComparer.Ordinal).First());
            foreach (var (id, operand) in operands)
            {
                var key = keys[id];
                if (first.TryGetValue(key.Type, out var block) && block.Address <= key.Address)
                {
                    conflicts.Add(new ImpactConflict(ImpactIssueCodes.IndirectReach, operand.Operand, [block.Node]));
                }
            }
        }

        private string Risk(bool changed)
        {
            if (conflicts.Exists(c => c.Code is ImpactIssueCodes.OutputWrittenByChange
                    or ImpactIssueCodes.CoilConflict or ImpactIssueCodes.NewOutputWriter))
            {
                return ImpactRisk.High;
            }

            // Outputs beyond the depth count as well: a smaller --depth must not lower the risk.
            if (outputsBeyondDepth > 0
                || conflicts.Exists(c => c.Code is ImpactIssueCodes.OutputReachedIndirectly
                    or ImpactIssueCodes.ProducerLost or ImpactIssueCodes.UnassignedIo))
            {
                return ImpactRisk.Medium;
            }

            return changed ? ImpactRisk.Low : ImpactRisk.None;
        }

        private List<GraphUnknown> CollectUnknown(List<string> listed)
        {
            var relevant = new HashSet<string>(StringComparer.Ordinal);
            relevant.UnionWith(contentBefore);
            relevant.UnionWith(contentAfter);
            relevant.UnionWith(orderRungs);
            relevant.UnionWith(visitedRungs);

            var highest = new Dictionary<int, int>();
            foreach (var id in listed)
            {
                foreach (var side in new[] { before, after })
                {
                    relevant.UnionWith(side.Producers(id));
                    relevant.UnionWith(side.Consumers(id));
                }

                var key = keys[id];
                highest[key.Type] = Math.Max(key.Address, highest.GetValueOrDefault(key.Type, key.Address));
            }

            foreach (var block in before.Graph.IndirectBlocks.Concat(after.Graph.IndirectBlocks))
            {
                if (highest.TryGetValue(block.Type, out var address) && block.Address <= address)
                {
                    relevant.Add(block.Node);
                }
            }

            return before.Graph.Unknown.Concat(after.Graph.Unknown)
                .Distinct()
                .Where(u => u.Code == GraphIssueCodes.ExternalWrites || (u.Node is not null && relevant.Contains(u.Node)))
                .OrderBy(u => u.Code, StringComparer.Ordinal)
                .ThenBy(u => u.Node, StringComparer.Ordinal)
                .ThenBy(u => u.Element, StringComparer.Ordinal)
                .ThenBy(u => u.Operand, StringComparer.Ordinal)
                .ToList();
        }

        private List<ToolIssue> Findings()
        {
            var findings = new List<ToolIssue>();
            foreach (var group in conflicts.GroupBy(c => c.Code, StringComparer.Ordinal))
            {
                var operands = group.Select(c => c.Operand).ToList();
                var severity = group.Key is ImpactIssueCodes.OutputReachedIndirectly or ImpactIssueCodes.ConsumerLost
                    or ImpactIssueCodes.LadderAndHmiWrite or ImpactIssueCodes.IndirectReach
                    ? ToolIssueSeverity.Info
                    : ToolIssueSeverity.Warning;
                findings.Add(new ToolIssue(
                    severity,
                    group.Key,
                    Msg.Format(Template(group.Key), operands.Count, string.Join(", ", operands.Take(MaxListed)))));
            }

            return findings;
        }

        private static string Template(string code) => code switch
        {
            ImpactIssueCodes.OutputWrittenByChange => GraphText.Impact_OutputWrittenByChange,
            ImpactIssueCodes.OutputReachedIndirectly => GraphText.Impact_OutputReachedIndirectly,
            ImpactIssueCodes.CoilConflict => GraphText.Impact_CoilConflict,
            ImpactIssueCodes.NewOutputWriter => GraphText.Impact_NewOutputWriter,
            ImpactIssueCodes.ProducerLost => GraphText.Impact_ProducerLost,
            ImpactIssueCodes.ConsumerLost => GraphText.Impact_ConsumerLost,
            ImpactIssueCodes.UnassignedIo => GraphText.Impact_UnassignedIo,
            ImpactIssueCodes.LadderAndHmiWrite => GraphText.Impact_LadderAndHmiWrite,
            _ => GraphText.Impact_IndirectReach,
        };
    }
}
