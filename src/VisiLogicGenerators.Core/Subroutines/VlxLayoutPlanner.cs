using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Subroutines;

/// <summary>Pure rung geometry: builds the row plan of the <c>expimp_Ldr*</c> tables from a validated subroutine without database access.</summary>
public static class VlxLayoutPlanner
{
    // [ARCHITECTURE AND ADR]
    // Planning is separated from the Jet write: the geometry (Xs, Ys, wires, numbering) is deterministic and testable
    // without an OLE DB provider; VlxDatabaseWriter only transfers the finished plan into a copy of the .vlx template.
    private const int FirstId = 1;

    /// <summary>End column of the last series position (<c>ce</c>); elements touch each other, so it is the sum of position widths (an OR group takes the width of its widest branch).</summary>
    public static int MeasureRungEnd(IReadOnlyList<VlxSeriesItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return items.Sum(item => WidthOfItem(item));
    }

    // [ALGORITHM AND MATH]
    // The width limit depends on the output kind: coil at X 30 (ce <= 30), box block at X = 36 - width (store/inc/dec 23,
    // CALL 24), an inline block ends at column 36 at the latest (ce + width <= 36), and several outputs with a block use
    // the bus at X 22. Several coil-only outputs have the bus in the coil column (30).

    /// <summary>Checks whether the rung conditions fit before the outputs; returns a localized message or <see langword="null"/> when the layout is valid.</summary>
    public static string? CheckFit(IReadOnlyList<VlxSeriesItem> items, IReadOnlyList<VlxElementSpec> outputs)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(outputs);

        if (outputs.Count > 1 && outputs.Any(o => o.Opcode == VlxOpcode.Linearize))
        {
            return CoreText.Subroutines_LinearizeOnlyOutput;
        }

        var end = MeasureRungEnd(items);
        var (limit, description) = DescribeLimit(outputs);
        if (end > limit)
        {
            return Msg.Format(CoreText.Subroutines_ConditionsTooWide, end, limit, description);
        }

        // [ERROR HANDLING AND EDGE CASES]
        // An OR group ending exactly in the output bus column: the join segment (flow 1) and the output branching segment
        // (flow 2) would lie in the same column and overlap.
        if (outputs.Count > 1 && end == limit && items.Count > 0 && items[^1] is VlxParallelSpec)
        {
            return Msg.Format(CoreText.Subroutines_GroupEndsAtBus, end, description);
        }

        return null;
    }

    private static (int Limit, string Description) DescribeLimit(IReadOnlyList<VlxElementSpec> outputs)
    {
        if (outputs.Count > 1)
        {
            return outputs.All(o => VlxGeometry.IsCoilOutput((int)o.Opcode))
                ? (VlxGeometry.CoilColumn, Msg.Format(CoreText.Subroutines_LimitCoil, VlxGeometry.CoilColumn))
                : (VlxGeometry.MixedBusColumn, Msg.Format(CoreText.Subroutines_LimitMixedBus, VlxGeometry.MixedBusColumn));
        }

        if (outputs.Count == 0)
        {
            return (VlxGeometry.CoilColumn, Msg.Format(CoreText.Subroutines_LimitCoil, VlxGeometry.CoilColumn));
        }

        var output = outputs[0];
        var opcode = (int)output.Opcode;
        if (VlxGeometry.IsCoilOutput(opcode))
        {
            return (VlxGeometry.CoilColumn, Msg.Format(CoreText.Subroutines_LimitCoil, VlxGeometry.CoilColumn));
        }

        var column = VlxGeometry.RungEnd - output.Width;
        if (VlxGeometry.IsInlineOutput(opcode))
        {
            return (column, Msg.Format(CoreText.Subroutines_LimitInline, VlxGeometry.RungEnd));
        }

        return opcode == (int)VlxOpcode.CallSub
            ? (column, Msg.Format(CoreText.Subroutines_LimitCall, column))
            : (column, Msg.Format(CoreText.Subroutines_LimitBox, column));
    }

    /// <summary>Width of one branch: the elements touch each other, so it is the sum of their widths.</summary>
    public static int MeasureBranch(IReadOnlyList<VlxElementSpec> branch)
    {
        ArgumentNullException.ThrowIfNull(branch);
        return branch.Sum(e => e.Width);
    }

    /// <summary>Width of a series position: an element or the widest branch of a parallel group.</summary>
    public static int WidthOfItem(VlxSeriesItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item switch
        {
            VlxSingleItem single => single.Element.Width,
            VlxParallelSpec parallel => parallel.Branches.Count == 0 ? 0 : parallel.Branches.Max(branch => MeasureBranch(branch)),
            _ => throw new ArgumentOutOfRangeException(nameof(item), item, CoreText.Subroutines_UnknownItem),
        };
    }

    /// <summary>Rung height stored in <c>LdrStrips.Height</c>: the maximum of <see cref="VlxGeometry.StripHeight"/> and the bottom edge of the elements plus a margin.</summary>
    public static int ComputeStripHeight(IEnumerable<PlannedElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);

        // [ALGORITHM AND MATH]
        // Wires 100/101 have no height of their own; only elements count: height = max(14, max(Ys + HeightOf) + margin).
        // A compare in row 4 (height 10) therefore gives 17, while elements of height 7 in row 4 fit in the minimum of 14.
        var real = elements
            .Where(e => e.ElementType != (int)VlxOpcode.WireHorizontal && e.ElementType != (int)VlxOpcode.WireVertical)
            .ToList();
        if (real.Count == 0)
        {
            return VlxGeometry.StripHeight;
        }

        var bottom = real.Max(e => e.Ys + VlxGeometry.HeightOf(e.ElementType));
        return Math.Max(VlxGeometry.StripHeight, bottom + VlxGeometry.StripHeightMargin);
    }

    public static VlxPlan Plan(VlxSubroutineSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        var state = new PlanState(spec.OperandInfo);
        var strips = new List<PlannedStrip>(spec.Rungs.Count + 1);

        foreach (var rung in spec.Rungs)
        {
            strips.Add(PlanRung(state, rung));
        }

        strips.Add(PlanReturn(state));
        return new VlxPlan(spec.Name, strips, state.Operands);
    }

    private static PlannedStrip PlanRung(PlanState state, VlxRungSpec rung)
    {
        if (rung.Outputs.Count == 0)
        {
            throw new InvalidDataException(Msg.Format(CoreText.Subroutines_PlanNoOutput, rung.Comment));
        }

        var fitError = CheckFit(rung.Items, rung.Outputs);
        if (fitError is not null)
        {
            throw new InvalidDataException(Msg.Format(CoreText.Subroutines_PlanFit, rung.Comment, fitError));
        }

        var stripId = state.NextStripId++;
        var sequence = state.NextSequence++;
        var elements = new List<PlannedElement>(rung.Items.Count * 2 + rung.Outputs.Count * 2 + 2);

        var x = 0;
        for (var i = 0; i < rung.Items.Count; i++)
        {
            var end = x + WidthOfItem(rung.Items[i]);
            switch (rung.Items[i])
            {
                case VlxSingleItem single:
                    elements.Add(state.CreateElement(stripId, single.Element, x, VlxGeometry.RungRow));
                    break;
                case VlxParallelSpec parallel:
                    PlanGroup(state, stripId, parallel, x, end, elements);
                    break;
            }

            // [ALGORITHM AND MATH]
            // Series positions touch each other (no wires between them); the next one starts exactly in the end column of the previous one.
            x = end;
        }

        PlanOutputs(state, stripId, rung.Outputs, x, elements);
        return new PlannedStrip(stripId, sequence, rung.Comment, IsReturn: false, elements, ComputeStripHeight(elements));
    }

    // [ALGORITHM AND MATH]
    // An OR group in column s ends in column e = s + widest branch. Branch 0 lies in the main row, branch k is placed below
    // branch k-1 by the height of its elements. A shorter branch is padded with a wire 100 up to the join column. Segments 101
    // connect adjacent rows: in column e with flow 1 (join), and for s > 0 also in column s with flow 2 (branching mid-rung).
    private static void PlanGroup(PlanState state, int stripId, VlxParallelSpec group, int start, int end, List<PlannedElement> elements)
    {
        var rows = new List<int>(group.Branches.Count);
        var row = VlxGeometry.RungRow;
        foreach (var branch in group.Branches)
        {
            rows.Add(row);
            var x = start;
            for (var j = 0; j < branch.Count; j++)
            {
                elements.Add(state.CreateElement(stripId, branch[j], x, row));
                x += branch[j].Width;
            }

            if (x < end)
            {
                elements.Add(state.CreateWire(stripId, x, row, end - x));
            }

            row += branch.Count == 0 ? 0 : branch.Max(element => VlxGeometry.HeightOf((int)element.Opcode));
        }

        for (var k = 1; k < rows.Count; k++)
        {
            elements.Add(state.CreateVertical(stripId, end, rows[k - 1], rows[k] - rows[k - 1], VlxGeometry.FlowJoin));
        }

        if (start > 0)
        {
            for (var k = 1; k < rows.Count; k++)
            {
                elements.Add(state.CreateVertical(stripId, start, rows[k - 1], rows[k] - rows[k - 1], VlxGeometry.FlowBranch));
            }
        }
    }

    // [ALGORITHM AND MATH]
    // Single output: a coil at X 30 and a box block at X = 36 - width are preceded by a wire 100 from the end of the
    // conditions (ce); an inline block sits in column ce with no wire after it. Several outputs: bus in column 30 (coils only)
    // or 22 (mixed); a wire 100 leads from the bus to each output (when the output lies beyond the bus), and segments 101
    // with flow 2 connect consecutive rows in the bus column.
    private static void PlanOutputs(PlanState state, int stripId, IReadOnlyList<VlxElementSpec> outputs, int conditionsEnd, List<PlannedElement> elements)
    {
        if (outputs.Count == 1)
        {
            var single = outputs[0];
            var opcode = (int)single.Opcode;
            if (VlxGeometry.IsInlineOutput(opcode))
            {
                elements.Add(state.CreateElement(stripId, single, conditionsEnd, VlxGeometry.RungRow));
                return;
            }

            var target = VlxGeometry.OutputColumnOf(opcode, single.Width);
            if (conditionsEnd < target)
            {
                elements.Add(state.CreateWire(stripId, conditionsEnd, VlxGeometry.RungRow, target - conditionsEnd));
            }

            elements.Add(state.CreateElement(stripId, single, target, VlxGeometry.RungRow));
            return;
        }

        var bus = outputs.All(o => VlxGeometry.IsCoilOutput((int)o.Opcode)) ? VlxGeometry.CoilColumn : VlxGeometry.MixedBusColumn;
        if (conditionsEnd < bus)
        {
            elements.Add(state.CreateWire(stripId, conditionsEnd, VlxGeometry.RungRow, bus - conditionsEnd));
        }

        var rows = new List<int>(outputs.Count);
        var row = VlxGeometry.RungRow;
        foreach (var output in outputs)
        {
            rows.Add(row);
            var opcode = (int)output.Opcode;
            var target = VlxGeometry.OutputColumnOf(opcode, output.Width);
            if (target > bus)
            {
                elements.Add(state.CreateWire(stripId, bus, row, target - bus));
            }

            elements.Add(state.CreateElement(stripId, output, target, row));
            row += VlxGeometry.HeightOf(opcode);
        }

        for (var k = 1; k < rows.Count; k++)
        {
            elements.Add(state.CreateVertical(stripId, bus, rows[k - 1], rows[k] - rows[k - 1], VlxGeometry.FlowBranch));
        }
    }

    private static PlannedStrip PlanReturn(PlanState state)
    {
        var stripId = state.NextStripId++;
        var sequence = state.NextSequence++;
        var element = new PlannedElement(
            state.NextElementId++, stripId, (int)VlxOpcode.Return, 0, VlxGeometry.ReturnRow, 0, 0, string.Empty, []);
        return new PlannedStrip(stripId, sequence, string.Empty, IsReturn: true, [element]);
    }

    private sealed class PlanState(IReadOnlyDictionary<(int TypeCode, int Address), VlxOperandInfo> info)
    {
        private readonly Dictionary<(int, int), PlannedOperand> _operandIndex = [];
        private readonly Dictionary<decimal, int> _constants = [];

        public int NextStripId { get; set; } = FirstId;

        public int NextSequence { get; set; } = FirstId;

        public int NextElementId { get; set; } = FirstId;

        public List<PlannedOperand> Operands { get; } = [];

        public PlannedElement CreateWire(int stripId, int xs, int ys, int length) =>
            new(NextElementId++, stripId, (int)VlxOpcode.WireHorizontal, xs, ys, length, 0, string.Empty, [], VlxGeometry.FlowHorizontal);

        public PlannedElement CreateVertical(int stripId, int xs, int ys, int length, int flow) =>
            new(NextElementId++, stripId, (int)VlxOpcode.WireVertical, xs, ys, 0, length, string.Empty, [], flow);

        public PlannedElement CreateElement(int stripId, VlxElementSpec spec, int xs, int ys)
        {
            var elementId = NextElementId++;
            var bindings = new List<PlannedBinding>(spec.Bindings.Count);
            foreach (var binding in spec.Bindings)
            {
                var value = binding.Value;
                if (value.IsConstant)
                {
                    bindings.Add(new PlannedBinding(VlxOperandTypes.Constant, ConstantIndex(value.Constant!.Value), binding.InIndex, binding.OutIndex));
                }
                else
                {
                    Register(value.TypeCode, value.Address, spec.MoreParamsText);
                    bindings.Add(new PlannedBinding(value.TypeCode, value.Address, binding.InIndex, binding.OutIndex));
                }
            }

            return new PlannedElement(elementId, stripId, (int)spec.Opcode, xs, ys, 0, 0, spec.MoreParamsText, bindings);
        }

        // [INTENT AND RATIONALE]
        // Constants are deduplicated by value and numbered from 0 in order of first use (operand type 37).
        private int ConstantIndex(decimal value)
        {
            if (_constants.TryGetValue(value, out var existing))
            {
                return existing;
            }

            var index = _constants.Count;
            _constants[value] = index;
            AddOperand(new PlannedOperand(VlxOperandTypes.Constant, index, 2, string.Empty, value));
            return index;
        }

        private void Register(int typeCode, int address, string callName)
        {
            if (_operandIndex.ContainsKey((typeCode, address)))
            {
                return;
            }

            if (typeCode == VlxOperandTypes.SubroutineCall)
            {
                AddOperand(new PlannedOperand(typeCode, address, 6, $"MISSING ({callName})", 0m));
                return;
            }

            var description = string.Empty;
            var preset = 0m;
            if (info.TryGetValue((typeCode, address), out var known))
            {
                description = known.Description;

                // [INTENT AND RATIONALE]
                // The power-up value applies to timers only (type 11).
                preset = typeCode == 11 ? known.PresetValue : 0m;
            }

            AddOperand(new PlannedOperand(typeCode, address, 1, description, preset));
        }

        private void AddOperand(PlannedOperand operand)
        {
            _operandIndex[(operand.TypeCode, operand.Address)] = operand;
            Operands.Add(operand);
        }
    }
}
