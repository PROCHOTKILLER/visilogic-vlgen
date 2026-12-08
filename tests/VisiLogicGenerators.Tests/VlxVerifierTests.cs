using VisiLogicGenerators.Core.Subroutines;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Tests;

public sealed class VlxVerifierTests
{
    private static VlxPlan ExamplePlan() =>
        VlxLayoutPlanner.Plan(SubroutineDefinition.Load(ExampleFiles.Path("subroutine.json")).Resolve());

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Snapshot budowany z planu pozwala sprawdzić weryfikator na realistycznych danych bez providera OLE DB.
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
        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Pierwszy styk (Xs=0) z szerokością 8 zachodzi na przewód zaczynający się w kolumnie 6.
        var snapshot = WithFirstElement(ValidSnapshot(), (int)VlxOpcode.ContactNo, e => e with { Dx = 8 });

        var report = VlxVerifier.Verify(snapshot);

        Assert.False(report.IsValid);
        Assert.True(report.Has("VLX036"));
    }

    [Fact]
    public void Verify_FlagsCoilOutsideCoilColumn()
    {
        var snapshot = WithFirstElement(ValidSnapshot(), (int)VlxOpcode.CoilDirect, e => e with { Xs = 70 });

        Assert.True(VlxVerifier.Verify(snapshot).Has("VLX035"));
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

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Rzędy poniżej szyny w rungach z liniami 101 (OR, wiele wyjść) nie dają VLX034, a szczelne złączenia nie dają VLX037.
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Issues));
        Assert.Equal(0, report.WarningCount);
        Assert.False(report.Has("VLX034"));
        Assert.False(report.Has("VLX037"));
    }

    [Fact]
    public void Verify_FlagsLowerRowInStripWithoutVerticalLine()
    {
        // Usunięcie linii 101 z rungu OR zostawia styk w rzędzie 11 bez połączenia: VLX034 nadal obowiązuje poza rungami z 101.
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
