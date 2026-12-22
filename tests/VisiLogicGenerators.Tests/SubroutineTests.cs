using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Tests;

public sealed class SubroutineTests
{
    private static VlxSubroutineSpec ResolveExample() =>
        SubroutineDefinition.Load(ExampleFiles.Path("subroutine.json")).Resolve();

    private static VlxPlan PlanJson(string json) => VlxLayoutPlanner.Plan(SubroutineDefinition.Parse(json).Resolve());

    private static (int Type, int Xs, int Ys, int Dx)[] Shape(PlannedStrip strip) =>
        strip.Elements.Select(e => (e.ElementType, e.Xs, e.Ys, e.Dx)).ToArray();

    [Fact]
    public void ExampleFile_LoadsAndResolvesWithoutErrors()
    {
        var spec = ResolveExample();

        Assert.Equal("Pompa1Sterowanie", spec.Name);
        Assert.Equal(3, spec.Rungs.Count);
        Assert.Equal(6, spec.OperandInfo.Count);
        Assert.Equal(50m, spec.OperandInfo[(VlxOperandTypesCode("T"), 1)].PresetValue);
        Assert.Equal("Pompa 1 zadanie", spec.OperandInfo[(VlxOperandTypesCode("MB"), 20)].Description);
    }

    private static int VlxOperandTypesCode(string type)
    {
        Assert.True(VlxOperandTypes.TryGetCode(type, out var code));
        return code;
    }

    [Fact]
    public void Resolve_CollectsErrorsFromManyPlacesAtOnce()
    {
        const string json = """
            {"rungs":[
              {"elements":[{"type":"contact","operand":"MB 9000"},{"type":"hologram"}],
               "output":{"type":"coil","operand":"MB 1"}},
              {"output":{"type":"contact","operand":"MB 1"}}
            ]}
            """;

        var ex = Assert.Throws<DefinitionException>(() => SubroutineDefinition.Parse(json).Resolve());

        Assert.Equal(4, ex.Errors.Count);
        Assert.Contains("the subroutine name is missing", ex.Message, StringComparison.Ordinal);
        Assert.Contains("rung 1, element 1", ex.Message, StringComparison.Ordinal);
        Assert.Contains("rung 1, element 2", ex.Message, StringComparison.Ordinal);
        Assert.Contains("unknown element type 'hologram'", ex.Message, StringComparison.Ordinal);
        Assert.Contains("rung 2, output", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"elements":[{"type":"linearize","input":"MI 1","destination":"MI 2","x1":5,"y1":0,"x2":5,"y2":1}],"output":{"type":"coil","operand":"MB 1"}}""", "x1 and x2 must differ")]
    [InlineData("""{"elements":[],"output":{"type":"timer","operand":"MB 1"}}""", "a timer requires an operand of type T")]
    [InlineData("""{"elements":[],"output":{"type":"coil","operand":"5"}}""", "constant '5' is not allowed")]
    [InlineData("""{"elements":[{"type":"contact","operand":"MI 1"}],"output":{"type":"coil","operand":"MB 1"}}""", "does not fit this element position")]
    [InlineData("""{"elements":[{"type":"compare","kind":"xx","left":"MI 1","right":"2"}],"output":{"type":"coil","operand":"MB 1"}}""", "invalid 'kind'")]
    [InlineData("""{"elements":[{"type":"call"}],"output":{"type":"coil","operand":"MB 1"}}""", "requires the 'name' field")]
    [InlineData("""{"elements":[{"type":"store","source":"MI 1","destination":"5"}],"output":{"type":"coil","operand":"MB 1"}}""", "is not allowed in this position")]
    [InlineData("""{"elements":[{"type":"contact","operand":"MB 1"}]}""", "the rung has no output")]
    public void Resolve_RejectsInvalidElements(string rungJson, string expectedFragment)
    {
        var json = $$$"""{"name":"X","rungs":[{{{rungJson}}}]}""";

        var ex = Assert.Throws<DefinitionException>(() => SubroutineDefinition.Parse(json).Resolve());

        Assert.Contains(expectedFragment, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Resolve_RejectsEmptyProgram()
    {
        var ex = Assert.Throws<DefinitionException>(() => SubroutineDefinition.Parse("""{"name":"Pusty","rungs":[]}""").Resolve());

        Assert.Contains("no rungs", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Resolve_RejectsTooLongNameAndComment()
    {
        var longName = new string('N', SubroutineDefinition.MaxNameLength + 1);
        var longComment = new string('K', SubroutineDefinition.MaxCommentLength + 1);
        var json = $$$"""{"name":"{{{longName}}}","rungs":[{"comment":"{{{longComment}}}","output":{"type":"coil","operand":"MB 1"}}]}""";

        var ex = Assert.Throws<DefinitionException>(() => SubroutineDefinition.Parse(json).Resolve());

        Assert.Contains("is too long", ex.Message, StringComparison.Ordinal);
        Assert.Contains("comment longer than", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Resolve_RejectsElementsThatDoNotFitBeforeCoil()
    {
        const string block = """{"type":"compare","kind":"eq","left":"MI 1","right":"2"}""";
        var json = $$$"""{"name":"X","rungs":[{"elements":[{{{block}}},{{{block}}},{{{block}}},{{{block}}},{{{block}}}],"output":{"type":"coil","operand":"MB 1"}}]}""";

        var ex = Assert.Throws<DefinitionException>(() => SubroutineDefinition.Parse(json).Resolve());

        Assert.Contains("do not fit before the output", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Resolve_ReportsOperandListErrors()
    {
        const string json = """
            {"name":"X","operands":[
              {"address":"MB 1","preset":5},
              {"address":"T 1","preset":-3},
              {"address":"MB 2","description":"a"},
              {"address":"MB 2","description":"b"}
            ],"rungs":[{"output":{"type":"coil","operand":"MB 1"}}]}
            """;

        var ex = Assert.Throws<DefinitionException>(() => SubroutineDefinition.Parse(json).Resolve());

        Assert.Contains("applies only to timers", ex.Message, StringComparison.Ordinal);
        Assert.Contains("invalid 'preset'", ex.Message, StringComparison.Ordinal);
        Assert.Contains("specified more than once", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_RejectsUnknownJsonFields()
    {
        Assert.Throws<InvalidDataException>(() => SubroutineDefinition.Parse("""{"name":"X","bogus":1}"""));
    }

    [Theory]
    [InlineData(VlxOpcode.ContactNo, 6)]
    [InlineData(VlxOpcode.ContactFalling, 6)]
    [InlineData(VlxOpcode.CoilDirect, 6)]
    [InlineData(VlxOpcode.CoilToggle, 6)]
    [InlineData(VlxOpcode.CompareLt, 13)]
    [InlineData(VlxOpcode.CompareNe, 13)]
    [InlineData(VlxOpcode.MathSub, 13)]
    [InlineData(VlxOpcode.MathMod, 13)]
    [InlineData(VlxOpcode.CallSub, 12)]
    [InlineData(VlxOpcode.Store, 13)]
    [InlineData(VlxOpcode.Inc, 13)]
    [InlineData(VlxOpcode.Dec, 13)]
    [InlineData(VlxOpcode.Linearize, 17)]
    public void Geometry_WidthOfMatchesElementClass(VlxOpcode opcode, int width)
    {
        Assert.Equal(width, VlxGeometry.WidthOf((int)opcode));
        Assert.True(VlxGeometry.IsKnownOpcode((int)opcode));
    }

    [Theory]
    [InlineData(VlxOpcode.WireHorizontal)]
    [InlineData(VlxOpcode.WireVertical)]
    [InlineData(VlxOpcode.Return)]
    public void Geometry_WireAndReturnHaveNoFixedWidth(VlxOpcode opcode)
    {
        Assert.Null(VlxGeometry.WidthOf((int)opcode));
    }

    [Fact]
    public void Geometry_RejectsUnknownOpcode()
    {
        Assert.False(VlxGeometry.IsKnownOpcode(9999));
        Assert.Null(VlxGeometry.WidthOf(9999));
    }

    [Fact]
    public void Plan_PlacesExampleElementsOnGrid()
    {
        var plan = VlxLayoutPlanner.Plan(ResolveExample());

        Assert.Equal("Pompa1Sterowanie", plan.FunctionName);
        Assert.Equal(4, plan.Strips.Count);

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Rung 1: dwa styki stykają się bez przewodu (0 i 6), a po ostatnim styku przewód sięga do kolumny cewki 30.
        Assert.Equal(
            new[]
            {
                ((int)VlxOpcode.ContactNo, 0, 4, 0),
                ((int)VlxOpcode.ContactNc, 6, 4, 0),
                ((int)VlxOpcode.WireHorizontal, 12, 4, 18),
                ((int)VlxOpcode.CoilDirect, 30, 4, 0),
            },
            Shape(plan.Strips[0]));

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Rung 2: blok porównania (szerokość 13).
        Assert.Equal(
            new[]
            {
                ((int)VlxOpcode.CompareLt, 0, 4, 0),
                ((int)VlxOpcode.WireHorizontal, 13, 4, 17),
                ((int)VlxOpcode.CoilDirect, 30, 4, 0),
            },
            Shape(plan.Strips[1]));

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Rung 3: timer jest zapisywany jako element wyjściowy w kolumnie cewki.
        Assert.Equal(
            new[]
            {
                ((int)VlxOpcode.ContactNo, 0, 4, 0),
                ((int)VlxOpcode.WireHorizontal, 6, 4, 24),
                ((int)VlxOpcode.CoilDirect, 30, 4, 0),
            },
            Shape(plan.Strips[2]));
    }

    [Fact]
    public void Plan_LastStripIsTheOnlyReturnStrip()
    {
        var plan = VlxLayoutPlanner.Plan(ResolveExample());

        var returns = plan.Strips.Where(s => s.IsReturn).ToList();
        var last = plan.Strips[^1];

        Assert.Single(returns);
        Assert.Same(last, returns[0]);
        Assert.Equal(string.Empty, last.Comment);

        var element = Assert.Single(last.Elements);
        Assert.Equal((int)VlxOpcode.Return, element.ElementType);
        Assert.Equal(VlxGeometry.ReturnRow, element.Ys);
        Assert.Equal(0, element.Xs);
        Assert.Empty(element.Bindings);
    }

    [Fact]
    public void Plan_AssignsUniqueIdsAndConsecutiveSequence()
    {
        var plan = VlxLayoutPlanner.Plan(ResolveExample());

        var elementIds = plan.Strips.SelectMany(s => s.Elements).Select(e => e.ElementId).ToList();
        var stripIds = plan.Strips.Select(s => s.StripId).ToList();

        Assert.Equal(elementIds.Count, elementIds.Distinct().Count());
        Assert.Equal(stripIds.Count, stripIds.Distinct().Count());
        Assert.Equal(Enumerable.Range(1, plan.Strips.Count).ToArray(), plan.Strips.Select(s => s.SequenceNumber).ToArray());
        Assert.All(plan.Strips, strip => Assert.All(strip.Elements, e => Assert.Equal(strip.StripId, e.StripId)));
        Assert.All(plan.Strips.Where(s => !s.IsReturn).SelectMany(s => s.Elements), e => Assert.Equal(VlxGeometry.RungRow, e.Ys));
    }

    [Fact]
    public void Plan_BindsOperandsWithInAndOutIndexes()
    {
        var plan = VlxLayoutPlanner.Plan(ResolveExample());
        var mb = VlxOperandTypesCode("MB");
        var mi = VlxOperandTypesCode("MI");
        var timer = VlxOperandTypesCode("T");

        var contact = plan.Strips[0].Elements[0];
        Assert.Equal(new PlannedBinding(mb, 20, 1, 0), Assert.Single(contact.Bindings));

        var coil = plan.Strips[0].Elements[^1];
        Assert.Equal(new PlannedBinding(mb, 22, 0, 1), Assert.Single(coil.Bindings));

        var compare = plan.Strips[1].Elements[0];
        Assert.Equal(2, compare.Bindings.Count);
        Assert.Equal(new PlannedBinding(mi, 10, 1, 0), compare.Bindings[0]);
        Assert.Equal(VlxOperandTypes.Constant, compare.Bindings[1].TypeCode);
        Assert.Equal(2, compare.Bindings[1].InIndex);

        var timerElement = plan.Strips[2].Elements[^1];
        Assert.Equal(new PlannedBinding(timer, 1, 0, 1), Assert.Single(timerElement.Bindings));
    }

    [Fact]
    public void Plan_RegistersOperandsOnceWithDescriptionsAndPreset()
    {
        var plan = VlxLayoutPlanner.Plan(ResolveExample());

        // [INTENCJA I POWÓD DZIAŁANIA]
        // MB 20, MB 21, MB 22, MI 10, stała 10, MB 23, T 1 (MB 22 użyty dwukrotnie, ale zarejestrowany raz).
        Assert.Equal(7, plan.Operands.Count);
        Assert.Equal(plan.Operands.Count, plan.Operands.Select(o => (o.TypeCode, o.Address)).Distinct().Count());

        var timer = plan.Operands.Single(o => o.TypeCode == VlxOperandTypesCode("T"));
        Assert.Equal(1, timer.Address);
        Assert.Equal(50m, timer.PowerUp);
        Assert.Equal("Opoznienie zalaczenia pompy 1", timer.Description);

        var constant = plan.Operands.Single(o => o.TypeCode == VlxOperandTypes.Constant);
        Assert.Equal(0, constant.Address);
        Assert.Equal(10m, constant.PowerUp);
        Assert.Equal(2, constant.AddressingType);

        var coil = plan.Operands.Single(o => o.TypeCode == VlxOperandTypesCode("MB") && o.Address == 22);
        Assert.Equal("Pompa 1 praca", coil.Description);
    }

    [Fact]
    public void Plan_HandlesMathLinearizeAndSubroutineCall()
    {
        const string json = """
            {"name":"M","rungs":[
              {"elements":[{"type":"math","kind":"add","left":"MI 1","right":5,"destination":"MI 2"}],
               "output":{"type":"coil","operand":"MB 2"}},
              {"elements":[{"type":"linearize","input":"MI 1","destination":"MI 3","x1":0,"y1":0,"x2":100,"y2":1000}],
               "output":{"type":"coil","operand":"MB 3"}},
              {"elements":[{"type":"call","name":"Podprog"}],
               "output":{"type":"coil","kind":"set","operand":"MB 1"}}]}
            """;

        var plan = PlanJson(json);
        var elements = plan.Strips.SelectMany(s => s.Elements).ToList();

        var math = elements.Single(e => e.ElementType == (int)VlxOpcode.MathAdd);
        Assert.Equal(new[] { (1, 0), (2, 0), (0, 1) }, math.Bindings.Select(b => (b.InIndex, b.OutIndex)).ToArray());

        var linearize = elements.Single(e => e.ElementType == (int)VlxOpcode.Linearize);
        Assert.Equal(new[] { (5, 0), (1, 0), (2, 0), (3, 0), (4, 0), (0, 1) }, linearize.Bindings.Select(b => (b.InIndex, b.OutIndex)).ToArray());
        Assert.Equal(linearize.Bindings[1].Address, linearize.Bindings[2].Address);

        var call = elements.Single(e => e.ElementType == (int)VlxOpcode.CallSub);
        Assert.Equal("Podprog", call.MoreParamsText);
        Assert.Equal(new PlannedBinding(VlxOperandTypes.SubroutineCall, VlxOperandTypes.SubroutineCallAddress, 0, 1), Assert.Single(call.Bindings));

        var callOperand = plan.Operands.Single(o => o.TypeCode == VlxOperandTypes.SubroutineCall);
        Assert.Equal(6, callOperand.AddressingType);
        Assert.Equal("MISSING (Podprog)", callOperand.Description);

        Assert.Contains(elements, e => e.ElementType == (int)VlxOpcode.CoilSet && e.Xs == VlxGeometry.CoilColumn);
    }

    [Fact]
    public void Plan_EmptyProgramContainsOnlyReturnStrip()
    {
        var spec = new VlxSubroutineSpec("Pusty", [], new Dictionary<(int TypeCode, int Address), VlxOperandInfo>());

        var plan = VlxLayoutPlanner.Plan(spec);

        var strip = Assert.Single(plan.Strips);
        Assert.True(strip.IsReturn);
        Assert.Equal(1, strip.SequenceNumber);
        Assert.Equal((int)VlxOpcode.Return, Assert.Single(strip.Elements).ElementType);
        Assert.Empty(plan.Operands);
    }

    [Fact]
    public void Plan_RungWithoutElementsGetsFullWireToCoil()
    {
        var plan = PlanJson("""{"name":"X","rungs":[{"output":{"type":"coil","operand":"MB 1"}}]}""");

        Assert.Equal(
            new[]
            {
                ((int)VlxOpcode.WireHorizontal, 0, 4, VlxGeometry.CoilColumn),
                ((int)VlxOpcode.CoilDirect, VlxGeometry.CoilColumn, 4, 0),
            },
            Shape(plan.Strips[0]));
    }

    [Fact]
    public void Plan_RejectsRungWiderThanAvailableSpace()
    {
        VlxElementSpec wide = new(VlxOpcode.Store, VlxGeometry.BlockWidth, []);
        VlxElementSpec coil = new(VlxOpcode.CoilDirect, VlxGeometry.CoilWidth, []);
        var spec = new VlxSubroutineSpec(
            "Za szeroki",
            [new VlxRungSpec("Zbyt wiele elementów", [wide, wide, wide, wide, wide], coil)],
            new Dictionary<(int TypeCode, int Address), VlxOperandInfo>());

        var message = VlxLayoutPlanner.CheckFit(spec.Rungs[0].Items, spec.Rungs[0].Outputs);
        Assert.NotNull(message);
        Assert.Contains("the conditions occupy 65 columns, limit 30", message, StringComparison.Ordinal);
        Assert.DoesNotContain("74", message, StringComparison.Ordinal);
        var ex = Assert.Throws<InvalidDataException>(() => VlxLayoutPlanner.Plan(spec));
        Assert.DoesNotContain("74", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MeasureRungEnd_SumsWidthsWithoutGaps()
    {
        VlxElementSpec contact = new(VlxOpcode.ContactNo, VlxGeometry.ContactWidth, []);
        VlxElementSpec block = new(VlxOpcode.Store, VlxGeometry.BlockWidth, []);

        Assert.Equal(0, VlxLayoutPlanner.MeasureRungEnd([]));
        Assert.Equal(6, VlxLayoutPlanner.MeasureRungEnd([contact]));
        Assert.Equal(6 + 13, VlxLayoutPlanner.MeasureRungEnd([contact, block]));
    }

    [Fact]
    public void MeasureRungEnd_ParallelGroupTakesWidthOfWidestBranch()
    {
        VlxElementSpec contact = new(VlxOpcode.ContactNo, VlxGeometry.ContactWidth, []);
        VlxElementSpec block = new(VlxOpcode.CompareLt, VlxGeometry.BlockWidth, []);
        var group = new VlxParallelSpec([[contact, contact], [block]]);

        // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
        // Gałąź 1: 6 + 6 = 12 (elementy stykają się), gałąź 2: 13; grupa zajmuje 13, a z poprzedzającym stykiem 6 + 13.
        Assert.Equal(13, VlxLayoutPlanner.WidthOfItem(group));
        Assert.Equal(6 + 13, VlxLayoutPlanner.MeasureRungEnd([contact, group]));
    }

    [Fact]
    public void Resolve_BuildsParallelGroupAndMultipleOutputs()
    {
        const string json = """
            {"name":"X","rungs":[{"comment":"OR","elements":[
              {"type":"parallel","branches":[
                {"elements":[{"type":"contact","operand":"MB 1"}]},
                {"elements":[{"type":"contact","kind":"nc","operand":"MB 2"},{"type":"compare","kind":"gt","left":"MI 1","right":"5"}]}]},
              {"type":"contact","operand":"MB 3"}],
              "outputs":[{"type":"coil","operand":"MB 10"},{"type":"coil","kind":"set","operand":"MB 11"}]}]}
            """;

        var spec = SubroutineDefinition.Parse(json).Resolve();

        var rung = Assert.Single(spec.Rungs);
        Assert.Equal(2, rung.Items.Count);
        var group = Assert.IsType<VlxParallelSpec>(rung.Items[0]);
        Assert.Equal(2, group.Branches.Count);
        Assert.Single(group.Branches[0]);
        Assert.Equal(2, group.Branches[1].Count);
        Assert.IsType<VlxSingleItem>(rung.Items[1]);
        Assert.Equal(2, rung.Outputs.Count);
        Assert.Equal(VlxOpcode.CoilSet, rung.Outputs[1].Opcode);
    }

    [Fact]
    public void Resolve_SingleItemOutputsIsEquivalentToOutput()
    {
        var withOutputs = SubroutineDefinition.Parse(
            """{"name":"X","rungs":[{"outputs":[{"type":"coil","operand":"MB 1"}]}]}""").Resolve();
        var withOutput = SubroutineDefinition.Parse(
            """{"name":"X","rungs":[{"output":{"type":"coil","operand":"MB 1"}}]}""").Resolve();

        Assert.Equal(
            VlxLayoutPlanner.Plan(withOutput).Strips[0].Elements.Select(e => (e.ElementType, e.Xs, e.Ys, e.Dx, e.Dy, e.Flow)).ToArray(),
            VlxLayoutPlanner.Plan(withOutputs).Strips[0].Elements.Select(e => (e.ElementType, e.Xs, e.Ys, e.Dx, e.Dy, e.Flow)).ToArray());
    }

    [Theory]
    [InlineData("""{"elements":[{"type":"parallel","branches":[{"elements":[{"type":"contact","operand":"MB 1"}]}]}],"output":{"type":"coil","operand":"MB 2"}}""", "requires at least 2 branches")]
    [InlineData("""{"elements":[{"type":"parallel"}],"output":{"type":"coil","operand":"MB 2"}}""", "requires at least 2 branches")]
    [InlineData("""{"elements":[{"type":"parallel","branches":[{"elements":[{"type":"contact","operand":"MB 1"}]},{"elements":[]}]}],"output":{"type":"coil","operand":"MB 2"}}""", "empty branch")]
    [InlineData("""{"elements":[{"type":"parallel","branches":[{"elements":[{"type":"contact","operand":"MB 1"}]},{"elements":[{"type":"coil","operand":"MB 3"}]}]}],"output":{"type":"coil","operand":"MB 2"}}""", "only 'contact' and 'compare' elements are allowed in a branch")]
    [InlineData("""{"elements":[{"type":"parallel","branches":[{"elements":[{"type":"contact","operand":"MB 1"}]},{"elements":[{"type":"parallel","branches":[]}]}]}],"output":{"type":"coil","operand":"MB 2"}}""", "nested branches are not supported")]
    [InlineData("""{"elements":[],"output":{"type":"coil","operand":"MB 2"},"outputs":[{"type":"coil","operand":"MB 3"}]}""", "specify exactly one of the fields 'output' and 'outputs'")]
    [InlineData("""{"elements":[],"outputs":[]}""", "the rung has no output")]
    [InlineData("""{"elements":[],"outputs":[{"type":"contact","operand":"MB 3"},{"type":"coil","operand":"MB 4"}]}""", "disallowed type 'contact'")]
    [InlineData("""{"elements":[],"outputs":[{"type":"linearize","input":"MI 1","destination":"MI 2","x1":0,"y1":0,"x2":1,"y2":1},{"type":"coil","operand":"MB 4"}]}""", "linearize only as the sole output")]
    public void Resolve_RejectsInvalidParallelAndOutputs(string rungJson, string expectedFragment)
    {
        var json = $$$"""{"name":"X","rungs":[{{{rungJson}}}]}""";

        var ex = Assert.Throws<DefinitionException>(() => SubroutineDefinition.Parse(json).Resolve());

        Assert.Contains(expectedFragment, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Resolve_RejectsParallelGroupThatDoesNotFitBeforeCoil()
    {
        const string wide = """{"type":"compare","kind":"eq","left":"MI 1","right":"2"}""";
        var json = $$$"""
            {"name":"X","rungs":[{"elements":[
              {{{wide}}},{{{wide}}},{{{wide}}},
              {"type":"parallel","branches":[
                {"elements":[{{{wide}}},{{{wide}}}]},
                {"elements":[{"type":"contact","operand":"MB 1"}]}]}],
              "output":{"type":"coil","operand":"MB 2"}}]}
            """;

        var ex = Assert.Throws<DefinitionException>(() => SubroutineDefinition.Parse(json).Resolve());

        Assert.Contains("do not fit before the output", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Resolve_ReportsLocationOfElementInsideBranch()
    {
        const string json = """
            {"name":"X","rungs":[{"elements":[
              {"type":"parallel","branches":[
                {"elements":[{"type":"contact","operand":"MB 1"}]},
                {"elements":[{"type":"contact","operand":"MB 9000"}]}]}],
              "output":{"type":"coil","operand":"MB 2"}}]}
            """;

        var ex = Assert.Throws<DefinitionException>(() => SubroutineDefinition.Parse(json).Resolve());

        Assert.Contains("rung 1, element 1, branch 2, element 1", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ParallelExampleFile_ResolvesPlansAndVerifiesWithoutWarnings()
    {
        var spec = SubroutineDefinition.Load(ExampleFiles.Path("subroutine-parallel.json")).Resolve();
        var plan = VlxLayoutPlanner.Plan(spec);

        Assert.Equal("Pompa2Sterowanie", spec.Name);
        Assert.Equal(4, plan.Strips.Count);
        Assert.Contains(plan.Strips.SelectMany(s => s.Elements), e => e.ElementType == (int)VlxOpcode.WireVertical);

        // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
        // Rung 1 (OR dwóch styków): dolny rząd 11, wysokość 7, zapas 3 => 21. Rung 2 (dwie cewki): 11 + 7 + 3 = 21.
        // Rung 3 (OR porównania z dwoma stykami): rząd 14 + 7 + 3 = 24.
        Assert.Equal(new[] { 21, 21, 24, VlxGeometry.StripHeight }, plan.Strips.Select(s => s.Height).ToArray());
    }
}
