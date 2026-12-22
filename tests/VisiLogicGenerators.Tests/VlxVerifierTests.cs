using VisiLogicGenerators.Core.Subroutines;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Tests;

public sealed class VlxVerifierTests
{
    private static VlxPlan ExamplePlan() =>
        VlxLayoutPlanner.Plan(SubroutineDefinition.Load(ExampleFiles.Path("subroutine.json")).Resolve());

    // [INTENT AND RATIONALE]
    // A snapshot built from the plan allows checking the verifier on realistic data without an OLE DB provider.
    private static VlxSnapshot SnapshotOf(VlxPlan plan) => new(
        [new VlxFunctionRow(1, plan.FunctionName)],
        plan.Strips.Select(s => new VlxStripRow(s.StripId, s.SequenceNumber, s.IsReturn ? -1 : 0)).ToList(),
        plan.Strips.SelectMany(s => s.Elements)
            .Select(e => new VlxElementRow(e.ElementId, e.StripId, e.ElementType, e.Xs, e.Ys, e.Dx, e.Dy))
            .ToList(),
        plan.Strips.SelectMany(s => s.Elements)
            .SelectMany(e => e.Bindings.Select(b => new VlxBindingRow(e.ElementId, b.TypeCode, b.Address)))
            .ToList(),
        plan.Operands.Select(o => new VlxOperandRow(o.TypeCode, o.Address)).ToList());

    private static VlxSnapshot ValidSnapshot() => SnapshotOf(ExamplePlan());

    private static VlxSnapshot WithElement(VlxSnapshot snapshot, Func<VlxElementRow, bool> selector, Func<VlxElementRow, VlxElementRow> change) =>
        snapshot with { Elements = snapshot.Elements.Select(e => selector(e) ? change(e) : e).ToList() };

    private static VlxSnapshot WithFirstElement(VlxSnapshot snapshot, int opcode, Func<VlxElementRow, VlxElementRow> change)
    {
        var target = snapshot.Elements.First(e => e.ElementType == opcode);
        return WithElement(snapshot, e => e.ElementId == target.ElementId, change);
    }

    [Fact]
    public void Verify_AcceptsPlanGeneratedFromExample()
    {
        var report = VlxVerifier.Verify(ValidSnapshot());

        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Issues));
        Assert.Equal(0, report.WarningCount);
        Assert.True(report.Has("VLX000"));
    }

    [Fact]
    public void Verify_FlagsWrongRow()
    {
        var snapshot = WithFirstElement(ValidSnapshot(), (int)VlxOpcode.ContactNo, e => e with { Ys = 9 });

        var report = VlxVerifier.Verify(snapshot);

        Assert.True(report.Has("VLX034"));
        Assert.Equal(1, report.WarningCount);
    }

    [Fact]
    public void Verify_FlagsWrongRowOfReturnElement()
    {
        var snapshot = WithFirstElement(ValidSnapshot(), (int)VlxOpcode.Return, e => e with { Ys = VlxGeometry.RungRow });

        Assert.True(VlxVerifier.Verify(snapshot).Has("VLX034"));
    }

    [Fact]
    public void Verify_FlagsUnknownOpcode()
    {
        var snapshot = WithFirstElement(ValidSnapshot(), (int)VlxOpcode.ContactNc, e => e with { ElementType = 9999 });

        var report = VlxVerifier.Verify(snapshot);

        Assert.True(report.Has("VLX033"));
    }

    [Theory]
    [InlineData(9000)]
    [InlineData(-1)]
    public void Verify_FlagsAddressOutOfRange(int address)
    {
        var snapshot = ValidSnapshot();
        snapshot = snapshot with { Bindings = [.. snapshot.Bindings, new VlxBindingRow(1, 1, address)] };

        var report = VlxVerifier.Verify(snapshot);

        Assert.False(report.IsValid);
        Assert.True(report.Has("VLX045"));
    }

    [Fact]
    public void Verify_AllowsConstantAndSubroutineCallBeyondAddressRange()
    {
        var snapshot = ValidSnapshot();
        snapshot = snapshot with
        {
            Bindings = [.. snapshot.Bindings, new VlxBindingRow(1, VlxOperandTypes.SubroutineCall, VlxOperandTypes.SubroutineCallAddress)],
        };

        var report = VlxVerifier.Verify(snapshot);

        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Issues));
        Assert.False(report.Has("VLX045"));
    }

    [Fact]
    public void Verify_FlagsUnknownOperandType()
    {
        var snapshot = ValidSnapshot();
        snapshot = snapshot with { Bindings = [.. snapshot.Bindings, new VlxBindingRow(1, 77, 1)] };

        Assert.True(VlxVerifier.Verify(snapshot).Has("VLX044"));
    }

    [Fact]
    public void Verify_WarnsAboutOperandMissingInRegistry()
    {
        var snapshot = ValidSnapshot();
        snapshot = snapshot with { Bindings = [.. snapshot.Bindings, new VlxBindingRow(1, 1, 4000)] };

        Assert.True(VlxVerifier.Verify(snapshot).Has("VLX046"));
    }

    [Fact]
    public void Verify_FlagsMissingReturnStrip()
    {
        var snapshot = ValidSnapshot();
        snapshot = snapshot with { Strips = snapshot.Strips.Select(s => s with { IsReturnStrip = 0 }).ToList() };

        var report = VlxVerifier.Verify(snapshot);

        Assert.False(report.IsValid);
        Assert.True(report.Has("VLX022"));
    }

    [Fact]
    public void Verify_FlagsSecondReturnStrip()
    {
        var snapshot = ValidSnapshot();
        snapshot = snapshot with { Strips = snapshot.Strips.Select(s => s with { IsReturnStrip = -1 }).ToList() };

        Assert.True(VlxVerifier.Verify(snapshot).Has("VLX022"));
    }

    [Fact]
    public void Verify_FlagsReturnStripThatIsNotLast()
    {
        var snapshot = ValidSnapshot();
        snapshot = snapshot with { Strips = snapshot.Strips.Select(s => s.IsReturnStrip == -1 ? s with { SeqNum = 0 } : s).ToList() };

        Assert.True(VlxVerifier.Verify(snapshot).Has("VLX023"));
    }

    [Fact]
    public void Verify_FlagsOverlappingElements()
    {
        // [ERROR HANDLING AND EDGE CASES]
        // The first contact moved to Xs=2 has width 6 (ends in column 8) and overlaps the contact starting in column 6.
        var snapshot = WithFirstElement(ValidSnapshot(), (int)VlxOpcode.ContactNo, e => e with { Xs = 2 });

        var report = VlxVerifier.Verify(snapshot);

        Assert.False(report.IsValid);
        Assert.True(report.Has("VLX036"));
    }

    [Fact]
    public void Verify_AcceptsTouchingElementsWithoutWire()
    {
        // The contact (0..6) and the NC contact (6..12) in the first rung abut without a wire; the element end is Xs + width, not Dx.
        var snapshot = ValidSnapshot();

        var report = VlxVerifier.Verify(snapshot);

        Assert.False(report.Has("VLX036"));
        Assert.Contains(snapshot.Elements, e => e.ElementType == (int)VlxOpcode.ContactNc && e.Xs == VlxGeometry.ContactWidth);
    }

    [Fact]
    public void Verify_FlagsCoilOutsideCoilColumn()
    {
        var snapshot = WithFirstElement(ValidSnapshot(), (int)VlxOpcode.CoilDirect, e => e with { Xs = 40 });

        var report = VlxVerifier.Verify(snapshot);

        Assert.True(report.Has("VLX035"));
        Assert.False(report.IsValid);
    }

    [Fact]
    public void Verify_WarnsAboutPreBeta11CoilColumn74WithoutError()
    {
        var snapshot = WithFirstElement(ValidSnapshot(), (int)VlxOpcode.CoilDirect, e => e with { Xs = 74 });

        var report = VlxVerifier.Verify(snapshot);

        Assert.True(report.Has("VLX038"));
        Assert.False(report.Has("VLX035"));
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Issues));
    }

    [Fact]
    public void Verify_UsesElementWidthForOverlapOfCoilAndBlock()
    {
        // The coil in column 30 has width 6; an element starting in column 35 in the same row overlaps it.
        var snapshot = ValidSnapshot();
        var coil = snapshot.Elements.First(e => e.ElementType == (int)VlxOpcode.CoilDirect);
        var extra = new VlxElementRow(9999, coil.StripId, (int)VlxOpcode.ContactNo, 35, coil.Ys, 0, 0);
        var overlapping = snapshot with { Elements = [.. snapshot.Elements, extra] };

        Assert.True(VlxVerifier.Verify(overlapping).Has("VLX036"));
    }

    [Fact]
    public void Verify_FlagsDuplicateIdsAndMissingStrip()
    {
        var snapshot = ValidSnapshot();
        var first = snapshot.Elements[0];
        var duplicated = snapshot with
        {
            Elements = [.. snapshot.Elements, first with { Xs = 40 }],
            Strips = [.. snapshot.Strips, snapshot.Strips[0]],
        };
        var orphan = snapshot with { Elements = [.. snapshot.Elements, new VlxElementRow(999, 999, 200, 0, 4, 0, 0)] };

        var duplicateReport = VlxVerifier.Verify(duplicated);
        var orphanReport = VlxVerifier.Verify(orphan);

        Assert.True(duplicateReport.Has("VLX021"));
        Assert.True(duplicateReport.Has("VLX030"));
        Assert.True(orphanReport.Has("VLX032"));
    }

    [Fact]
    public void Verify_FlagsNullsAndBindingToMissingElement()
    {
        var snapshot = ValidSnapshot();
        snapshot = snapshot with
        {
            Elements = [.. snapshot.Elements, new VlxElementRow(500, 1, null, 0, 4, 0, 0)],
            Bindings = [.. snapshot.Bindings, new VlxBindingRow(12345, 1, 1), new VlxBindingRow(null, 1, 1)],
        };

        var report = VlxVerifier.Verify(snapshot);

        Assert.True(report.Has("VLX031"));
        Assert.True(report.Has("VLX042"));
        Assert.True(report.Has("VLX043"));
    }

    [Fact]
    public void Verify_FlagsMissingOrUnnamedFunction()
    {
        var none = ValidSnapshot() with { Functions = [] };
        var unnamed = ValidSnapshot() with { Functions = [new VlxFunctionRow(1, "  ")] };

        Assert.True(VlxVerifier.Verify(none).Has("VLX010"));
        Assert.True(VlxVerifier.Verify(unnamed).Has("VLX013"));
    }

    private static VlxSnapshot ParallelSnapshot() =>
        SnapshotOf(VlxLayoutPlanner.Plan(SubroutineDefinition.Load(ExampleFiles.Path("subroutine-parallel.json")).Resolve()));

    [Fact]
    public void Verify_AcceptsPlanWithOrGroupsAndParallelOutputs()
    {
        var report = VlxVerifier.Verify(ParallelSnapshot());

        // [INTENT AND RATIONALE]
        // Rows below the bus in rungs with 101 lines (OR, multiple outputs) do not raise VLX034, and tight junctions do not raise VLX037.
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Issues));
        Assert.Equal(0, report.WarningCount);
        Assert.False(report.Has("VLX034"));
        Assert.False(report.Has("VLX037"));
    }

    [Fact]
    public void Verify_FlagsLowerRowInStripWithoutVerticalLine()
    {
        // Removing line 101 from the OR rung leaves the contact in row 11 unconnected: VLX034 still applies outside rungs with 101.
        var snapshot = ParallelSnapshot();
        var firstStrip = snapshot.Elements.First(e => e.ElementType == (int)VlxOpcode.WireVertical).StripId;
        snapshot = snapshot with
        {
            Elements = snapshot.Elements.Where(e => !(e.StripId == firstStrip && e.ElementType == (int)VlxOpcode.WireVertical)).ToList(),
        };

        Assert.True(VlxVerifier.Verify(snapshot).Has("VLX034"));
    }

    [Fact]
    public void Verify_WarnsAboutVerticalLineThatTouchesNothing()
    {
        var snapshot = ParallelSnapshot();
        var vertical = snapshot.Elements.First(e => e.ElementType == (int)VlxOpcode.WireVertical);
        snapshot = WithElement(snapshot, e => e.ElementId == vertical.ElementId, e => e with { Xs = vertical.Xs + 2 });

        var report = VlxVerifier.Verify(snapshot);

        Assert.True(report.Has("VLX037"));
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Issues));
    }

    [Fact]
    public void Verify_PlanWithEmptyProgramIsValid()
    {
        var spec = new VlxSubroutineSpec("Pusty", [], new Dictionary<(int TypeCode, int Address), VlxOperandInfo>());

        var report = VlxVerifier.Verify(SnapshotOf(VlxLayoutPlanner.Plan(spec)));

        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Issues));
    }
}
