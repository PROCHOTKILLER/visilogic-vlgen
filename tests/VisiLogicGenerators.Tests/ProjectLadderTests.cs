using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Tests;

/// <summary>Testy planowania edycji drabinki istniejącego podprogramu na ręcznie zbudowanym snapshocie (bez Jet).</summary>
public sealed class ProjectLadderTests
{
    private static readonly int[] DeletedSecond = [11];
    private static readonly int[] OrderDeleteSecond = [10, 12];
    private static readonly int[] OrderMoveFirstAfterSecond = [11, 10, 12];
    private static readonly int[] OrderUnchanged = [10, 11, 12];

    private const string Rung1 = """{"number":1,"comment":"Pompa"}""";
    private const string Rung2 = """{"number":2,"comment":"Alarm"}""";
    private const string Rung3 = """{"number":3,"comment":""}""";

    private static readonly SnapshotElement[] DefaultRung1 =
    [
        new SnapshotElement(100, 10, 200, 0, 4, 6, 1, 0),
        new SnapshotElement(101, 10, 100, 6, 4, 68, 1, 3),
        new SnapshotElement(102, 10, 204, 74, 4, 6, 1, 0),
    ];

    private static readonly SnapshotBinding[] DefaultBindings =
    [
        new SnapshotBinding(100, 1, 20, 1, 0),
        new SnapshotBinding(102, 1, 22, 0, 1),
        new SnapshotBinding(110, 1, 21, 1, 0),
        new SnapshotBinding(112, 1, 23, 0, 1),
    ];

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Parametr 'rung1' podmienia elementy szczebla 10 (Pompa) na zadaną geometrię, a 'rung1Height' ustawia jego wysokość w bazie;
    // powiązania zostają tylko dla elementów, które istnieją w podmienionym szczeblu.
    private static ProjectSnapshot Snapshot(HashSet<(int Type, int Address)>? written = null, IReadOnlyList<SnapshotElement>? rung1 = null, int rung1Height = 1)
    {
        var first = rung1 ?? DefaultRung1;
        var ids = first.Select(e => e.ElementId).Concat([110, 111, 112]).ToHashSet();
        return BuildSnapshot(written, first, rung1Height, DefaultBindings.Where(b => ids.Contains(b.ElementId)).ToList());
    }

    private static ProjectSnapshot BuildSnapshot(
        HashSet<(int Type, int Address)>? written,
        IReadOnlyList<SnapshotElement> rung1,
        int rung1Height,
        IReadOnlyList<SnapshotBinding> bindings) => new()
    {
        WrittenOperands = written ?? [(1, 22), (1, 23)],
        MaxStripId = 100,
        MaxElementId = 500,
        MaxRiseFallId = 10,
        MaxFuncId = 7,
        MaxHmiElementId = 300,
        MaxPageId = 4,
        MaxTrendId = 2,
        MaxGuid = 1000,
        Pt58Length = 24,
        Functions = [new SnapshotFunction(1, "_Start", 1), new SnapshotFunction(3, "Sterowanie", 3)],
        Strips =
        [
            new SnapshotStrip(10, 3, 1, false, "Pompa", string.Empty, rung1Height),
            new SnapshotStrip(11, 3, 2, false, "Alarm", "L1", 1),
            new SnapshotStrip(12, 3, 3, true, string.Empty, string.Empty, 1),
        ],
        Elements =
        [
            .. rung1,
            new SnapshotElement(110, 11, 201, 0, 4, 6, 1, 0),
            new SnapshotElement(111, 11, 100, 6, 4, 68, 1, 3),
            new SnapshotElement(112, 11, 204, 74, 4, 6, 1, 0),
        ],
        Bindings = bindings,
    };

    private static ProjectPlan Plan(string operations, ProjectSnapshot? snapshot = null, string subroutine = "Sterowanie")
    {
        var json = $$"""{"ladder":[{"subroutine":"{{subroutine}}","operations":[{{operations}}]}]}""";
        return ProjectPlanner.Plan(ProjectManifest.Parse(json).Resolve(AppContext.BaseDirectory), snapshot ?? Snapshot());
    }

    private static bool Has(ProjectPlan plan, string code) => plan.Issues.Any(i => i.Code == code);

    [Fact]
    public void Plan_DeleteRung_RemovesItAndWarnsAboutLabel()
    {
        var plan = Plan($$"""{"op":"delete","rung":{{Rung2}}}""");

        Assert.False(plan.HasErrors);
        var edit = Assert.Single(plan.LadderEdits);
        Assert.Equal(DeletedSecond, edit.DeletedStrips);
        Assert.Equal(OrderDeleteSecond, edit.FinalOrder);
        Assert.Equal(1, plan.Stats.RungsDeleted);
        Assert.True(Has(plan, ProjectIssueCodes.LabelledRungChanged));
    }

    [Fact]
    public void Plan_WrongGuardOrNumberOutOfRange_ReportsPrj050()
    {
        Assert.True(Has(Plan("""{"op":"delete","rung":{"number":1,"comment":"Inny"}}"""), ProjectIssueCodes.RungGuardMismatch));
        Assert.True(Has(Plan("""{"op":"delete","rung":{"number":9,"comment":"Pompa"}}"""), ProjectIssueCodes.RungGuardMismatch));
    }

    [Fact]
    public void Plan_DeleteReturnStrip_ReportsPrj052()
    {
        Assert.True(Has(Plan($$"""{"op":"delete","rung":{{Rung3}}}"""), ProjectIssueCodes.ReturnStripProtected));
    }

    [Fact]
    public void Plan_DeleteAndCommentSameRung_ReportsPrj051()
    {
        var plan = Plan($$"""{"op":"delete","rung":{{Rung1}}},{"op":"comment","rung":{{Rung1}},"text":"Nowy"}""");

        Assert.True(Has(plan, ProjectIssueCodes.LadderConflict));
    }

    [Fact]
    public void Plan_MoveFirstAfterSecond_ReordersStrips()
    {
        var plan = Plan($$"""{"op":"move","rung":{{Rung1}},"after":{{Rung2}}}""");

        Assert.False(plan.HasErrors);
        Assert.Equal(OrderMoveFirstAfterSecond, Assert.Single(plan.LadderEdits).FinalOrder);
        Assert.Equal(1, plan.Stats.RungsMoved);
    }

    [Fact]
    public void Plan_InsertBeforeReturnStrip_PlacesNewRungLastButOneAndAfterFirstPlacesItSecond()
    {
        const string Rungs = """
            "rungs":[{"comment":"Nowy","elements":[{"type":"contact","kind":"no","operand":"MB 20"}],
                      "output":{"type":"coil","kind":"direct","operand":"MB 40"}}]
            """;

        var atEnd = Assert.Single(Plan($$"""{"op":"insert","before":{{Rung3}},{{Rungs}}}""").LadderEdits);
        var newId = Assert.Single(atEnd.NewStrips).StripId;
        Assert.Equal(new[] { 10, 11, newId, 12 }, atEnd.FinalOrder);

        var afterFirst = Assert.Single(Plan($$"""{"op":"insert","after":{{Rung1}},{{Rungs}}}""").LadderEdits);
        Assert.Equal(new[] { 10, Assert.Single(afterFirst.NewStrips).StripId, 11, 12 }, afterFirst.FinalOrder);
    }

    [Fact]
    public void Plan_InsertAfterReturnStrip_ReportsPrj052()
    {
        var plan = Plan($$$"""{"op":"insert","after":{{{Rung3}}},"rungs":[{"comment":"X","elements":[],"output":{"type":"coil","operand":"MB 40"}}]}""");

        Assert.True(Has(plan, ProjectIssueCodes.ReturnStripProtected));
    }

    [Theory]
    [InlineData("_Start")]
    [InlineData("Nieistniejacy")]
    public void Plan_StartOrUnknownSubroutine_ReportsPrj058(string name)
    {
        var plan = Plan($$"""{"op":"delete","rung":{{Rung1}}}""", subroutine: name);

        Assert.True(Has(plan, ProjectIssueCodes.FunctionNotEditable));
    }

    [Fact]
    public void Plan_SubroutineListedTwice_ReportsPrj051()
    {
        const string Operation = """{"op":"comment","rung":{"number":1,"comment":"Pompa"},"text":"A"}""";
        var json = $$"""{"ladder":[{"subroutine":"Sterowanie","operations":[{{Operation}}]},{"subroutine":"sterowanie","operations":[{{Operation}}]}]}""";

        var plan = ProjectPlanner.Plan(ProjectManifest.Parse(json).Resolve(AppContext.BaseDirectory), Snapshot());

        Assert.True(Has(plan, ProjectIssueCodes.LadderConflict));
    }

    [Fact]
    public void Plan_CommentOperation_PlansNewComment()
    {
        var plan = Plan($$"""{"op":"comment","rung":{{Rung1}},"text":"Nowy"}""");

        Assert.False(plan.HasErrors);
        var comment = Assert.Single(Assert.Single(plan.LadderEdits).Comments);
        Assert.Equal(10, comment.StripId);
        Assert.Equal("Nowy", comment.Comment);
    }

    [Fact]
    public void Plan_RemoveContact_ReplacesItWithWire()
    {
        var plan = Plan($$"""{"op":"element","rung":{{Rung1}},"at":{"x":0,"y":4},"expect":{"type":"contact-no","operand":"MB 20"},"action":"remove"}""");

        Assert.False(plan.HasErrors);
        var edit = Assert.Single(plan.LadderEdits);
        Assert.Contains(100, edit.DeletedElements);
        var wire = Assert.Single(edit.InsertedElements);
        Assert.Equal(100, wire.ElementType);
        Assert.Equal(0, wire.Xs);
        Assert.Equal(6, wire.Dx);
        Assert.Equal(1, plan.Stats.ElementsEdited);
    }

    [Fact]
    public void Plan_SetKindToRising_ChangesTypeAndAddsRiseFallRow()
    {
        var plan = Plan($$"""{"op":"element","rung":{{Rung1}},"at":{"x":0,"y":4},"expect":{"type":"contact-no"},"action":"set-kind","kind":"rising"}""");

        Assert.False(plan.HasErrors);
        var edit = Assert.Single(plan.LadderEdits);
        Assert.Contains(edit.ElementChanges, c => c.ElementId == 100 && c.Type == 202);
        Assert.Single(edit.RiseFallsAdded);
    }

    [Fact]
    public void Plan_SetKindAcrossFamilies_ReportsPrj055()
    {
        var plan = Plan($$"""{"op":"element","rung":{{Rung1}},"at":{"x":0,"y":4},"expect":{"type":"contact-no"},"action":"set-kind","kind":"direct"}""");

        Assert.True(Has(plan, ProjectIssueCodes.ElementEditUnsupported));
    }

    [Fact]
    public void Plan_ElementMissingOrDifferentType_ReportsPrj054()
    {
        Assert.True(Has(Plan($$"""{"op":"element","rung":{{Rung1}},"at":{"x":30,"y":4},"expect":{"type":"contact-no"},"action":"remove"}"""), ProjectIssueCodes.ElementNotFound));
        Assert.True(Has(Plan($$"""{"op":"element","rung":{{Rung1}},"at":{"x":0,"y":4},"expect":{"type":"contact-nc"},"action":"remove"}"""), ProjectIssueCodes.ElementNotFound));
    }

    [Fact]
    public void Plan_SetOperandOnOutputPin_ChangesBinding()
    {
        var plan = Plan($$"""{"op":"element","rung":{{Rung1}},"at":{"x":74,"y":4},"expect":{"type":"coil-direct","operand":"MB 22"},"action":"set-operand","pin":"out1","operand":"MB 40"}""");

        Assert.False(plan.HasErrors);
        var change = Assert.Single(Assert.Single(plan.LadderEdits).BindingChanges);
        Assert.Equal(102, change.ElementId);
        Assert.Equal(40, change.Address);
    }

    [Fact]
    public void Plan_RebindToOtherClass_ReportsPrj056()
    {
        var plan = Plan("""{"op":"rebind","from":"MB 22","to":"MI 5"}""");

        Assert.True(Has(plan, ProjectIssueCodes.OperandClassMismatch));
    }

    [Fact]
    public void Plan_RebindWithoutMatches_ReportsPrj057()
    {
        var plan = Plan("""{"op":"rebind","from":"MB 99","to":"MB 98"}""");

        Assert.True(Has(plan, ProjectIssueCodes.RebindNoMatch));
    }

    [Fact]
    public void Plan_RebindWriterToFreeAddress_DoesNotReportMultipleWrite()
    {
        var plan = Plan("""{"op":"rebind","from":"MB 22","to":"MB 40"}""");

        Assert.False(plan.HasErrors);
        Assert.False(Has(plan, ProjectIssueCodes.MultipleWrite));
        Assert.Contains(Assert.Single(plan.LadderEdits).BindingChanges, c => c.ElementId == 102 && c.Address == 40);
    }

    [Fact]
    public void Plan_DeleteRungThenInsertWritingSameCoil_DoesNotReportMultipleWrite()
    {
        var plan = Plan($$$"""
            {"op":"delete","rung":{{{Rung1}}}},
            {"op":"insert","before":{{{Rung3}}},"rungs":[{"comment":"Nowy","elements":[{"type":"contact","kind":"no","operand":"MB 20"}],"output":{"type":"coil","kind":"direct","operand":"MB 22"}}]}
            """);

        Assert.False(plan.HasErrors);
        Assert.False(Has(plan, ProjectIssueCodes.MultipleWrite));
    }

    [Fact]
    public void Plan_InsertAfterOnWire_SplitsTheWire()
    {
        var plan = Plan($$$"""
            {"op":"element","rung":{{{Rung1}}},"at":{"x":0,"y":4},"expect":{"type":"contact-no"},"action":"insert-after",
             "element":{"type":"contact","kind":"nc","operand":"MB 30"}}
            """);

        Assert.False(plan.HasErrors);
        var edit = Assert.Single(plan.LadderEdits);
        var inserted = Assert.Single(edit.InsertedElements);
        Assert.Equal(201, inserted.ElementType);
        Assert.Equal(6, inserted.Xs);

        // [INTENCJA I POWÓD DZIAŁANIA] Istniejąca linia (Id 101, 6..74) nie jest nowym elementem: skraca się do 12..74 i trafia do ElementChanges.
        Assert.Contains(edit.ElementChanges, c => c.ElementId == 101 && c.Type == 100 && c.Xs == 12 && c.Dx == 62);
    }

    [Fact]
    public void Plan_ReplaceRung_KeepsStripIdAndSequence()
    {
        var plan = Plan($$$"""
            {"op":"replace","rung":{{{Rung2}}},"rungs":[{"elements":[{"type":"contact","kind":"no","operand":"MB 20"}],"output":{"type":"coil","kind":"direct","operand":"MB 23"}}]}
            """);

        Assert.False(plan.HasErrors);
        var edit = Assert.Single(plan.LadderEdits);
        var replaced = Assert.Single(edit.ReplacedStrips);
        Assert.Equal(11, replaced.StripId);
        Assert.Equal(2, replaced.SeqNum);
        Assert.Contains(edit.DirtyStrips, d => d.StripId == 11 && d.ClearCaches);
        Assert.Equal(OrderUnchanged, edit.FinalOrder);
    }

    [Fact]
    public void Plan_ReplaceRungWithOrGroup_WritesVerticalLinesWithFlowAndTallerStrip()
    {
        var plan = Plan($$$"""
            {"op":"replace","rung":{{{Rung2}}},"rungs":[{"elements":[
              {"type":"parallel","branches":[
                {"elements":[{"type":"contact","kind":"no","operand":"MB 20"}]},
                {"elements":[{"type":"contact","kind":"no","operand":"MB 21"}]}]}],
              "output":{"type":"coil","kind":"direct","operand":"MB 23"}}]}
            """);

        Assert.False(plan.HasErrors);
        var replaced = Assert.Single(Assert.Single(plan.LadderEdits).ReplacedStrips);

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Wysokość nowego szczebla i flow linii 101 trafiają do zapisu w LdrStrips i Ldr (nie stałe 14 i 0).
        Assert.Equal(21, replaced.Height);
        var vertical = Assert.Single(replaced.Elements, e => e.ElementType == (int)VlxOpcode.WireVertical);
        Assert.Equal(VlxGeometry.FlowJoin, vertical.Flow);
        Assert.Equal(6, vertical.Xs);
        Assert.Equal(7, vertical.Dy);
        Assert.Contains(replaced.Elements, e => e.ElementType == (int)VlxOpcode.ContactNo && e.Ys == 11);
    }

    private const string ContactAt0 = "\"at\":{\"x\":0,\"y\":4},\"expect\":{\"type\":\"contact-no\",\"operand\":\"MB 20\"}";

    private static string AddParallel(string at, string branch, string? until = null) =>
        $$$"""{"op":"element","rung":{{{Rung1}}},{{{at}}},"action":"add-parallel",{{{until ?? string.Empty}}}"branch":[{{{branch}}}]}""";

    private const string BranchContact = """{"type":"contact","kind":"no","operand":"MB 25"}""";

    private static readonly SnapshotElement[] TwoContactsRung =
    [
        new SnapshotElement(100, 10, 200, 0, 4, 6, 1, 0),
        new SnapshotElement(101, 10, 100, 6, 4, 4, 1, 3),
        new SnapshotElement(103, 10, 200, 10, 4, 6, 1, 0),
        new SnapshotElement(104, 10, 100, 16, 4, 58, 1, 3),
        new SnapshotElement(102, 10, 204, 74, 4, 6, 1, 0),
    ];

    [Fact]
    public void Plan_AddParallelOnSingleContact_AddsBranchRowAndJoinOnTheRight()
    {
        var plan = Plan(AddParallel(ContactAt0, BranchContact), Snapshot(rung1Height: 14));

        Assert.False(plan.HasErrors);
        var edit = Assert.Single(plan.LadderEdits);
        Assert.Equal(2, edit.InsertedElements.Count);
        var contact = Assert.Single(edit.InsertedElements, e => e.ElementType == (int)VlxOpcode.ContactNo);
        Assert.Equal(0, contact.Xs);
        Assert.Equal(11, contact.Ys);

        var join = Assert.Single(edit.InsertedElements, e => e.ElementType == (int)VlxOpcode.WireVertical);
        Assert.Equal(6, join.Xs);
        Assert.Equal(4, join.Ys);
        Assert.Equal(7, join.Dy);
        Assert.Equal(VlxGeometry.FlowJoin, join.Flow);

        Assert.Empty(edit.ElementChanges);
        Assert.Contains(edit.DirtyStrips, d => d.StripId == 10 && d.ClearCaches && d.Height == 21);
    }

    [Fact]
    public void Plan_AddParallelInTheMiddle_AddsBranchAndJoinVerticals()
    {
        var plan = Plan(
            AddParallel("\"at\":{\"x\":10,\"y\":4},\"expect\":{\"type\":\"contact-no\"}", BranchContact),
            Snapshot(rung1: TwoContactsRung, rung1Height: 14));

        Assert.False(plan.HasErrors);
        var edit = Assert.Single(plan.LadderEdits);
        Assert.Equal(3, edit.InsertedElements.Count);

        var join = Assert.Single(edit.InsertedElements, e => e.ElementType == (int)VlxOpcode.WireVertical && e.Xs == 16);
        Assert.Equal(VlxGeometry.FlowJoin, join.Flow);
        Assert.Equal(7, join.Dy);

        var branch = Assert.Single(edit.InsertedElements, e => e.ElementType == (int)VlxOpcode.WireVertical && e.Xs == 10);
        Assert.Equal(VlxGeometry.FlowBranch, branch.Flow);
        Assert.Equal(4, branch.Ys);

        var contact = Assert.Single(edit.InsertedElements, e => e.ElementType == (int)VlxOpcode.ContactNo);
        Assert.Equal(10, contact.Xs);
        Assert.Equal(11, contact.Ys);
        Assert.Contains(edit.DirtyStrips, d => d.StripId == 10 && d.Height == 21);
    }

    [Fact]
    public void Plan_AddParallelTwiceOnSameRange_StacksSecondBranchBelowFirst()
    {
        var plan = Plan(
            AddParallel(ContactAt0, BranchContact) + "," + AddParallel(ContactAt0, BranchContact),
            Snapshot(rung1Height: 14));

        Assert.False(plan.HasErrors);
        var edit = Assert.Single(plan.LadderEdits);
        Assert.Equal(4, edit.InsertedElements.Count);
        Assert.Contains(edit.InsertedElements, e => e.ElementType == (int)VlxOpcode.ContactNo && e.Ys == 11);
        Assert.Contains(edit.InsertedElements, e => e.ElementType == (int)VlxOpcode.ContactNo && e.Ys == 18);
        Assert.Contains(edit.InsertedElements, e => e.ElementType == (int)VlxOpcode.WireVertical && e.Xs == 6 && e.Ys == 4 && e.Dy == 7);
        Assert.Contains(edit.InsertedElements, e => e.ElementType == (int)VlxOpcode.WireVertical && e.Xs == 6 && e.Ys == 11 && e.Dy == 7);
        Assert.Contains(edit.DirtyStrips, d => d.StripId == 10 && d.Height == 28);
    }

    [Fact]
    public void Plan_AddParallelNarrowerThanRange_CompletesRowWithWire()
    {
        SnapshotElement[] compareRung =
        [
            new SnapshotElement(100, 10, (int)VlxOpcode.CompareLt, 0, 4, 13, 1, 0),
            new SnapshotElement(101, 10, 100, 13, 4, 61, 1, 3),
            new SnapshotElement(102, 10, 204, 74, 4, 6, 1, 0),
        ];

        var plan = Plan(
            AddParallel("\"at\":{\"x\":0,\"y\":4},\"expect\":{\"type\":\"compare-lt\"}", BranchContact),
            Snapshot(rung1: compareRung, rung1Height: 14));

        Assert.False(plan.HasErrors);
        var edit = Assert.Single(plan.LadderEdits);
        var join = Assert.Single(edit.InsertedElements, e => e.ElementType == (int)VlxOpcode.WireVertical);
        Assert.Equal(13, join.Xs);
        Assert.Equal(10, join.Dy);

        var contact = Assert.Single(edit.InsertedElements, e => e.ElementType == (int)VlxOpcode.ContactNo);
        Assert.Equal(14, contact.Ys);

        var filler = Assert.Single(edit.InsertedElements, e => e.ElementType == (int)VlxOpcode.WireHorizontal);
        Assert.Equal(6, filler.Xs);
        Assert.Equal(14, filler.Ys);
        Assert.Equal(7, filler.Dx);
        Assert.Contains(edit.DirtyStrips, d => d.StripId == 10 && d.Height == 24);
    }

    [Fact]
    public void Plan_AddParallelWithOccupiedRow_ShiftsLowerElementsAndStretchesVerticals()
    {
        SnapshotElement[] occupied =
        [
            .. DefaultRung1,
            new SnapshotElement(120, 10, 200, 0, 11, 6, 1, 0),
            new SnapshotElement(121, 10, 100, 6, 11, 68, 1, 3),
            new SnapshotElement(122, 10, 101, 74, 4, 1, 7, 1),
        ];

        var plan = Plan(AddParallel(ContactAt0, BranchContact), Snapshot(rung1: occupied, rung1Height: 21));

        Assert.False(plan.HasErrors);
        var edit = Assert.Single(plan.LadderEdits);
        Assert.Contains(edit.ElementChanges, c => c.ElementId == 120 && c.Ys == 18);
        Assert.Contains(edit.ElementChanges, c => c.ElementId == 121 && c.Ys == 18);
        Assert.Contains(edit.ElementChanges, c => c.ElementId == 122 && c.Ys == 4 && c.Dy == 14);
        var contact = Assert.Single(edit.InsertedElements, e => e.ElementType == (int)VlxOpcode.ContactNo);
        Assert.Equal(11, contact.Ys);
        Assert.Contains(edit.DirtyStrips, d => d.StripId == 10 && d.Height == 28);
    }

    [Fact]
    public void Plan_AddParallelOverExistingLowerWire_SplitsTheWireAtTheJoin()
    {
        SnapshotElement[] withLowerWire =
        [
            new SnapshotElement(100, 10, 200, 0, 4, 6, 1, 0),
            new SnapshotElement(101, 10, 100, 6, 4, 68, 1, 3),
            new SnapshotElement(102, 10, 204, 74, 4, 6, 1, 0),
            new SnapshotElement(130, 10, 100, 0, 11, 20, 1, 3),
            new SnapshotElement(131, 10, 101, 6, 4, 1, 7, 1),
        ];

        var plan = Plan(AddParallel(ContactAt0, BranchContact), Snapshot(rung1: withLowerWire, rung1Height: 21));

        Assert.False(plan.HasErrors);
        var edit = Assert.Single(plan.LadderEdits);
        Assert.Contains(edit.ElementChanges, c => c.ElementId == 130 && c.Xs == 0 && c.Ys == 11 && c.Dx == 6);
        Assert.Contains(edit.InsertedElements, e => e.ElementType == (int)VlxOpcode.WireHorizontal && e.Xs == 6 && e.Ys == 11 && e.Dx == 14);
        Assert.Contains(edit.InsertedElements, e => e.ElementType == (int)VlxOpcode.WireVertical && e.Xs == 6 && e.Ys == 11 && e.Dy == 7);
    }

    [Fact]
    public void Plan_AddParallelBranchWiderThanRange_ReportsPrj055()
    {
        const string Wide = """{"type":"compare","kind":"eq","left":"MI 1","right":"2"}""";

        var plan = Plan(AddParallel(ContactAt0, Wide), Snapshot(rung1Height: 14));

        Assert.True(Has(plan, ProjectIssueCodes.ElementEditUnsupported));
    }

    [Fact]
    public void Plan_AddParallelRangeContainingCoil_ReportsPrj055()
    {
        var plan = Plan(
            AddParallel(ContactAt0, BranchContact, "\"until\":{\"x\":74,\"y\":4},\"untilExpect\":{\"type\":\"coil-direct\"},"),
            Snapshot(rung1Height: 14));

        Assert.True(Has(plan, ProjectIssueCodes.ElementEditUnsupported));
    }

    [Fact]
    public void Plan_AddParallelRangeCrossingJunction_ReportsPrj055()
    {
        SnapshotElement[] crossing =
        [
            .. TwoContactsRung,
            new SnapshotElement(140, 10, 101, 10, 4, 1, 7, 2),
        ];

        var plan = Plan(
            AddParallel(ContactAt0, BranchContact, "\"until\":{\"x\":10,\"y\":4},\"untilExpect\":{\"type\":\"contact-no\"},"),
            Snapshot(rung1: crossing, rung1Height: 21));

        Assert.True(Has(plan, ProjectIssueCodes.ElementEditUnsupported));
    }

    [Fact]
    public void Plan_AddParallelUntilTypeMismatch_ReportsPrj054()
    {
        var plan = Plan(
            AddParallel(ContactAt0, BranchContact, "\"until\":{\"x\":0,\"y\":4},\"untilExpect\":{\"type\":\"contact-nc\"},"),
            Snapshot(rung1Height: 14));

        Assert.True(Has(plan, ProjectIssueCodes.ElementNotFound));
    }
}
