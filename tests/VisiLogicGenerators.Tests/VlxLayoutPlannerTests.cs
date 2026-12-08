using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Tests;

/// <summary>Geometria grup OR (<c>parallel</c>) i wyjść równoległych (<c>outputs</c>) oraz regresja rungu szeregowego.</summary>
public sealed class VlxLayoutPlannerTests
{
    private const int No = (int)VlxOpcode.ContactNo;
    private const int Wire = (int)VlxOpcode.WireHorizontal;
    private const int Vertical = (int)VlxOpcode.WireVertical;
    private const int Coil = (int)VlxOpcode.CoilDirect;
    private const int Set = (int)VlxOpcode.CoilSet;
    private const int Lt = (int)VlxOpcode.CompareLt;

    private static PlannedStrip PlanFirstRung(string rungJson)
    {
        var json = $$$"""{"name":"X","rungs":[{{{rungJson}}}]}""";
        return VlxLayoutPlanner.Plan(SubroutineDefinition.Parse(json).Resolve()).Strips[0];
    }

    private static (int Type, int Xs, int Ys, int Dx, int Dy, int Flow)[] Shape(PlannedStrip strip) =>
        strip.Elements.Select(e => (e.ElementType, e.Xs, e.Ys, e.Dx, e.Dy, e.Flow)).ToArray();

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
                (Wire, 6, 4, 68, 0, VlxGeometry.FlowHorizontal),
                (Coil, 74, 4, 0, 0, 0),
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
        // Gałąź 1: 6 + 4 + 6 = 16 kolumn, gałąź 2: 6; dopełnienie od kolumny 6 do 16 (długość 10) w rzędzie 11.
        Assert.Equal(
            new[]
            {
                (No, 0, 4, 0, 0, 0),
                (Wire, 6, 4, 4, 0, VlxGeometry.FlowHorizontal),
                (No, 10, 4, 0, 0, 0),
                (No, 0, 11, 0, 0, 0),
                (Wire, 6, 11, 10, 0, VlxGeometry.FlowHorizontal),
                (Vertical, 16, 4, 0, 7, VlxGeometry.FlowJoin),
                (Wire, 16, 4, 58, 0, VlxGeometry.FlowHorizontal),
                (Coil, 74, 4, 0, 0, 0),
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
                (Wire, 13, 4, 61, 0, VlxGeometry.FlowHorizontal),
                (Coil, 74, 4, 0, 0, 0),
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
                (Wire, 6, 4, 4, 0, VlxGeometry.FlowHorizontal),
                (No, 10, 4, 0, 0, 0),
                (No, 10, 11, 0, 0, 0),
                (Vertical, 16, 4, 0, 7, VlxGeometry.FlowJoin),
                (Vertical, 10, 4, 0, 7, VlxGeometry.FlowBranch),
                (Wire, 16, 4, 58, 0, VlxGeometry.FlowHorizontal),
                (Coil, 74, 4, 0, 0, 0),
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
                (Wire, 6, 4, 68, 0, VlxGeometry.FlowHorizontal),
                (Coil, 74, 4, 0, 0, 0),
                (Set, 74, 11, 0, 0, 0),
                (Vertical, 74, 4, 0, 7, VlxGeometry.FlowBranch),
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
            new[] { (74, 4, 7), (74, 11, 7) },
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
            new[] { (6, VlxGeometry.FlowJoin), (74, VlxGeometry.FlowBranch) },
            strip.Elements.Where(e => e.ElementType == Vertical).Select(e => (e.Xs, e.Flow)).ToArray());
        Assert.Equal(21, strip.Height);
    }

    [Fact]
    public void Plan_SeriesRung_KeepsLayoutOfPreviousVersion()
    {
        var strip = PlanFirstRung("""
            {"elements":[{"type":"contact","operand":"MB 1"},{"type":"compare","kind":"gt","left":"MI 1","right":"3"}],
             "output":{"type":"coil","operand":"MB 2"}}
            """);

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Rung szeregowy z jednym wyjściem daje identyczne ID, kolejność, współrzędne i długości jak beta.9,
        // wysokość 14, a linie poziome dostają flow 3 (jak w K9), pozostałe elementy flow 0.
        Assert.Equal(
            new[]
            {
                (No, 0, 4, 0, 0, 0),
                (Wire, 6, 4, 4, 0, VlxGeometry.FlowHorizontal),
                ((int)VlxOpcode.CompareGt, 10, 4, 0, 0, 0),
                (Wire, 23, 4, 51, 0, VlxGeometry.FlowHorizontal),
                (Coil, 74, 4, 0, 0, 0),
            },
            Shape(strip));
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, strip.Elements.Select(e => e.ElementId).ToArray());
        Assert.Equal(VlxGeometry.StripHeight, strip.Height);
    }

    [Fact]
    public void ComputeStripHeight_SingleRowIs14AndMultiRowIsBottomPlusMargin()
    {
        PlannedElement At(int type, int ys) => new(1, 1, type, 0, ys, 0, 0, string.Empty, []);

        Assert.Equal(14, VlxLayoutPlanner.ComputeStripHeight([At(No, 4)]));
        Assert.Equal(14, VlxLayoutPlanner.ComputeStripHeight([]));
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
