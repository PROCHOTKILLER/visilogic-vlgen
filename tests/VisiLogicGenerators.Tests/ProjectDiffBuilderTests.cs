using VisiLogicGenerators.Core.Diff;
using VisiLogicGenerators.Core.Inspection;

namespace VisiLogicGenerators.Tests;

public sealed class ProjectDiffBuilderTests
{
    private static LadderRungInfo Rung(int number, int stripId, string fingerprint, string? comment = null, string operand = "MB 5") =>
        new(number, comment, null, false, 1, [new LadderElementInfo(0, 0, "contact", null, null, null, [new LadderOperandInfo("in", operand)])])
        {
            StripId = stripId,
            Fingerprint = fingerprint,
        };

    private static DisplayElementInfo Element(int id, int x, string text) =>
        new(id, 4, "text") { X = x, Y = 0, W = 50, H = 20, Text = text };

    private static InspectionReport Report(
        IReadOnlyList<OperandInfo>? mb = null,
        IReadOnlyList<LadderRungInfo>? rungs = null,
        IReadOnlyList<DisplayElementInfo>? elements = null,
        string displayName = "Glowny",
        string plcModel = "V350",
        IReadOnlyList<HardwareElementInfo>? hardware = null,
        IReadOnlyList<LadderRungInfo>? otherRungs = null) =>
        new(
            "projekt.vlp",
            "vlp",
            null,
            new HardwareInfo(plcModel, hardware ?? [new HardwareElementInfo(1, "V350", 0, 0)], 0),
            null,
            [new OperandTypeInfo("MB", (mb ?? [new OperandInfo(1, "Start", null, 1, 0, false)]).Count, string.Empty, mb ?? [new OperandInfo(1, "Start", null, 1, 0, false)])],
            [new DisplayInfo(1, displayName, (elements ?? [Element(10, 0, "A")]).Count, 0) { Details = elements ?? [Element(10, 0, "A")] }],
            null,
            null,
            Subroutines(rungs ?? [Rung(1, 100, "fp1:aaa")], otherRungs));

    private static List<LadderSubroutineInfo> Subroutines(IReadOnlyList<LadderRungInfo> main, IReadOnlyList<LadderRungInfo>? other)
    {
        var result = new List<LadderSubroutineInfo> { new("Main", 1, 2, main) };
        if (other is not null)
        {
            result.Add(new LadderSubroutineInfo("Druga", 3, 3, other));
        }

        return result;
    }

    [Fact]
    public void Build_IdenticalReports_HasNoDifferences()
    {
        var diff = ProjectDiffBuilder.Build(Report(), Report());

        Assert.Equal(0, ProjectDiffBuilder.Count(diff)["differences"]);
    }

    [Fact]
    public void Build_Operands_ReportsAddedRemovedAndChanged()
    {
        var before = Report(mb: [new OperandInfo(1, "Start", null, 1, 0, false), new OperandInfo(2, "Stop", null, 1, 0, false)]);
        var after = Report(mb: [new OperandInfo(2, "Stop zmieniony", null, 1, 0, false), new OperandInfo(3, "Nowy", null, 0, 0, false)]);

        var operands = ProjectDiffBuilder.Build(before, after).Operands!;

        Assert.Single(operands.Added);
        Assert.Equal(3, operands.Added[0].Address);
        Assert.Single(operands.Removed);
        Assert.Equal(1, operands.Removed[0].Address);
        var changed = Assert.Single(operands.Changed);
        Assert.Equal(2, changed.Address);
        Assert.Contains(changed.Fields, f => f.Field == "description" && f.After == "Stop zmieniony");
    }

    [Fact]
    public void Build_Ladder_DetectsMovedCommentAndContentChange()
    {
        var before = Report(rungs: [Rung(1, 100, "fp1:aaa"), Rung(2, 101, "fp1:bbb", "stary")]);
        var after = Report(rungs: [Rung(1, 102, "fp1:ccc"), Rung(2, 100, "fp1:aaa"), Rung(3, 101, "fp1:ddd", "nowy", "MB 9")]);

        var subroutine = Assert.Single(ProjectDiffBuilder.Build(before, after).Ladder!.Subroutines);

        Assert.Equal(102, Assert.Single(subroutine.Added).StripId);
        Assert.Empty(subroutine.Removed);

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Wstawienie szczebla przed 100 i 101 tylko je przenumerowuje; kolejność względem siebie się nie zmienia, więc to nie jest przesunięcie.
        Assert.Empty(subroutine.Moved);
        var comment = Assert.Single(subroutine.CommentChanged);
        Assert.Equal("stary", comment.Before);
        Assert.Equal("nowy", comment.After);
        var changed = Assert.Single(subroutine.Changed);
        Assert.Equal(101, changed.StripId);
        Assert.Contains(changed.LinesAdded, l => l.Contains("MB 9", StringComparison.Ordinal));
        Assert.Contains(changed.LinesRemoved, l => l.Contains("MB 5", StringComparison.Ordinal));
    }

    [Fact]
    public void Build_Ladder_ReorderReportsOnlyMovedRung()
    {
        var before = Report(rungs: [Rung(1, 100, "fp1:aaa"), Rung(2, 101, "fp1:bbb"), Rung(3, 102, "fp1:ccc"), Rung(4, 103, "fp1:ddd")]);
        var after = Report(rungs: [Rung(1, 100, "fp1:aaa"), Rung(2, 102, "fp1:ccc"), Rung(3, 103, "fp1:ddd"), Rung(4, 101, "fp1:bbb")]);

        var subroutine = Assert.Single(ProjectDiffBuilder.Build(before, after).Ladder!.Subroutines);

        var moved = Assert.Single(subroutine.Moved);
        Assert.Equal(101, moved.StripId);
        Assert.Equal(2, moved.From);
        Assert.Equal(4, moved.To);
        Assert.Empty(subroutine.Changed);
    }

    [Fact]
    public void Build_Ladder_RungInOtherSubroutine_IsTransferNotRemovedAndAdded()
    {
        var before = Report(rungs: [Rung(1, 100, "fp1:aaa"), Rung(2, 101, "fp1:bbb")], otherRungs: [Rung(1, 200, "fp1:ccc")]);
        var after = Report(rungs: [Rung(1, 100, "fp1:aaa")], otherRungs: [Rung(1, 200, "fp1:ccc"), Rung(2, 101, "fp1:bbb")]);

        var diff = ProjectDiffBuilder.Build(before, after);

        var transfer = Assert.Single(diff.Ladder!.Transferred);
        Assert.Equal(101, transfer.StripId);
        Assert.Equal("Main", transfer.FromSubroutine);
        Assert.Equal("Druga", transfer.ToSubroutine);
        Assert.Equal(2, transfer.FromNumber);
        Assert.Equal(2, transfer.ToNumber);
        Assert.False(transfer.Changed);
        Assert.Empty(diff.Ladder.Subroutines);

        var counts = ProjectDiffBuilder.Count(diff);
        Assert.Equal(1, counts["ladderTransferredRungs"]);
        Assert.Equal(0, counts["ladderAddedRungs"]);
        Assert.Equal(0, counts["ladderRemovedRungs"]);
    }

    [Fact]
    public void Build_Ladder_TransferWithDifferentFingerprint_IsMarkedChanged()
    {
        var before = Report(rungs: [Rung(1, 100, "fp1:aaa"), Rung(2, 101, "fp1:bbb")], otherRungs: [Rung(1, 200, "fp1:ccc")]);
        var after = Report(rungs: [Rung(1, 100, "fp1:aaa")], otherRungs: [Rung(1, 200, "fp1:ccc"), Rung(2, 101, "fp1:zzz")]);

        var transfer = Assert.Single(ProjectDiffBuilder.Build(before, after).Ladder!.Transferred);

        Assert.True(transfer.Changed);
    }

    [Fact]
    public void Build_Displays_ReportsRenameAndElementChanges()
    {
        var before = Report(elements: [Element(10, 0, "A")]);
        var after = Report(elements: [Element(10, 5, "A"), Element(11, 0, "B")], displayName: "Nowa nazwa");

        var displays = ProjectDiffBuilder.Build(before, after).Displays!;

        var rename = Assert.Single(displays.Renamed);
        Assert.Equal("Nowa nazwa", rename.After);
        Assert.Equal(11, Assert.Single(displays.ElementsAdded).Id);
        var changed = Assert.Single(displays.ElementsChanged);
        Assert.Equal(10, changed.Id);
        var field = Assert.Single(changed.Fields);
        Assert.Equal("x", field.Field);
        Assert.Equal("0", field.Before);
        Assert.Equal("5", field.After);
    }

    [Fact]
    public void Build_Hardware_ReportsModelAndNewElement()
    {
        var before = Report();
        var after = Report(
            plcModel: "V570",
            hardware: [new HardwareElementInfo(1, "V350", 0, 0), new HardwareElementInfo(3, "IO-DI8-RO8", 0, 1)]);

        var hardware = ProjectDiffBuilder.Build(before, after).Hardware!;

        Assert.NotNull(hardware.PlcModel);
        Assert.Equal("V570", hardware.PlcModel!.After);
        Assert.Equal("IO-DI8-RO8", Assert.Single(hardware.ElementsAdded).Model);
    }

    [Fact]
    public void Build_SectionFilter_OmitsOtherSections()
    {
        var diff = ProjectDiffBuilder.Build(Report(), Report(), DiffSections.Operands);

        Assert.NotNull(diff.Operands);
        Assert.Null(diff.Ladder);
        Assert.Null(diff.Displays);
        Assert.Null(diff.Hardware);
    }

    [Fact]
    public void Parse_Sections_HandlesListAllAndUnknown()
    {
        Assert.Equal(DiffSections.All, DiffSectionsParser.Parse(null));
        Assert.Equal(DiffSections.All, DiffSectionsParser.Parse("all"));
        Assert.Equal(DiffSections.Operands | DiffSections.Hardware, DiffSectionsParser.Parse("operands, hardware"));
        Assert.Throws<ArgumentException>(() => DiffSectionsParser.Parse("nieznana"));
    }
}
