namespace VisiLogicGenerators.Core.Subroutines;

/// <summary>Czysta geometria rungów: z zwalidowanego podprogramu buduje plan wierszy tabel <c>expimp_Ldr*</c> bez dostępu do bazy.</summary>
public static class VlxLayoutPlanner
{
    // [ARCHITEKTURA I ADR]
    // Planowanie oddzielone od zapisu Jet: geometria (Xs, Ys, przewody, numeracja) jest deterministyczna i testowalna
    // bez providera OLE DB; VlxDatabaseWriter tylko przenosi gotowy plan do kopii szablonu .vlx.
    private const int FirstId = 1;
    private const int MaxRungEnd = VlxGeometry.CoilColumn - VlxGeometry.WireGap;

    /// <summary>Kolumna końca ostatniej pozycji szeregowej (przed przewodem do cewki); grupa OR zajmuje szerokość najszerszej gałęzi.</summary>
    public static int MeasureRungEnd(IReadOnlyList<VlxSeriesItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
        {
            return 0;
        }

        return items.Sum(item => WidthOfItem(item)) + (items.Count - 1) * VlxGeometry.WireGap;
    }

    public static bool FitsInRung(IReadOnlyList<VlxSeriesItem> items) => MeasureRungEnd(items) <= MaxRungEnd;

    /// <summary>Szerokość jednej gałęzi: elementy rozdzielone przewodami o długości <see cref="VlxGeometry.WireGap"/>.</summary>
    public static int MeasureBranch(IReadOnlyList<VlxElementSpec> branch)
    {
        ArgumentNullException.ThrowIfNull(branch);
        return branch.Count == 0 ? 0 : branch.Sum(e => e.Width) + (branch.Count - 1) * VlxGeometry.WireGap;
    }

    /// <summary>Szerokość pozycji szeregowej: element albo najszersza gałąź grupy równoległej.</summary>
    public static int WidthOfItem(VlxSeriesItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item switch
        {
            VlxSingleItem single => single.Element.Width,
            VlxParallelSpec parallel => parallel.Branches.Count == 0 ? 0 : parallel.Branches.Max(branch => MeasureBranch(branch)),
            _ => throw new ArgumentOutOfRangeException(nameof(item), item, "Nieznany rodzaj pozycji rungu."),
        };
    }

    /// <summary>Wysokość rungu zapisywana w <c>LdrStrips.Height</c>: rung jednorzędowy zachowuje <see cref="VlxGeometry.StripHeight"/>, wielorzędowy dolny brzeg + zapas.</summary>
    public static int ComputeStripHeight(IEnumerable<PlannedElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);

        // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
        // Linie 100/101 nie mają własnej wysokości; liczą się tylko elementy. Rung bez drugiego rzędu daje dokładnie
        // dotychczasowe 14, więc szeregowe rungi mają niezmienną geometrię względem beta.9.
        var real = elements
            .Where(e => e.ElementType != (int)VlxOpcode.WireHorizontal && e.ElementType != (int)VlxOpcode.WireVertical)
            .ToList();
        if (real.Count == 0 || real.All(e => e.Ys <= VlxGeometry.RungRow))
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
        if (!FitsInRung(rung.Items))
        {
            throw new InvalidDataException(
                $"Rung '{rung.Comment}': elementy zajmują {MeasureRungEnd(rung.Items)} kolumn, dostępne {MaxRungEnd} (cewka w kolumnie {VlxGeometry.CoilColumn}).");
        }

        if (rung.Outputs.Count == 0)
        {
            throw new InvalidDataException($"Rung '{rung.Comment}': brak elementu wyjściowego.");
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

            // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
            // Między pozycjami przewód o stałej długości (WireGap); po ostatniej pozycji przewód sięga do kolumny cewki.
            // Za grupą OR rząd główny zaczyna nowy przewód dokładnie w kolumnie złączenia (podział linii w punkcie styku).
            var wireLength = i < rung.Items.Count - 1 ? VlxGeometry.WireGap : VlxGeometry.CoilColumn - end;
            elements.Add(state.CreateWire(stripId, end, VlxGeometry.RungRow, wireLength));
            x = end + VlxGeometry.WireGap;
        }

        if (rung.Items.Count == 0)
        {
            elements.Add(state.CreateWire(stripId, 0, VlxGeometry.RungRow, VlxGeometry.CoilColumn));
        }

        PlanOutputs(state, stripId, rung.Outputs, elements);
        return new PlannedStrip(stripId, sequence, rung.Comment, IsReturn: false, elements, ComputeStripHeight(elements));
    }

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Grupa OR w kolumnie s kończy się w kolumnie e = s + najszersza gałąź. Gałąź 0 leży w rzędzie głównym, gałąź k o wysokość
    // elementów gałęzi k-1 niżej. Krótsza gałąź jest dopełniana linią 100 do kolumny złączenia. Odcinki 101 łączą sąsiednie rzędy:
    // w kolumnie e z flow 1 (złączenie), a przy s > 0 także w kolumnie s z flow 2 (rozgałęzienie w środku szczebla).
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
                if (j < branch.Count - 1)
                {
                    elements.Add(state.CreateWire(stripId, x, row, VlxGeometry.WireGap));
                    x += VlxGeometry.WireGap;
                }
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

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Wyjście 0 leży w rzędzie głównym w kolumnie cewki, kolejne o wysokość poprzedniego niżej; odcinki 101 w kolumnie cewki
    // mają flow 2 (rozgałęzienie). Stos wyjść jest niezależny od stosu gałęzi OR (rozłączne kolumny).
    private static void PlanOutputs(PlanState state, int stripId, IReadOnlyList<VlxElementSpec> outputs, List<PlannedElement> elements)
    {
        var rows = new List<int>(outputs.Count);
        var row = VlxGeometry.RungRow;
        foreach (var output in outputs)
        {
            rows.Add(row);
            elements.Add(state.CreateElement(stripId, output, VlxGeometry.CoilColumn, row));
            row += VlxGeometry.HeightOf((int)output.Opcode);
        }

        for (var k = 1; k < rows.Count; k++)
        {
            elements.Add(state.CreateVertical(stripId, VlxGeometry.CoilColumn, rows[k - 1], rows[k] - rows[k - 1], VlxGeometry.FlowBranch));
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

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Stałe są deduplikowane po wartości i numerowane od 0 w kolejności pierwszego użycia (typ operandu 37).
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

                // [INTENCJA I POWÓD DZIAŁANIA]
                // Wartość początkowa dotyczy wyłącznie timerów (typ 11).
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
