using VisiLogicGenerators.Core.Diff;
using VisiLogicGenerators.Core.Graph;
using VisiLogicGenerators.Core.Inspection;
using static VisiLogicGenerators.Tests.GraphFixture;

namespace VisiLogicGenerators.Tests;

public sealed class ImpactAnalyzerTests
{
    private const int Mb = OperandTypeCodes.Mb;
    private const int Mi = OperandTypeCodes.Mi;
    private const int I = OperandTypeCodes.Input;
    private const int O = OperandTypeCodes.Output;

    private static ProjectReading Reading(GraphFixture project) =>
        new(new InspectionReport("p.vlp", "vlp", null, null, null, null, null, null, null), project.Snapshot(), []);

    private static DiffLadder Ladder(int[]? added = null, int[]? removed = null, int[]? changed = null, int[]? commented = null) =>
        new(
            [],
            [],
            [
                new DiffLadderSubroutine(
                    "Main",
                    [.. (added ?? []).Select(id => new DiffRungRef(id, id, null, null))],
                    [.. (removed ?? []).Select(id => new DiffRungRef(id, id, null, null))],
                    [.. (changed ?? []).Select(id => new DiffRungChange(id, id, id, null, null, [], []))],
                    [.. (commented ?? []).Select(id => new DiffRungComment(id, id, "a", "b"))],
                    []),
            ],
            []);

    private static ImpactResult Analyze(
        GraphFixture before, GraphFixture after, DiffLadder ladder, DiffDisplays? displays = null, int depth = 2) =>
        ImpactAnalyzer.Analyze(
            Reading(before), Reading(after), new ProjectDiffReport("base.vlp", "new.vlp", null, ladder, displays, null), depth);

    private static void Assign(GraphFixture project, int type, int address) =>
        project.HwOperands.Add(new HwOperandRow(type, address) { ElementId = 1 });

    private static void AssertFinding(ImpactResult result, string code, int type, int address)
    {
        Assert.Contains(result.Report.Conflicts, c => c.Code == code && c.Operand == OperandFormat.Format(type, address));
        Assert.Single(result.Issues, i => i.Code == code);
    }

    private static void AssertNoFinding(ImpactResult result, string code)
    {
        Assert.DoesNotContain(result.Report.Conflicts, c => c.Code == code);
        Assert.DoesNotContain(result.Issues, i => i.Code == code);
    }

    [Fact]
    public void ChangedRungWritingOutput_IsHighRisk()
    {
        var before = new GraphFixture().Logic(10, (Mb, 1), (O, 0));
        var after = new GraphFixture().Logic(10, (Mb, 2), (O, 0));
        Assign(before, O, 0);
        Assign(after, O, 0);

        var result = Analyze(before, after, Ladder(changed: [10]));

        AssertFinding(result, ImpactIssueCodes.OutputWrittenByChange, O, 0);
        AssertNoFinding(result, ImpactIssueCodes.NewOutputWriter);
        AssertNoFinding(result, ImpactIssueCodes.UnassignedIo);
        Assert.Equal(ImpactRisk.High, result.Report.Risk);
        var output = Assert.Single(result.Report.Outputs);
        Assert.Equal(0, output.Distance);
        Assert.Empty(output.Via);
    }

    [Fact]
    public void IndirectOutput_IsReportedWithPath_AndLimitedByDepth()
    {
        var before = new GraphFixture().Logic(10, (Mb, 1), (Mb, 5)).Logic(11, (Mb, 5), (O, 0));
        var after = new GraphFixture().Logic(10, (Mb, 2), (Mb, 5)).Logic(11, (Mb, 5), (O, 0));

        var result = Analyze(before, after, Ladder(changed: [10]));
        var shallow = Analyze(before, after, Ladder(changed: [10]), depth: 0);

        AssertFinding(result, ImpactIssueCodes.OutputReachedIndirectly, O, 0);
        AssertNoFinding(result, ImpactIssueCodes.OutputWrittenByChange);
        var output = Assert.Single(result.Report.Outputs);
        Assert.Equal(1, output.Distance);
        Assert.Equal(new[] { "rung:11" }, output.Via);
        Assert.Equal(ImpactRisk.Medium, result.Report.Risk);
        Assert.Empty(shallow.Report.Outputs);
        Assert.Equal(1, shallow.Report.OutputsBeyondDepth);
        Assert.Equal(ImpactRisk.Medium, shallow.Report.Risk);
        AssertNoFinding(shallow, ImpactIssueCodes.OutputReachedIndirectly);
    }

    [Fact]
    public void ChangedCallCondition_ReachesOutputsOfTheSubroutine()
    {
        static GraphFixture Project(int condition) => Calling(new GraphFixture().Rung(10).Element(10, GraphFixture.Contact, In(Mb, condition)));

        var result = Analyze(Project(1), Project(2), Ladder(changed: [10]));

        AssertFinding(result, ImpactIssueCodes.OutputReachedIndirectly, O, 0);
        var output = Assert.Single(result.Report.Outputs);
        Assert.Equal(1, output.Distance);
        Assert.Equal(new[] { "subroutine:2", "rung:20" }, output.Via);
        Assert.Equal(ImpactRisk.Medium, result.Report.Risk);
    }

    [Fact]
    public void ChangedValueInCallCondition_ReachesOutputsOfTheSubroutine()
    {
        static GraphFixture Project(int read) =>
            Calling(new GraphFixture().Logic(9, (Mb, read), (Mb, 5)).Rung(10).Element(10, GraphFixture.Contact, In(Mb, 5)));

        var result = Analyze(Project(1), Project(2), Ladder(changed: [9]));

        var output = Assert.Single(result.Report.Outputs);
        Assert.Equal(2, output.Distance);
        Assert.Equal(new[] { "rung:10", "subroutine:2", "rung:20" }, output.Via);
    }

    // Rung 10 of the main routine calls subroutine 2, whose rung 20 writes O 0 from an unrelated operand.
    private static GraphFixture Calling(GraphFixture project)
    {
        project.Functions.Add(new LadderFunctionRow(2, "Pump", 0));
        return project
            .Element(10, 601, In(OperandTypeCodes.SubroutineCall, 2))
            .Logic(20, (Mb, 40), (O, 0), funcId: 2);
    }

    [Fact]
    public void NewSecondDirectCoil_IsConflict_ExistingPairIsNot()
    {
        var one = new GraphFixture().Logic(10, (Mb, 1), (Mb, 7));
        var two = new GraphFixture().Logic(10, (Mb, 1), (Mb, 7)).Logic(11, (Mb, 2), (Mb, 7));

        var added = Analyze(one, two, Ladder(added: [11]));
        var existing = Analyze(two, two, Ladder(changed: [11]));

        AssertFinding(added, ImpactIssueCodes.CoilConflict, Mb, 7);
        Assert.Equal(ImpactRisk.High, added.Report.Risk);
        AssertNoFinding(existing, ImpactIssueCodes.CoilConflict);
    }

    [Fact]
    public void RungStartingToWriteOutput_IsNewOutputWriter()
    {
        var before = new GraphFixture().Logic(10, (Mb, 1), (Mb, 5));
        var after = new GraphFixture().Logic(10, (Mb, 1), (O, 0));

        var result = Analyze(before, after, Ladder(changed: [10]));

        AssertFinding(result, ImpactIssueCodes.NewOutputWriter, O, 0);
        Assert.Equal(ImpactRisk.High, result.Report.Risk);
    }

    [Fact]
    public void RemovedWriter_IsProducerLost()
    {
        var before = new GraphFixture().Logic(10, (Mb, 1), (Mb, 3)).Logic(11, (Mb, 3), (Mb, 4));
        var after = new GraphFixture().Logic(11, (Mb, 3), (Mb, 4));

        var result = Analyze(before, after, Ladder(removed: [10]));

        AssertFinding(result, ImpactIssueCodes.ProducerLost, Mb, 3);
        AssertNoFinding(result, ImpactIssueCodes.ConsumerLost);
        Assert.Equal(ImpactRisk.Medium, result.Report.Risk);
        var rung = Assert.Single(result.Report.Changes.Rungs);
        Assert.Equal("removed", rung.Change);
    }

    [Fact]
    public void RemovedReader_IsConsumerLost()
    {
        var before = new GraphFixture().Logic(10, (Mb, 1), (Mb, 3)).Logic(11, (Mb, 3), (Mb, 4));
        var after = new GraphFixture().Logic(10, (Mb, 1), (Mb, 3));

        var result = Analyze(before, after, Ladder(removed: [11]));

        AssertFinding(result, ImpactIssueCodes.ConsumerLost, Mb, 3);
        AssertNoFinding(result, ImpactIssueCodes.ProducerLost);
        Assert.Equal(ImpactRisk.Low, result.Report.Risk);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void NewInput_IsReportedOnlyWhenHardwareExistsAndItIsUnassigned(bool hardware, bool assigned, bool expected)
    {
        var before = new GraphFixture().Logic(10, (Mb, 1), (Mb, 2));
        var after = new GraphFixture().Logic(10, (I, 5), (Mb, 2));
        if (hardware)
        {
            Assign(before, O, 0);
            Assign(after, O, 0);
        }

        if (assigned)
        {
            Assign(after, I, 5);
        }

        var result = Analyze(before, after, Ladder(changed: [10]));

        if (expected)
        {
            AssertFinding(result, ImpactIssueCodes.UnassignedIo, I, 5);
        }
        else
        {
            AssertNoFinding(result, ImpactIssueCodes.UnassignedIo);
        }
    }

    [Fact]
    public void NewHmiTouchOnLadderOperand_IsReported_AndScreenListed()
    {
        var before = new GraphFixture().Logic(10, (Mb, 1), (Mb, 4));
        var after = new GraphFixture().Logic(10, (Mb, 1), (Mb, 4));
        after.HmiElements.Add(new HmiElementRow(7, 2) { Type = 11 });
        after.HmiOperands.Add(new HmiOperandRow(7, Mb, 4, 2));
        var displays = new DiffDisplays([], [], [], [new DiffElementRef(7, 2, 11, "button", null)], [], []);

        var result = Analyze(before, after, Ladder(), displays);

        AssertFinding(result, ImpactIssueCodes.LadderAndHmiWrite, Mb, 4);
        var operand = Assert.Single(result.Report.Operands);
        Assert.Equal("value", operand.Role);
        Assert.Contains("hmi-touch", operand.Reasons);
        var screen = Assert.Single(result.Report.Screens);
        Assert.Equal(2, screen.Id);
        Assert.Contains("changed", screen.Reasons);
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(20, false)]
    public void IndirectBlock_CoversOperandsFromItsStart(int start, bool expected)
    {
        static GraphFixture Project(int read, int blockStart) => new GraphFixture()
            .Logic(10, (Mb, read), (Mi, 12))
            .Rung(12)
            .Element(12, 1218, In(Mi, blockStart));

        var result = Analyze(Project(1, start), Project(2, start), Ladder(changed: [10]));

        if (expected)
        {
            AssertFinding(result, ImpactIssueCodes.IndirectReach, Mi, 12);
            Assert.Contains(result.Report.Unknown, u => u.Code == GraphIssueCodes.IndirectAddressing && u.Node == "rung:12");
        }
        else
        {
            AssertNoFinding(result, ImpactIssueCodes.IndirectReach);
            Assert.DoesNotContain(result.Report.Unknown, u => u.Code == GraphIssueCodes.IndirectAddressing);
        }

        Assert.Single(result.Report.Unknown, u => u.Code == GraphIssueCodes.ExternalWrites);
    }

    [Fact]
    public void CommentOnlyChange_HasNoRisk()
    {
        var project = new GraphFixture().Logic(10, (Mb, 1), (O, 0));

        var result = Analyze(project, project, Ladder(commented: [10]));

        Assert.Equal(ImpactRisk.None, result.Report.Risk);
        Assert.Equal(1, result.Report.Changes.CommentOnly);
        Assert.Empty(result.Report.Changes.Rungs);
        Assert.Empty(result.Report.Operands);
        Assert.Empty(result.Report.Outputs);
        Assert.Empty(result.Report.Conflicts);
        Assert.Empty(result.Issues);
    }
}
