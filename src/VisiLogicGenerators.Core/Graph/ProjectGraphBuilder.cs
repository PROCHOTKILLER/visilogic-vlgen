using System.Globalization;
using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Inspection.Xref;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Graph;

/// <summary>Builds the dependency graph from a database snapshot; no OleDb, testable.</summary>
/// <remarks>
/// [ARCHITECTURE AND ADR]
/// Operand uses come only from the xref methods of <see cref="XrefBuilder"/>, so the graph agrees with <c>xref</c> by construction.
/// The snapshot must be read with the ladder and with operand references, otherwise HMI column operands are missing.
/// </remarks>
public static class ProjectGraphBuilder
{
    public static ProjectGraph Build(InspectionSnapshot snapshot) => Build(snapshot, null);

    /// <param name="snapshot">Database rows.</param>
    /// <param name="displays">Screen details of the inspection report, used only for the element texts.</param>
    internal static ProjectGraph Build(InspectionSnapshot snapshot, IReadOnlyList<DisplayInfo>? displays)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new Builder(snapshot, displays).Run();
    }

    private readonly record struct SortKey(int Rank, long Primary, long Secondary, string Text);

    private sealed class Builder
    {
        private const int JumpTargetType = 29;
        private const int JumpElement = 600;

        private const int OperandRank = 0;
        private const int SubroutineRank = 1;
        private const int RungRank = 2;
        private const int ScreenRank = 3;
        private const int ElementRank = 4;
        private const int TableRank = 5;
        private const int IoRank = 6;
        private const int RefRank = 7;

        private const string MemoryLinked = "memory-linked";

        private static readonly HashSet<int> IndirectCodes =
        [
            1000, 1205, 1206, 1207, 1210, 1211, 1212, 1213, 1217, 1218,
            1219, 1220, 1221, 1226, 1233, 1234, 1247, 1255, 1636, 1640,
        ];

        private static readonly HashSet<int> DataTableCodes = [1402, 1403, 1630, 1631, 1637, 1697];

        private readonly InspectionSnapshot snapshot;
        private readonly XrefBuilder.SnapshotIndex index;
        private readonly Dictionary<int, string> texts = new();
        private readonly Dictionary<string, (GraphNode Node, SortKey Key)> nodes = new(StringComparer.Ordinal);
        private readonly Dictionary<(string From, string To, string Kind), List<GraphUse>> edges = new();
        private readonly HashSet<GraphUnknown> unknown = new();
        private readonly Dictionary<string, (int Type, int Address)> operandKeys = new(StringComparer.Ordinal);
        private readonly HashSet<GraphIndirectBlock> indirectBlocks = new();

        public Builder(InspectionSnapshot snapshot, IReadOnlyList<DisplayInfo>? displays)
        {
            this.snapshot = snapshot;
            index = new XrefBuilder.SnapshotIndex(snapshot);
            if (displays is null)
            {
                return;
            }

            foreach (var display in displays)
            {
                if (display.Details is null)
                {
                    continue;
                }

                foreach (var element in display.Details)
                {
                    var text = InspectionBuilder.CleanText(element.Text)
                        ?? InspectionBuilder.CleanText(element.Txt1)
                        ?? InspectionBuilder.CleanText(element.DrawingText);
                    if (text is not null)
                    {
                        texts.TryAdd(element.Id, text);
                    }
                }
            }
        }

        public ProjectGraph Run()
        {
            AddSubroutinesAndRungs();
            AddScreensAndElements();
            AddTables();
            AddOperands();
            AddHardware();
            AddControlFlowAndUnknowns();
            unknown.Add(new GraphUnknown(GraphIssueCodes.ExternalWrites, GraphText.Graph_ReasonExternalWrites, null, null, null));
            return Finish();
        }

        private static bool IsOperand(int type, int address) =>
            type != JumpTargetType && !OperandTypeCodes.IsIgnored(type) && !OperandFormat.IsNone(type, address);

        private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);

        private static string Join(string first, string? second) => second is null ? first : first + " " + second;

        private void AddNode(GraphNode node, SortKey key) => nodes.TryAdd(node.Id, (node, key));

        private void AddEdge(string from, string to, string kind, GraphUse? use = null)
        {
            if (!edges.TryGetValue((from, to, kind), out var uses))
            {
                uses = [];
                edges[(from, to, kind)] = uses;
            }

            if (use is not null)
            {
                uses.Add(use);
            }
        }

        private static string RungId(int stripId) => "rung:" + Invariant(stripId);

        private string EnsureSubroutine(int funcId)
        {
            var id = "subroutine:" + Invariant(funcId);
            var name = index.FunctionNames.GetValueOrDefault(funcId);
            AddNode(
                new GraphNode(id, GraphNodeKinds.Subroutine, name ?? id) { Name = name },
                new SortKey(SubroutineRank, funcId, 0, string.Empty));
            return id;
        }

        private string EnsureScreen(int screen)
        {
            var id = "screen:" + Invariant(screen);
            var name = XrefBuilder.ScreenName(index, screen);
            AddNode(
                new GraphNode(id, GraphNodeKinds.Screen, Join(Invariant(screen), name)) { Screen = screen, Name = name },
                new SortKey(ScreenRank, screen, 0, string.Empty));
            return id;
        }

        private string EnsureElement(int elementId)
        {
            var id = "element:" + Invariant(elementId);
            if (nodes.ContainsKey(id))
            {
                return id;
            }

            index.HmiElements.TryGetValue(elementId, out var row);
            var typeName = row?.Type is { } type ? HmiElementTypeNames.TypeName(type) : null;
            var text = texts.GetValueOrDefault(elementId) ?? InspectionBuilder.CleanText(row?.Text);
            AddNode(
                new GraphNode(id, GraphNodeKinds.Element, Join(Join(typeName ?? "element", Invariant(elementId)), text))
                {
                    TypeName = typeName,
                    Screen = row?.DisplayId,
                    Text = text,
                },
                new SortKey(ElementRank, elementId, 0, string.Empty));
            if (row is not null)
            {
                AddEdge(EnsureScreen(row.DisplayId), id, GraphEdgeKinds.Contains);
            }

            return id;
        }

        private void AddSubroutinesAndRungs()
        {
            foreach (var function in snapshot.LadderFunctions)
            {
                EnsureSubroutine(function.Id);
            }

            foreach (var strip in index.Strips.Values)
            {
                var number = index.RungByStrip[strip.StripId];
                var subroutine = index.FunctionNames.GetValueOrDefault(strip.FuncId, string.Empty);
                var comment = InspectionBuilder.CleanText(strip.Comment);
                var id = RungId(strip.StripId);
                var label = string.Create(CultureInfo.InvariantCulture, $"{subroutine} #{number}");
                AddNode(
                    new GraphNode(id, GraphNodeKinds.Rung, Join(label, comment))
                    {
                        Subroutine = subroutine,
                        Number = number,
                        Comment = comment,
                        StripId = strip.StripId,
                    },
                    new SortKey(RungRank, strip.FuncId, number, string.Empty));
                if (index.FunctionNames.ContainsKey(strip.FuncId))
                {
                    AddEdge(EnsureSubroutine(strip.FuncId), id, GraphEdgeKinds.Contains);
                }
            }
        }

        private void AddScreensAndElements()
        {
            foreach (var page in snapshot.Pages)
            {
                EnsureScreen(page.Id);
            }

            foreach (var element in snapshot.HmiElements)
            {
                EnsureElement(element.Id);
            }
        }

        private void AddTables()
        {
            if (snapshot.DataTables is null)
            {
                return;
            }

            foreach (var table in snapshot.DataTables)
            {
                var id = "table:" + Invariant(table.TableId);
                AddNode(
                    new GraphNode(id, GraphNodeKinds.Table, table.Name) { Name = table.Name },
                    new SortKey(TableRank, table.TableId, 0, string.Empty));
            }
        }

        private string EnsureOperand(int type, int address)
        {
            var text = OperandFormat.Format(type, address);
            var id = "operand:" + text;
            if (operandKeys.TryAdd(id, (type, address)))
            {
                index.Operands.TryGetValue((type, address), out var row);
                var description = InspectionBuilder.CleanText(row?.Description);
                AddNode(
                    new GraphNode(id, GraphNodeKinds.Operand, description is null ? text : text + " - " + description)
                    {
                        Operand = text,
                        Description = description,
                        PowerUp = row is { PowerUpEnabled: true } ? InspectionBuilder.CleanText(row.PowerUp) : null,
                    },
                    new SortKey(OperandRank, type, address, string.Empty));
            }

            return id;
        }

        private void AddOperands()
        {
            var keys = new HashSet<(int Type, int Address)>();
            keys.UnionWith(snapshot.LadderBindings.Select(b => (b.TypeCode, b.Address)));
            keys.UnionWith(snapshot.HmiOperands.Select(o => (o.TypeCode, o.Address)));
            keys.UnionWith(snapshot.OperandRefs.Select(r => (r.TypeCode, r.Address)));
            keys.UnionWith(snapshot.HwOperands.Select(o => (o.TypeCode, o.Address)));

            // Inferred accesses are already flagged on each use; the aggregated list of the xref findings is not needed here.
            var inferred = new SortedDictionary<int, List<string>>();
            foreach (var key in keys.Where(k => IsOperand(k.Type, k.Address)).Order())
            {
                var id = EnsureOperand(key.Type, key.Address);
                foreach (var use in XrefBuilder.BuildLadderUses(key, index, id, inferred))
                {
                    AddLadderUse(id, use);
                }

                foreach (var use in XrefBuilder.BuildHmiUses(key, index))
                {
                    AddHmiUse(id, use);
                }
            }
        }

        private void AddLadderUse(string operand, XrefLadderUse use)
        {
            var rung = RungId(use.StripId);
            var detail = new GraphUse(use.Element, use.Pin, null, use.Inferred);
            switch (use.Access)
            {
                case XrefAccess.Read:
                    AddEdge(operand, rung, GraphEdgeKinds.Read, detail);
                    break;
                case XrefAccess.Write:
                    AddEdge(rung, operand, GraphEdgeKinds.Write, detail);
                    break;
                case XrefAccess.ReadWrite:
                    AddEdge(operand, rung, GraphEdgeKinds.Read, detail);
                    AddEdge(rung, operand, GraphEdgeKinds.Write, detail);
                    break;
                default:
                    AddEdge(operand, rung, GraphEdgeKinds.Unknown, detail);
                    break;
            }
        }

        private void AddHmiUse(string operand, XrefHmiUse use)
        {
            var owner = EnsureOwner(use);
            var detail = new GraphUse(use.ElementType, null, use.Purpose, null);
            switch (use.Access)
            {
                case XrefAccess.Read:
                    AddEdge(operand, owner, GraphEdgeKinds.Display, detail);
                    break;
                case XrefAccess.Write:
                    AddEdge(owner, operand, GraphEdgeKinds.Touch, detail);
                    break;
                case XrefAccess.ReadWrite:
                    // Keypad entry shows the value and writes it.
                    AddEdge(operand, owner, GraphEdgeKinds.Display, detail);
                    AddEdge(owner, operand, GraphEdgeKinds.Touch, detail);
                    break;
                default:
                    AddEdge(operand, owner, GraphEdgeKinds.Unknown, detail);
                    break;
            }
        }

        private string EnsureOwner(XrefHmiUse use)
        {
            if (use.ElementId is { } elementId)
            {
                return EnsureElement(elementId);
            }

            var owner = use.OwnerId ?? 0;
            if (use.Source is "Pages" or "HMIJumps")
            {
                return EnsureScreen(owner);
            }

            var id = "ref:" + use.Source + ":" + Invariant(owner);
            AddNode(
                new GraphNode(id, GraphNodeKinds.Ref, use.Source + " " + Invariant(owner)),
                new SortKey(RefRank, owner, 0, use.Source));
            return id;
        }

        private void AddHardware()
        {
            var models = new Dictionary<int, string>();
            foreach (var element in snapshot.HwElements)
            {
                if (element.ElementId is { } elementId)
                {
                    models.TryAdd(elementId, element.Model.Trim());
                }
            }

            var rows = snapshot.HwOperands
                .Where(o => IsOperand(o.TypeCode, o.Address))
                .OrderBy(o => o.ElementId ?? 0)
                .ThenBy(o => o.TypeCode)
                .ThenBy(o => o.Address)
                .ThenBy(o => o.IoId ?? -1)
                .ThenBy(o => o.OperandIndex ?? 0);
            foreach (var row in rows)
            {
                var operand = EnsureOperand(row.TypeCode, row.Address);
                var elementId = row.ElementId ?? 0;
                var text = OperandFormat.Format(row.TypeCode, row.Address);
                var id = string.Create(CultureInfo.InvariantCulture, $"io:{elementId}:{text}");
                var kind = row.IoId is >= 0 && row.IoGeneralType is > 0
                    ? HardwareIniReader.IoKindOf(row.IoGeneralType.Value)
                    : HardwareIoKind.Unknown;
                var model = models.GetValueOrDefault(elementId);
                AddNode(
                    new GraphNode(id, GraphNodeKinds.Io, model is null ? text : model + " " + text)
                    {
                        Operand = text,
                        TypeName = kind == HardwareIoKind.Unknown ? null : kind.ToString(),
                        Name = model,
                    },
                    new SortKey(IoRank, elementId, ((long)row.TypeCode << 32) + row.Address, string.Empty));

                // [ERROR HANDLING AND EDGE CASES]
                // Channels with operands in both directions (counters, fast outputs) keep an unknown direction instead of a guess.
                if (row.TypeCode == OperandTypeCodes.Output || kind is HardwareIoKind.AnalogOutput or HardwareIoKind.Pwm)
                {
                    AddEdge(operand, id, GraphEdgeKinds.Io, new GraphUse(null, null, null, null));
                }
                else if (row.TypeCode == OperandTypeCodes.Input
                    || kind is HardwareIoKind.AnalogInput or HardwareIoKind.Temperature or HardwareIoKind.LoadCell)
                {
                    AddEdge(id, operand, GraphEdgeKinds.Io, new GraphUse(null, null, null, null));
                }
                else
                {
                    AddEdge(id, operand, GraphEdgeKinds.Io, new GraphUse(null, null, MemoryLinked, null));
                }
            }
        }

        private void AddControlFlowAndUnknowns()
        {
            var bindings = snapshot.LadderBindings.ToLookup(b => b.ElementId);
            foreach (var element in index.Elements.Values.OrderBy(e => e.StripId).ThenBy(e => e.Xs).ThenBy(e => e.Ys).ThenBy(e => e.ElementId))
            {
                // Elements of a missing rung are dead rows and never run.
                if (!index.Strips.ContainsKey(element.StripId))
                {
                    continue;
                }

                var rung = RungId(element.StripId);
                var name = VlxElementNames.NameOf(element.Type);
                var ordered = bindings[element.ElementId]
                    .OrderBy(b => b.InIdx > 0 ? 0 : 1)
                    .ThenBy(b => b.InIdx)
                    .ThenBy(b => b.OutIdx)
                    .ToList();

                foreach (var binding in ordered)
                {
                    var use = new GraphUse(name, InspectionBuilder.PinName(binding), null, null);
                    switch (binding.TypeCode)
                    {
                        case OperandTypeCodes.SubroutineCall:
                            AddEdge(rung, EnsureSubroutine(binding.Address), GraphEdgeKinds.Call, use);
                            break;
                        case OperandTypeCodes.HmiPage:
                            AddEdge(rung, EnsureScreen(binding.Address), GraphEdgeKinds.Load, use);
                            break;
                        case JumpTargetType when index.Strips.ContainsKey(binding.Address):
                            AddEdge(rung, RungId(binding.Address), GraphEdgeKinds.Jump, use);
                            break;
                    }
                }

                if (element.Type != JumpElement && !XrefAccess.IsKnownElement(element.Type) && !VlxElementNames.IsWire(element.Type))
                {
                    unknown.Add(new GraphUnknown(
                        GraphIssueCodes.UnknownElementCode, Msg.Format(GraphText.Graph_ReasonUnknownElement, element.Type), rung, name, null));
                }

                if (IndirectCodes.Contains(element.Type))
                {
                    var first = ordered.Find(b => IsOperand(b.TypeCode, b.Address));
                    var operand = first is null ? null : OperandFormat.Format(first.TypeCode, first.Address);
                    unknown.Add(new GraphUnknown(GraphIssueCodes.IndirectAddressing, GraphText.Graph_ReasonIndirect, rung, name, operand));
                    if (first is not null)
                    {
                        indirectBlocks.Add(new GraphIndirectBlock(rung, first.TypeCode, first.Address));
                    }
                }

                if (DataTableCodes.Contains(element.Type))
                {
                    unknown.Add(new GraphUnknown(GraphIssueCodes.DataTableBlock, GraphText.Graph_ReasonDataTable, rung, name, null));
                }
            }
        }

        private ProjectGraph Finish()
        {
            var ordered = nodes.Values
                .OrderBy(n => n.Key.Rank)
                .ThenBy(n => n.Key.Primary)
                .ThenBy(n => n.Key.Secondary)
                .ThenBy(n => n.Key.Text, StringComparer.Ordinal)
                .ThenBy(n => n.Node.Id, StringComparer.Ordinal)
                .Select(n => n.Node)
                .ToList();

            var position = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < ordered.Count; i++)
            {
                position[ordered[i].Id] = i;
            }

            var orderedEdges = edges
                .OrderBy(e => position[e.Key.From])
                .ThenBy(e => position[e.Key.To])
                .ThenBy(e => e.Key.Kind, StringComparer.Ordinal)
                .Select(e => new GraphEdge(e.Key.From, e.Key.To, e.Key.Kind, e.Value))
                .ToList();

            var orderedUnknown = unknown
                .OrderBy(u => u.Code, StringComparer.Ordinal)
                .ThenBy(u => u.Node is null ? -1 : position.GetValueOrDefault(u.Node, -1))
                .ThenBy(u => u.Element, StringComparer.Ordinal)
                .ThenBy(u => u.Operand, StringComparer.Ordinal)
                .ToList();

            return new ProjectGraph(ordered, orderedEdges, orderedUnknown)
            {
                OperandKeys = operandKeys,
                IndirectBlocks = indirectBlocks
                    .OrderBy(b => b.Type)
                    .ThenBy(b => b.Address)
                    .ThenBy(b => position.GetValueOrDefault(b.Node, -1))
                    .ToList(),
            };
        }
    }
}
