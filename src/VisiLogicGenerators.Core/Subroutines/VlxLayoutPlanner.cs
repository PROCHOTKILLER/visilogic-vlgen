namespace VisiLogicGenerators.Core.Subroutines;

/// <summary>Czysta geometria rungów: z zwalidowanego podprogramu buduje plan wierszy tabel <c>expimp_Ldr*</c> bez dostępu do bazy.</summary>
public static class VlxLayoutPlanner
{
    // [ARCHITEKTURA I ADR]
    // Planowanie oddzielone od zapisu Jet: geometria (Xs, Ys, przewody, numeracja) jest deterministyczna i testowalna
    // bez providera OLE DB; VlxDatabaseWriter tylko przenosi gotowy plan do kopii szablonu .vlx.
    private const int FirstId = 1;

    /// <summary>Kolumna końca ostatniej pozycji szeregowej (<c>ce</c>); elementy stykają się, więc to suma szerokości pozycji (grupa OR zajmuje szerokość najszerszej gałęzi).</summary>
    public static int MeasureRungEnd(IReadOnlyList<VlxSeriesItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return items.Sum(item => WidthOfItem(item));
    }

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Limit zajętości zależy od rodzaju wyjść: cewka X 30 (ce <= 30), blok pudełkowy w X = 36 - szerokość (store/inc/dec 23,
    // CALL 24), blok inline kończy się najdalej w kolumnie 36 (ce + szerokość <= 36), a kilka wyjść z blokiem używa szyny X 22.
    // Kilka wyjść wyłącznie cewkowych ma szynę w kolumnie cewki (30).

    /// <summary>Sprawdza, czy warunki rungu mieszczą się przed wyjściami; zwraca komunikat po polsku albo <see langword="null"/>, gdy układ jest poprawny.</summary>
    public static string? CheckFit(IReadOnlyList<VlxSeriesItem> items, IReadOnlyList<VlxElementSpec> outputs)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(outputs);

        if (outputs.Count > 1 && outputs.Any(o => o.Opcode == VlxOpcode.Linearize))
        {
            return "linearyzacja może być tylko jedynym wyjściem rungu";
        }

        var end = MeasureRungEnd(items);
        var (limit, description) = DescribeLimit(outputs);
        if (end > limit)
        {
            return $"warunki zajmują {end} kolumn, limit {limit} ({description})";
        }

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Grupa OR kończąca się dokładnie w kolumnie szyny wyjść: odcinek złączenia (flow 1) i odcinek rozgałęzienia wyjść (flow 2)
        // leżałyby w tej samej kolumnie i nachodziły na siebie.
        if (outputs.Count > 1 && end == limit && items.Count > 0 && items[^1] is VlxParallelSpec)
        {
            return $"grupa OR kończy się w kolumnie {end}, w której leży szyna wyjść ({description}); odcinki złączenia i rozgałęzienia nachodzą na siebie. "
                + "Skróć warunki o jedną pozycję albo rozdziel wyjścia na osobne szczeble";
        }

        return null;
    }

    private static (int Limit, string Description) DescribeLimit(IReadOnlyList<VlxElementSpec> outputs)
    {
        if (outputs.Count > 1)
        {
            return outputs.All(o => VlxGeometry.IsCoilOutput((int)o.Opcode))
                ? (VlxGeometry.CoilColumn, $"cewka X {VlxGeometry.CoilColumn}")
                : (VlxGeometry.MixedBusColumn, $"szyna mieszana X {VlxGeometry.MixedBusColumn}");
        }

        if (outputs.Count == 0)
        {
            return (VlxGeometry.CoilColumn, $"cewka X {VlxGeometry.CoilColumn}");
        }

        var output = outputs[0];
        var opcode = (int)output.Opcode;
        if (VlxGeometry.IsCoilOutput(opcode))
        {
            return (VlxGeometry.CoilColumn, $"cewka X {VlxGeometry.CoilColumn}");
        }

        var column = VlxGeometry.RungEnd - output.Width;
        if (VlxGeometry.IsInlineOutput(opcode))
        {
            return (column, $"blok inline do X {VlxGeometry.RungEnd}");
        }

        return opcode == (int)VlxOpcode.CallSub
            ? (column, $"CALL w X {column}")
            : (column, $"blok w X {column}");
    }

    /// <summary>Szerokość jednej gałęzi: elementy stykają się, więc to suma ich szerokości.</summary>
    public static int MeasureBranch(IReadOnlyList<VlxElementSpec> branch)
    {
        ArgumentNullException.ThrowIfNull(branch);
        return branch.Sum(e => e.Width);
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

    /// <summary>Wysokość rungu zapisywana w <c>LdrStrips.Height</c>: maksimum z <see cref="VlxGeometry.StripHeight"/> i dolnego brzegu elementów + zapas.</summary>
    public static int ComputeStripHeight(IEnumerable<PlannedElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);

        // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
        // Linie 100/101 nie mają własnej wysokości; liczą się tylko elementy: wysokość = max(14, max(Ys + HeightOf) + zapas).
        // Porównanie w rzędzie 4 (wysokość 10) daje więc 17, a elementy o wysokości 7 w rzędzie 4 mieszczą się w minimum 14.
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
            throw new InvalidDataException($"Rung '{rung.Comment}': brak elementu wyjściowego.");
        }

        var fitError = CheckFit(rung.Items, rung.Outputs);
        if (fitError is not null)
        {
            throw new InvalidDataException($"Rung '{rung.Comment}': {fitError}.");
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
            // Pozycje szeregowe stykają się (bez przewodów między nimi); kolejna zaczyna się dokładnie w kolumnie końca poprzedniej.
            x = end;
        }

        PlanOutputs(state, stripId, rung.Outputs, x, elements);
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
    // Jedno wyjście: cewkowe w X 30 i pudełkowe w X = 36 - szerokość poprzedza linia 100 od końca warunków (ce), a blok inline
    // stoi w kolumnie ce i nie ma linii za sobą. Kilka wyjść: szyna w kolumnie 30 (same cewki) albo 22 (mieszane); od szyny
    // do każdego wyjścia prowadzi linia 100 (gdy wyjście leży za szyną), a odcinki 101 flow 2 łączą kolejne rzędy w kolumnie szyny.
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
