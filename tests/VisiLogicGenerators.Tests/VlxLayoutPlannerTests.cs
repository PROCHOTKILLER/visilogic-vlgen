using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Tests;

/// <summary>Natywna geometria rungów: szereg bez przewodów, grupy OR, wyjścia równoległe, limity kolumn i wysokość rungu.</summary>
public sealed class VlxLayoutPlannerTests
{
    private const int No = (int)VlxOpcode.ContactNo;
    private const int Wire = (int)VlxOpcode.WireHorizontal;
    private const int Vertical = (int)VlxOpcode.WireVertical;
    private const int Coil = (int)VlxOpcode.CoilDirect;
    private const int Set = (int)VlxOpcode.CoilSet;
    private const int Lt = (int)VlxOpcode.CompareLt;
    private const int Store = (int)VlxOpcode.Store;
    private const int Inc = (int)VlxOpcode.Inc;
    private const int Dec = (int)VlxOpcode.Dec;
    private const int Call = (int)VlxOpcode.CallSub;
    private const int MathAdd = (int)VlxOpcode.MathAdd;
    private const int Linearize = (int)VlxOpcode.Linearize;

    private const string ContactJson = """{"type":"contact","operand":"MB 1"}""";

    private static PlannedStrip PlanFirstRung(string rungJson)
    {
        var json = $$$"""{"name":"X","rungs":[{{{rungJson}}}]}""";
        return VlxLayoutPlanner.Plan(SubroutineDefinition.Parse(json).Resolve()).Strips[0];
    }

    private static (int Type, int Xs, int Ys, int Dx, int Dy, int Flow)[] Shape(PlannedStrip strip) =>
        strip.Elements.Select(e => (e.ElementType, e.Xs, e.Ys, e.Dx, e.Dy, e.Flow)).ToArray();

    private static VlxElementSpec Spec(VlxOpcode opcode, int width) => new(opcode, width, []);

    [Fact]
    public void Plan_OrOfTwoContactsOnRail_StacksBranchesAndJoinsInEndColumn()
    {
        var strip = PlanFirstRung("""
            {"elements":[{"type":"parallel","branches":[
               {"elements":[{"type":"contact","operand":"MB 1"}]},
               {"elements":[{"type":"contact","operand":"MB 2"}]}]}],
             "output":{"type":"coil","operand":"MB 3"}}
            """);

        Assert.Equal(
            new[]
            {
                (No, 0, 4, 0, 0, 0),
                (No, 0, 11, 0, 0, 0),
                (Vertical, 6, 4, 0, 7, VlxGeometry.FlowJoin),
                (Wire, 6, 4, 24, 0, VlxGeometry.FlowHorizontal),
                (Coil, 30, 4, 0, 0, 0),
            },
            Shape(strip));
        Assert.Equal(21, strip.Height);
    }

    [Fact]
    public void Plan_OrOfThreeContacts_UsesRowsFourElevenEighteen()
    {
        var strip = PlanFirstRung("""
            {"elements":[{"type":"parallel","branches":[
               {"elements":[{"type":"contact","operand":"MB 1"}]},
               {"elements":[{"type":"contact","operand":"MB 2"}]},
               {"elements":[{"type":"contact","operand":"MB 3"}]}]}],
             "output":{"type":"coil","operand":"MB 4"}}
            """);

        Assert.Equal(new[] { 4, 11, 18 }, strip.Elements.Where(e => e.ElementType == No).Select(e => e.Ys).ToArray());
        Assert.Equal(
            new[] { (6, 4, 7), (6, 11, 7) },
            strip.Elements.Where(e => e.ElementType == Vertical).Select(e => (e.Xs, e.Ys, e.Dy)).ToArray());
        Assert.All(strip.Elements.Where(e => e.ElementType == Vertical), e => Assert.Equal(VlxGeometry.FlowJoin, e.Flow));
        Assert.Equal(28, strip.Height);
    }

    [Fact]
    public void Plan_ShorterBranchIsPaddedWithWireToJunctionColumn()
    {
        var strip = PlanFirstRung("""
            {"elements":[{"type":"parallel","branches":[
               {"elements":[{"type":"contact","operand":"MB 1"},{"type":"contact","operand":"MB 2"}]},
               {"elements":[{"type":"contact","operand":"MB 3"}]}]}],
             "output":{"type":"coil","operand":"MB 4"}}
            """);

        // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
        // Gałąź 1: 6 + 6 = 12 kolumn (elementy stykają się), gałąź 2: 6; dopełnienie od kolumny 6 do 12 (długość 6) w rzędzie 11.
        Assert.Equal(
            new[]
            {
                (No, 0, 4, 0, 0, 0),
                (No, 6, 4, 0, 0, 0),
                (No, 0, 11, 0, 0, 0),
                (Wire, 6, 11, 6, 0, VlxGeometry.FlowHorizontal),
                (Vertical, 12, 4, 0, 7, VlxGeometry.FlowJoin),
                (Wire, 12, 4, 18, 0, VlxGeometry.FlowHorizontal),
                (Coil, 30, 4, 0, 0, 0),
            },
            Shape(strip));
    }

    [Fact]
    public void Plan_OrWithCompare_UsesTenRowSpacingBelowBlock()
    {
        var strip = PlanFirstRung("""
            {"elements":[{"type":"parallel","branches":[
               {"elements":[{"type":"compare","kind":"lt","left":"MI 1","right":"5"}]},
               {"elements":[{"type":"contact","operand":"MB 1"}]}]}],
             "output":{"type":"coil","operand":"MB 2"}}
            """);

        Assert.Equal(
            new[]
            {
                (Lt, 0, 4, 0, 0, 0),
                (No, 0, 14, 0, 0, 0),
                (Wire, 6, 14, 7, 0, VlxGeometry.FlowHorizontal),
                (Vertical, 13, 4, 0, 10, VlxGeometry.FlowJoin),
                (Wire, 13, 4, 17, 0, VlxGeometry.FlowHorizontal),
                (Coil, 30, 4, 0, 0, 0),
            },
            Shape(strip));
        Assert.Equal(24, strip.Height);
    }

    [Fact]
    public void Plan_OrInTheMiddle_AddsBranchLineInStartColumn()
    {
        var strip = PlanFirstRung("""
            {"elements":[
               {"type":"contact","operand":"MB 1"},
               {"type":"parallel","branches":[
                 {"elements":[{"type":"contact","operand":"MB 2"}]},
                 {"elements":[{"type":"contact","operand":"MB 3"}]}]}],
             "output":{"type":"coil","operand":"MB 4"}}
            """);

        Assert.Equal(
            new[]
            {
                (No, 0, 4, 0, 0, 0),
                (No, 6, 4, 0, 0, 0),
                (No, 6, 11, 0, 0, 0),
                (Vertical, 12, 4, 0, 7, VlxGeometry.FlowJoin),
                (Vertical, 6, 4, 0, 7, VlxGeometry.FlowBranch),
                (Wire, 12, 4, 18, 0, VlxGeometry.FlowHorizontal),
                (Coil, 30, 4, 0, 0, 0),
            },
            Shape(strip));
    }

    [Fact]
    public void Plan_TwoOutputs_StacksCoilsWithBranchLineInCoilColumn()
    {
        var strip = PlanFirstRung("""
            {"elements":[{"type":"contact","operand":"MB 1"}],
             "outputs":[{"type":"coil","operand":"MB 2"},{"type":"coil","kind":"set","operand":"MB 3"}]}
            """);

        Assert.Equal(
            new[]
            {
                (No, 0, 4, 0, 0, 0),
                (Wire, 6, 4, 24, 0, VlxGeometry.FlowHorizontal),
                (Coil, 30, 4, 0, 0, 0),
                (Set, 30, 11, 0, 0, 0),
                (Vertical, 30, 4, 0, 7, VlxGeometry.FlowBranch),
            },
            Shape(strip));
        Assert.Equal(21, strip.Height);
    }

    [Fact]
    public void Plan_ThreeOutputs_ProducesTwoBranchSegments()
    {
        var strip = PlanFirstRung("""
            {"elements":[{"type":"contact","operand":"MB 1"}],
             "outputs":[{"type":"coil","operand":"MB 2"},{"type":"coil","operand":"MB 3"},{"type":"coil","operand":"MB 4"}]}
            """);

        Assert.Equal(new[] { 4, 11, 18 }, strip.Elements.Where(e => e.ElementType == Coil).Select(e => e.Ys).ToArray());
        Assert.Equal(
            new[] { (30, 4, 7), (30, 11, 7) },
            strip.Elements.Where(e => e.ElementType == Vertical).Select(e => (e.Xs, e.Ys, e.Dy)).ToArray());
        Assert.Equal(28, strip.Height);
    }

    [Fact]
    public void Plan_OrAndTwoOutputsInOneRung_UseIndependentColumns()
    {
        var strip = PlanFirstRung("""
            {"elements":[{"type":"parallel","branches":[
               {"elements":[{"type":"contact","operand":"MB 1"}]},
               {"elements":[{"type":"contact","operand":"MB 2"}]}]}],
             "outputs":[{"type":"coil","operand":"MB 3"},{"type":"coil","operand":"MB 4"}]}
            """);

        Assert.Equal(
            new[] { (6, VlxGeometry.FlowJoin), (30, VlxGeometry.FlowBranch) },
            strip.Elements.Where(e => e.ElementType == Vertical).Select(e => (e.Xs, e.Flow)).ToArray());
        Assert.Equal(21, strip.Height);
    }

    [Fact]
    public void Plan_SeriesRung_TouchingElementsHaveNoWireBetweenThem()
    {
        var strip = PlanFirstRung("""
            {"elements":[{"type":"contact","operand":"MB 1"},{"type":"compare","kind":"gt","left":"MI 1","right":"3"}],
             "output":{"type":"coil","operand":"MB 2"}}
            """);

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Elementy stykają się (styk 0..6, porównanie 6..19), jedyny przewód prowadzi od końca warunków (19) do cewki w kolumnie 30.
        // Porównanie w rzędzie 4 ma wysokość 10, więc rung ma wysokość 17, a nie minimalne 14.
        Assert.Equal(
            new[]
            {
                (No, 0, 4, 0, 0, 0),
                ((int)VlxOpcode.CompareGt, 6, 4, 0, 0, 0),
                (Wire, 19, 4, 11, 0, VlxGeometry.FlowHorizontal),
                (Coil, 30, 4, 0, 0, 0),
            },
            Shape(strip));
        Assert.Equal(new[] { 1, 2, 3, 4 }, strip.Elements.Select(e => e.ElementId).ToArray());
        Assert.Equal(17, strip.Height);
    }

    [Fact]
    public void Plan_CoilExactlyAtConditionsEnd_HasNoWire()
    {
        // 5 styków = 30 kolumn: cewka dotyka ostatniego styku, więc linia 100 nie powstaje.
        var elements = string.Join(",", Enumerable.Repeat(ContactJson, 5));
        var strip = PlanFirstRung("""{"elements":[""" + elements + """],"output":{"type":"coil","operand":"MB 2"}}""");

        Assert.DoesNotContain(strip.Elements, e => e.ElementType == Wire);
        Assert.Equal(30, strip.Elements[^1].Xs);
        Assert.Equal(14, strip.Height);
    }

    [Fact]
    public void Plan_SingleBoxOutputs_AreRightAlignedToColumn36()
    {
        const string store = """{"type":"store","source":"MI 1","destination":"MI 2"}""";
        const string inc = """{"type":"inc","operand":"MI 1"}""";
        const string dec = """{"type":"dec","operand":"MI 1"}""";
        const string call = """{"type":"call","name":"Podprog"}""";

        (string Json, int Type, int X, int WireLength)[] cases =
        [
            (store, Store, 23, 17),
            (inc, Inc, 23, 17),
            (dec, Dec, 23, 17),
            (call, Call, 24, 18),
        ];

        foreach (var (json, type, x, wireLength) in cases)
        {
            var strip = PlanFirstRung("""{"elements":[""" + ContactJson + """],"outputs":[""" + json + """]}""");

            Assert.Equal(
                new[]
                {
                    (No, 0, 4, 0, 0, 0),
                    (Wire, 6, 4, wireLength, 0, VlxGeometry.FlowHorizontal),
                    (type, x, 4, 0, 0, 0),
                },
                Shape(strip));
            Assert.Equal(14, strip.Height);
        }
    }

    [Fact]
    public void Plan_TimerOutput_SitsInCoilColumn()
    {
        var strip = PlanFirstRung("""
            {"elements":[{"type":"contact","operand":"MB 1"}],
             "output":{"type":"timer","operand":"T 1"}}
            """);

        Assert.Equal(new[] { (No, 0), (Wire, 6), (strip.Elements[^1].ElementType, 30) }, strip.Elements.Select(e => (e.ElementType, e.Xs)).ToArray());
        Assert.Equal(24, strip.Elements[1].Dx);
    }

    [Fact]
    public void Plan_InlineMathOutput_StandsRightAfterConditionsWithoutWire()
    {
        var strip = PlanFirstRung("""
            {"elements":[{"type":"contact","operand":"MB 1"}],
             "outputs":[{"type":"math","kind":"add","left":"MI 1","right":5,"destination":"MI 2"}]}
            """);

        Assert.Equal(
            new[]
            {
                (No, 0, 4, 0, 0, 0),
                (MathAdd, 6, 4, 0, 0, 0),
            },
            Shape(strip));

        // Math ma wysokość 14, więc w rzędzie 4 rung ma 4 + 14 + 3 = 21.
        Assert.Equal(21, strip.Height);
    }

    [Fact]
    public void Plan_InlineLinearizeOutput_StandsRightAfterConditionsWithoutWire()
    {
        var strip = PlanFirstRung("""
            {"elements":[{"type":"contact","operand":"MB 1"}],
             "outputs":[{"type":"linearize","input":"MI 1","destination":"MI 2","x1":0,"y1":0,"x2":100,"y2":1000}]}
            """);

        Assert.Equal(
            new[]
            {
                (No, 0, 4, 0, 0, 0),
                (Linearize, 6, 4, 0, 0, 0),
            },
            Shape(strip));
        Assert.Equal(21, strip.Height);
    }

    [Fact]
    public void Plan_InlineOutputWithoutConditions_StartsInColumnZero()
    {
        var strip = PlanFirstRung("""
            {"outputs":[{"type":"math","kind":"add","left":"MI 1","right":5,"destination":"MI 2"}]}
            """);

        Assert.Equal(new[] { (MathAdd, 0, 4, 0, 0, 0) }, Shape(strip));
    }

    [Fact]
    public void Plan_MixedBus_PlacesCoilStoreAndMathRowsOnColumn22()
    {
        var strip = PlanFirstRung("""
            {"elements":[{"type":"contact","operand":"MB 1"}],
             "outputs":[
               {"type":"coil","operand":"MB 2"},
               {"type":"store","source":"MI 1","destination":"MI 2"},
               {"type":"math","kind":"add","left":"MI 1","right":5,"destination":"MI 3"}]}
            """);

        // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
        // Szyna w kolumnie 22; od niej linia 100 do wyjścia (cewka X 30: długość 8, store/math X 23: długość 1).
        // Rzędy: cewka 4, store 11 (cewka ma wysokość 7), math 18 (store ma wysokość 7); math w ostatnim rzędzie: 18 + 14 + 3 = 35.
        Assert.Equal(
            new[]
            {
                (No, 0, 4, 0, 0, 0),
                (Wire, 6, 4, 16, 0, VlxGeometry.FlowHorizontal),
                (Wire, 22, 4, 8, 0, VlxGeometry.FlowHorizontal),
                (Coil, 30, 4, 0, 0, 0),
                (Wire, 22, 11, 1, 0, VlxGeometry.FlowHorizontal),
                (Store, 23, 11, 0, 0, 0),
                (Wire, 22, 18, 1, 0, VlxGeometry.FlowHorizontal),
                (MathAdd, 23, 18, 0, 0, 0),
                (Vertical, 22, 4, 0, 7, VlxGeometry.FlowBranch),
                (Vertical, 22, 11, 0, 7, VlxGeometry.FlowBranch),
            },
            Shape(strip));
        Assert.Equal(35, strip.Height);
    }

    [Fact]
    public void Plan_MixedBus_LeavesFourteenRowsAfterMath()
    {
        var strip = PlanFirstRung("""
            {"elements":[{"type":"contact","operand":"MB 1"}],
             "outputs":[
               {"type":"math","kind":"add","left":"MI 1","right":5,"destination":"MI 3"},
               {"type":"coil","operand":"MB 2"}]}
            """);

        Assert.Equal(
            new[]
            {
                (No, 0, 4, 0, 0, 0),
                (Wire, 6, 4, 16, 0, VlxGeometry.FlowHorizontal),
                (Wire, 22, 4, 1, 0, VlxGeometry.FlowHorizontal),
                (MathAdd, 23, 4, 0, 0, 0),
                (Wire, 22, 18, 8, 0, VlxGeometry.FlowHorizontal),
                (Coil, 30, 18, 0, 0, 0),
                (Vertical, 22, 4, 0, 14, VlxGeometry.FlowBranch),
            },
            Shape(strip));
        Assert.Equal(18 + 7 + 3, strip.Height);
    }

    [Fact]
    public void Plan_MixedBusWithCall_UsesColumn24ForCall()
    {
        var strip = PlanFirstRung("""
            {"elements":[{"type":"contact","operand":"MB 1"}],
             "outputs":[{"type":"call","name":"Podprog"},{"type":"inc","operand":"MI 1"}]}
            """);

        Assert.Equal(
            new[]
            {
                (No, 0, 4, 0, 0, 0),
                (Wire, 6, 4, 16, 0, VlxGeometry.FlowHorizontal),
                (Wire, 22, 4, 2, 0, VlxGeometry.FlowHorizontal),
                (Call, 24, 4, 0, 0, 0),
                (Wire, 22, 11, 1, 0, VlxGeometry.FlowHorizontal),
                (Inc, 23, 11, 0, 0, 0),
                (Vertical, 22, 4, 0, 7, VlxGeometry.FlowBranch),
            },
            Shape(strip));
    }

    [Fact]
    public void Plan_OrEndingInBusColumnWithManyOutputs_IsRejectedWithHint()
    {
        // Gałąź z 5 stykami kończy grupę OR dokładnie w kolumnie 30, w której leży szyna dwóch cewek.
        var branch = string.Join(",", Enumerable.Repeat(ContactJson, 5));
        var rung = """{"elements":[{"type":"parallel","branches":[{"elements":[""" + branch + """]},{"elements":[""" + ContactJson
            + """]}]}],"outputs":[{"type":"coil","operand":"MB 3"},{"type":"coil","operand":"MB 4"}]}""";

        var ex = Assert.Throws<DefinitionException>(() => PlanFirstRung(rung));

        Assert.Contains("do not fit before the output", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Shorten the conditions by one item", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Plan_OrEndingInColumnOfSingleCoil_IsAccepted()
    {
        var branch = string.Join(",", Enumerable.Repeat(ContactJson, 5));
        var rung = """{"elements":[{"type":"parallel","branches":[{"elements":[""" + branch + """]},{"elements":[""" + ContactJson
            + """]}]}],"output":{"type":"coil","operand":"MB 3"}}""";

        var strip = PlanFirstRung(rung);

        Assert.Equal(30, strip.Elements[^1].Xs);
    }

    [Fact]
    public void CheckFit_OrEndingInMixedBusColumn22_ReturnsCollisionHint()
    {
        var wide = Spec(VlxOpcode.ContactNo, 22);
        var contact = Spec(VlxOpcode.ContactNo, VlxGeometry.ContactWidth);
        var group = new VlxParallelSpec([[wide], [contact]]);
        var outputs = new[] { Spec(VlxOpcode.CoilDirect, 6), Spec(VlxOpcode.Store, VlxGeometry.BlockWidth) };

        var message = VlxLayoutPlanner.CheckFit([group], outputs);

        Assert.NotNull(message);
        Assert.Contains("mixed bus X 22", message, StringComparison.Ordinal);
        Assert.Contains("Shorten the conditions by one item", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(VlxOpcode.CoilDirect, 6, 30, true, "coil X 30")]
    [InlineData(VlxOpcode.CoilDirect, 6, 31, false, "coil X 30")]
    [InlineData(VlxOpcode.Store, 13, 23, true, "block at X 23")]
    [InlineData(VlxOpcode.Store, 13, 24, false, "block at X 23")]
    [InlineData(VlxOpcode.Inc, 13, 23, true, "block at X 23")]
    [InlineData(VlxOpcode.Dec, 13, 24, false, "block at X 23")]
    [InlineData(VlxOpcode.CallSub, 12, 24, true, "CALL at X 24")]
    [InlineData(VlxOpcode.CallSub, 12, 25, false, "CALL at X 24")]
    [InlineData(VlxOpcode.MathAdd, 13, 23, true, "inline block up to X 36")]
    [InlineData(VlxOpcode.MathAdd, 13, 24, false, "inline block up to X 36")]
    [InlineData(VlxOpcode.Linearize, 17, 19, true, "inline block up to X 36")]
    [InlineData(VlxOpcode.Linearize, 17, 20, false, "inline block up to X 36")]
    public void CheckFit_SingleOutputLimits(VlxOpcode opcode, int width, int conditionsEnd, bool fits, string description)
    {
        var items = new VlxSeriesItem[] { Spec(VlxOpcode.ContactNo, conditionsEnd) };

        var message = VlxLayoutPlanner.CheckFit(items, [Spec(opcode, width)]);

        if (fits)
        {
            Assert.Null(message);
        }
        else
        {
            Assert.NotNull(message);
            Assert.Contains($"the conditions occupy {conditionsEnd} columns", message, StringComparison.Ordinal);
            Assert.Contains(description, message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(22, true)]
    [InlineData(23, false)]
    public void CheckFit_MixedOutputsUseBusColumn22(int conditionsEnd, bool fits)
    {
        var items = new VlxSeriesItem[] { Spec(VlxOpcode.ContactNo, conditionsEnd) };
        var outputs = new[] { Spec(VlxOpcode.CoilDirect, 6), Spec(VlxOpcode.Store, VlxGeometry.BlockWidth) };

        var message = VlxLayoutPlanner.CheckFit(items, outputs);

        Assert.Equal(fits, message is null);
        if (!fits)
        {
            Assert.Contains("mixed bus X 22", message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public void CheckFit_OnlyCoilsUseBusColumn30(int conditionsEnd, bool fits)
    {
        var items = new VlxSeriesItem[] { Spec(VlxOpcode.ContactNo, conditionsEnd) };
        var outputs = new[] { Spec(VlxOpcode.CoilDirect, 6), Spec(VlxOpcode.CoilSet, 6) };

        Assert.Equal(fits, VlxLayoutPlanner.CheckFit(items, outputs) is null);
    }

    [Fact]
    public void CheckFit_Messages_NeverMentionOldCoilColumn()
    {
        var items = new VlxSeriesItem[] { Spec(VlxOpcode.ContactNo, 60) };

        var message = VlxLayoutPlanner.CheckFit(items, [Spec(VlxOpcode.CoilDirect, 6)]);

        Assert.NotNull(message);
        Assert.DoesNotContain("74", message, StringComparison.Ordinal);
    }

    [Fact]
    public void ComputeStripHeight_UsesMaxOfMinimumAndBottomPlusMargin()
    {
        PlannedElement At(int type, int ys) => new(1, 1, type, 0, ys, 0, 0, string.Empty, []);

        Assert.Equal(14, VlxLayoutPlanner.ComputeStripHeight([At(No, 4)]));
        Assert.Equal(14, VlxLayoutPlanner.ComputeStripHeight([]));
        Assert.Equal(17, VlxLayoutPlanner.ComputeStripHeight([At(Lt, 4)]));
        Assert.Equal(21, VlxLayoutPlanner.ComputeStripHeight([At(MathAdd, 4)]));
        Assert.Equal(11 + 7 + 3, VlxLayoutPlanner.ComputeStripHeight([At(No, 4), At(No, 11)]));
        Assert.Equal(14 + 7 + 3, VlxLayoutPlanner.ComputeStripHeight([At(Lt, 4), At(No, 14)]));
        Assert.Equal(14, VlxLayoutPlanner.ComputeStripHeight([At(No, 4), At(Vertical, 11)]));
    }

    [Fact]
    public void Plan_AssignsUniqueElementIdsAcrossGroupsAndOutputs()
    {
        var strip = PlanFirstRung("""
            {"elements":[{"type":"parallel","branches":[
               {"elements":[{"type":"contact","operand":"MB 1"}]},
               {"elements":[{"type":"contact","operand":"MB 2"},{"type":"contact","operand":"MB 5"}]}]}],
             "outputs":[{"type":"coil","operand":"MB 3"},{"type":"coil","operand":"MB 4"}]}
            """);

        var ids = strip.Elements.Select(e => e.ElementId).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(strip.Elements, e => Assert.Equal(strip.StripId, e.StripId));
    }
}
