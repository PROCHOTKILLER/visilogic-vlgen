using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Tests;

/// <summary>Planning of <c>displays.operations</c> on a hand-built project snapshot (without Jet).</summary>
public sealed class HmiEditPlannerTests
{
    private const string PanelModel = "V350-35-R34";

    private static readonly int[] DirtyPageIds = [1, 2];
    private static readonly int[] CloneIds = [301, 302];
    private static readonly int[] CloneGuids = [1001, 1002];
    private static readonly int[] CloneOrderIndexes = [200, 201];
    private static readonly int[] UpdatedIds = [11, 13];

    // [INTENT AND RATIONALE]
    // Snapshot layout: screen 1 'Glowny' (GUID 500) with elements 10 (two-state text 'Pompa:0/1', variable MB 5), 11 (button,
    // touch MB 7, visibility MB 9), 12 (label), 15 (rectangle), 16 (two-state text without the ':0/:1' pattern), 17 (button, touch MB 12);
    // screen 2 'Drugi' (GUID 501) with element 13 (button, touch MB 7, same address as 11 but on another screen).
    private static SnapshotHmiElement Element(
        int id,
        int display,
        int type,
        int varType,
        int xs,
        int ys,
        int dx,
        int dy,
        string text = "",
        int touch = -1,
        int visible = -1,
        int varOprndType = 0,
        int varOprndAddr = -1,
        byte[]? binary = null) =>
        new(id, display, 600 + id, type, varType, xs, ys, dx, dy, text, HmiCodes.DefaultFont, 0, HmiColors.LightSteelBlue, 0, HmiColors.LightSteelBlue, 0, touch, visible, varOprndType, varOprndAddr, binary);

    private static ProjectSnapshot Snapshot(bool freeSlot = true) => new()
    {
        WrittenOperands = new HashSet<(int Type, int Address)>(),
        MaxStripId = 100,
        MaxElementId = 500,
        MaxRiseFallId = 10,
        MaxFuncId = 7,
        MaxHmiElementId = 300,
        MaxPageId = 4,
        MaxTrendId = 2,
        MaxGuid = 1000,
        Pt58Length = 24,
        Pages = [new SnapshotPage(1, "Glowny", 500, 1) { ElementCount = 6 }, new SnapshotPage(2, "Drugi", 501, 1) { ElementCount = 1 }],
        HmiElements =
        [
            Element(10, 1, 5, 2, 10, 20, 60, 30, varOprndType: 1, varOprndAddr: 5, binary: HmiPropertyBag.BuildBinaryText("Pompa:0", 0, 7, "Pompa:1", 7, 0)),
            Element(11, 1, 11, 0, 10, 60, 80, 24, text: "Start\0", touch: 7, visible: 9),
            Element(12, 1, 4, 0, 10, 100, 100, 16, text: "Tytul"),
            Element(13, 2, 11, 0, 10, 10, 80, 24, text: "Dalej", touch: 7),
            Element(15, 1, 1, 0, 0, 0, 20, 20),
            Element(16, 1, 5, 2, 10, 140, 60, 30, varOprndType: 1, varOprndAddr: 6, binary: HmiPropertyBag.BuildBinaryText("STOP", 0, 7, "PRACA", 7, 0)),
            Element(17, 1, 11, 0, 150, 60, 60, 24, text: "Inny", touch: 12),
        ],
        HmiOperands =
        [
            new SnapshotHmiOperand(10, 1, 5, 1),
            new SnapshotHmiOperand(11, 1, 7, 2),
            new SnapshotHmiOperand(11, 1, 9, 5),
            new SnapshotHmiOperand(13, 1, 7, 2),
            new SnapshotHmiOperand(16, 1, 6, 1),
            new SnapshotHmiOperand(17, 1, 12, 2),
        ],
        HasFreeDluSlot = freeSlot,
    };

    private static ProjectPlan Plan(string operations, ProjectSnapshot? snapshot = null, string? panelModel = null)
    {
        var manifest = ProjectManifest.Parse($$$"""{"displays":{"operations":[{{{operations}}}]}}""").Resolve(AppContext.BaseDirectory);
        return ProjectPlanner.Plan(manifest, snapshot ?? Snapshot(), new ProjectPlanOptions(CanCreateFunctions: true, IsTemplateMode: false, PanelModel: panelModel));
    }

    private static bool Has(ProjectPlan plan, string code) => plan.Issues.Any(i => i.Code == code);

    private static PlannedHmiElementUpdate UpdateOf(ProjectPlan plan, int elementId) =>
        Assert.Single(plan.HmiEdits!.Updates, u => u.ElementId == elementId);

    private static int Int(PlannedHmiElementUpdate update, string column) => (int)update.Columns[column]!;

    private static string BagText(PlannedHmiElementUpdate update, string key) =>
        HmiPropertyBag.Parse((byte[])update.Columns["Binary"]!).First(e => e.Name == key).TextValue!;

    // --- relabel ---

    [Fact]
    public void Plan_RelabelButton_UpdatesTextColumnAndMarksPageDirty()
    {
        var plan = Plan("""{"op":"relabel","element":11,"expect":{"type":"button","text":"Start"},"text":"Uruchom"}""");

        Assert.False(plan.HasErrors);
        var update = UpdateOf(plan, 11);
        Assert.Equal("Uruchom", update.Columns["Text"]);
        Assert.Single(update.Columns);
        Assert.Equal(611, update.Guid);
        var page = Assert.Single(plan.HmiEdits!.DirtyPages);
        Assert.Equal(new PlannedDirtyPage(1, 500), page);
        Assert.Equal(1, plan.Stats.HmiElementsEdited);
    }

    [Fact]
    public void Plan_RelabelToSameText_ProducesNoEdits()
    {
        var plan = Plan("""{"op":"relabel","element":12,"expect":{"text":"Tytul"},"text":"Tytul"}""");

        Assert.False(plan.HasErrors);
        Assert.Null(plan.HmiEdits);
        Assert.Equal(0, plan.Stats.HmiElementsEdited);
    }

    [Fact]
    public void Plan_RelabelBinaryText_RewritesBagWithStatePattern()
    {
        var plan = Plan("""{"op":"relabel","element":10,"expect":{"type":"binary-text","text":"Pompa","operand":"MB 5"},"text":"Silnik"}""");

        Assert.False(plan.HasErrors);
        var update = UpdateOf(plan, 10);
        Assert.Equal("Silnik:0", BagText(update, "txt_1"));
        Assert.Equal("Silnik:1", BagText(update, "txt_2"));
        Assert.Equal("Silnik:0", BagText(update, "drawingtext_txt"));
    }

    [Fact]
    public void Plan_RelabelBinaryTextWithExactTexts_WritesThemVerbatim()
    {
        var plan = Plan("""{"op":"relabel","element":16,"expect":{"texts":["STOP","PRACA"]},"texts":["WYL","WL"]}""");

        Assert.False(plan.HasErrors);
        var update = UpdateOf(plan, 16);
        Assert.Equal("WYL", BagText(update, "txt_1"));
        Assert.Equal("WL", BagText(update, "txt_2"));
    }

    [Fact]
    public void Plan_RelabelBinaryTextWithoutStatePattern_RequiresTexts()
    {
        var plan = Plan("""{"op":"relabel","element":16,"expect":{"texts":["STOP","PRACA"]},"text":"Silnik"}""");

        Assert.True(Has(plan, ProjectIssueCodes.HmiOperationUnsupported));
        Assert.Null(plan.HmiEdits);
    }

    [Fact]
    public void Plan_RelabelRectangle_IsUnsupported()
    {
        var plan = Plan("""{"op":"relabel","element":15,"expect":{"type":"rectangle"},"text":"X"}""");

        Assert.True(Has(plan, ProjectIssueCodes.HmiOperationUnsupported));
    }

    // --- expect and targets ---

    [Fact]
    public void Plan_ExpectMismatch_IsErrorListingAllDifferences()
    {
        var plan = Plan("""{"op":"relabel","element":11,"expect":{"type":"label","text":"Inny","x":99},"text":"Uruchom"}""");

        Assert.True(plan.HasErrors);
        var issue = Assert.Single(plan.Issues, i => i.Code == ProjectIssueCodes.HmiExpectMismatch);
        Assert.Contains("type", issue.Message, StringComparison.Ordinal);
        Assert.Contains("text", issue.Message, StringComparison.Ordinal);
        Assert.Contains("x: expected 99", issue.Message, StringComparison.Ordinal);
        Assert.Null(plan.HmiEdits);
    }

    [Fact]
    public void Plan_ExpectDisplayByNameAndId_AreBothAccepted()
    {
        var plan = Plan("""
            {"op":"move","element":11,"expect":{"display":"glowny"},"x":20,"y":60},
            {"op":"move","element":12,"expect":{"display":"1"},"x":20,"y":100}
            """);

        Assert.False(plan.HasErrors);
        Assert.Equal(2, plan.HmiEdits!.Updates.Count);
    }

    [Fact]
    public void Plan_MissingElement_IsTargetNotFound()
    {
        var plan = Plan("""{"op":"remove","element":999,"expect":{"x":1}}""");

        Assert.True(Has(plan, ProjectIssueCodes.HmiTargetNotFound));
    }

    [Fact]
    public void Plan_UnknownAlias_IsAliasInvalid()
    {
        var plan = Plan("""{"op":"relabel","element":"@brak","text":"X"}""");

        Assert.True(Has(plan, ProjectIssueCodes.HmiAliasInvalid));
    }

    // --- rebind and mirror columns ---

    [Fact]
    public void Plan_RebindVariable_SetsMirrorColumnsAndOperandRow()
    {
        var plan = Plan("""{"op":"rebind","element":10,"expect":{"operand":"MB 5"},"operand":"MI 7"}""");

        Assert.False(plan.HasErrors);
        var update = UpdateOf(plan, 10);
        Assert.Equal(3, Int(update, "VarOprndType"));
        Assert.Equal(7, Int(update, "VarOprndAddr"));
        var set = Assert.Single(update.OperandSets);
        Assert.Equal(new PlannedHmiOperandSet(1, 3, 7), set);
    }

    [Fact]
    public void Plan_RebindVariableOfButton_IsUnsupported()
    {
        var plan = Plan("""{"op":"rebind","element":11,"expect":{"type":"button"},"operand":"MB 30"}""");

        Assert.True(Has(plan, ProjectIssueCodes.HmiOperationUnsupported));
    }

    [Fact]
    public void Plan_RebindTouch_RecomputesTouchMirrorFromOperandRow()
    {
        var plan = Plan("""{"op":"rebind","element":11,"expect":{"type":"button"},"purpose":"touch","operand":"MB 8"}""");

        Assert.False(plan.HasErrors);
        var update = UpdateOf(plan, 11);
        Assert.Equal(8, Int(update, "TouchOprndAddr"));
        Assert.Equal(new PlannedHmiOperandSet(2, 1, 8), Assert.Single(update.OperandSets));
        Assert.False(update.Columns.ContainsKey("VisibleOpAddr"));
    }

    [Fact]
    public void Plan_RebindTouchToNonMb_IsError()
    {
        var plan = Plan("""{"op":"rebind","element":11,"expect":{"type":"button"},"purpose":"touch","operand":"MI 8"}""");

        Assert.True(Has(plan, ProjectIssueCodes.TouchNotMb));
    }

    [Fact]
    public void Plan_RebindTouchOnElementWithoutTouch_IsUnsupported()
    {
        var plan = Plan("""{"op":"rebind","element":10,"expect":{"type":"binary-text"},"purpose":"touch","operand":"MB 8"}""");

        Assert.True(Has(plan, ProjectIssueCodes.HmiOperationUnsupported));
    }

    [Fact]
    public void Plan_RebindTouchToAddressUsedOnSameDisplay_IsCollision()
    {
        var plan = Plan("""{"op":"rebind","element":11,"expect":{"type":"button"},"purpose":"touch","operand":"MB 12"}""");

        Assert.True(Has(plan, ProjectIssueCodes.HmiTouchCollision));
    }

    [Fact]
    public void Plan_RebindTouchToAddressUsedOnOtherDisplay_IsAllowed()
    {
        // [INTENT AND RATIONALE]
        // MB 12 is the touch of element 17 on screen 1; element 13 is on screen 2, so this is not a collision.
        var plan = Plan("""{"op":"rebind","element":13,"expect":{"type":"button"},"purpose":"touch","operand":"MB 12"}""");

        Assert.False(Has(plan, ProjectIssueCodes.HmiTouchCollision));
        Assert.Equal(12, Int(UpdateOf(plan, 13), "TouchOprndAddr"));
    }

    [Fact]
    public void Plan_RebindVisibleNone_RemovesOperandAndResetsMirror()
    {
        var plan = Plan("""{"op":"rebind","element":11,"expect":{"type":"button"},"purpose":"visible","operand":"none"}""");

        Assert.False(plan.HasErrors);
        var update = UpdateOf(plan, 11);
        Assert.Equal(-1, Int(update, "VisibleOpAddr"));
        Assert.Equal(new PlannedHmiOperandSet(5, null, null), Assert.Single(update.OperandSets));
    }

    [Fact]
    public void Plan_RebindVisibleWithNameAndMb_SetsOperandTextAndMirror()
    {
        var plan = Plan("""{"op":"rebind","element":12,"expect":{"type":"label"},"purpose":"visible","operand":"MB 40","name":"Nowy tytul"}""");

        Assert.False(plan.HasErrors);
        var update = UpdateOf(plan, 12);
        Assert.Equal(40, Int(update, "VisibleOpAddr"));
        Assert.Equal("Nowy tytul", update.Columns["Text"]);
        Assert.Equal(new PlannedHmiOperandSet(5, 1, 40), Assert.Single(update.OperandSets));
    }

    // --- geometry and style ---

    [Fact]
    public void Plan_Move_UpdatesOnlyPositionColumns()
    {
        var plan = Plan("""{"op":"move","element":12,"expect":{"x":10,"y":100,"w":100,"h":16},"x":30,"y":110}""", panelModel: PanelModel);

        Assert.False(plan.HasErrors);
        var update = UpdateOf(plan, 12);
        Assert.Equal(30, Int(update, "Xs"));
        Assert.Equal(110, Int(update, "Ys"));
        Assert.Equal(2, update.Columns.Count);
    }

    [Fact]
    public void Plan_MoveOutsideKnownPanel_IsGeometryError()
    {
        var plan = Plan("""{"op":"move","element":11,"expect":{"type":"button"},"x":300,"y":60}""", panelModel: PanelModel);

        Assert.True(Has(plan, ProjectIssueCodes.HmiGeometryOutOfScreen));
    }

    [Fact]
    public void Plan_MoveWithUnknownPanel_WarnsAndSkipsGeometryCheck()
    {
        var plan = Plan("""{"op":"move","element":11,"expect":{"type":"button"},"x":300,"y":60}""");

        Assert.False(plan.HasErrors);
        Assert.True(Has(plan, ProjectIssueCodes.PanelScreenNotChecked));
        Assert.Equal(300, Int(UpdateOf(plan, 11), "Xs"));
    }

    [Fact]
    public void Plan_Resize_UpdatesSizeColumns()
    {
        var plan = Plan("""{"op":"resize","element":12,"expect":{"w":100},"w":120,"h":18}""", panelModel: PanelModel);

        Assert.False(plan.HasErrors);
        var update = UpdateOf(plan, 12);
        Assert.Equal(120, Int(update, "Dx"));
        Assert.Equal(18, Int(update, "Dy"));
    }

    [Fact]
    public void Plan_StyleFontOnBinaryText_UpdatesColumnAndBag()
    {
        Assert.True(HmiFonts.TryParse("Large", out var large));

        var plan = Plan("""{"op":"style","element":10,"expect":{"type":"binary-text"},"font":"Large","flat3D":2}""");

        Assert.False(plan.HasErrors);
        var update = UpdateOf(plan, 10);
        Assert.Equal(large, Int(update, "FontNumber"));
        Assert.Equal(2, Int(update, "Flat3D"));
        var entry = HmiPropertyBag.Parse((byte[])update.Columns["Binary"]!).First(e => e.Name == "drawingtext_fontnumber");
        Assert.Equal(large, entry.IntValue);
    }

    [Fact]
    public void Plan_StyleColorsOnLabel_SetsForeAndBack()
    {
        // [INTENT AND RATIONALE]
        // The snapshot has ColorFore 0 (= Red), so the test uses a color different from the initial state.
        var plan = Plan("""{"op":"style","element":12,"expect":{"type":"label"},"color":"White","background":"Black"}""");

        Assert.False(plan.HasErrors);
        var update = UpdateOf(plan, 12);
        Assert.True(HmiColors.TryParse("White", out var white));
        Assert.True(HmiColors.TryParse("Black", out var black));
        Assert.Equal(white, Int(update, "ColorFore"));
        Assert.Equal(black, Int(update, "ColorBack"));
    }

    [Fact]
    public void Plan_StyleBackgroundOnButton_AlternatesTouchBackground()
    {
        var plan = Plan("""{"op":"style","element":11,"expect":{"type":"button"},"background":"Black"}""");

        Assert.False(plan.HasErrors);
        var update = UpdateOf(plan, 11);
        Assert.Equal(HmiColors.Black, Int(update, "ColorBack"));
        Assert.Equal(HmiColors.ButtonBlue, Int(update, "ColorBackTouch"));
    }

    [Fact]
    public void Plan_StyleColorOnVariable_IsUnsupported()
    {
        var plan = Plan("""{"op":"style","element":10,"expect":{"type":"binary-text"},"color":"Red"}""");

        Assert.True(Has(plan, ProjectIssueCodes.HmiOperationUnsupported));
    }

    // --- remove ---

    [Fact]
    public void Plan_Remove_PlansRemovalAndMarksPageDirty()
    {
        var plan = Plan("""{"op":"remove","element":12,"expect":{"type":"label","text":"Tytul"}}""");

        Assert.False(plan.HasErrors);
        Assert.Equal(new PlannedHmiRemoval(12, 612, 1), Assert.Single(plan.HmiEdits!.Removals));
        Assert.Equal(1, plan.Stats.HmiElementsRemoved);
        Assert.Equal(1, Assert.Single(plan.HmiEdits.DirtyPages).PageId);
    }

    [Fact]
    public void Plan_RemoveWithoutFreeDluSlot_IsError()
    {
        var plan = Plan("""{"op":"remove","element":12,"expect":{"type":"label"}}""", Snapshot(freeSlot: false));

        Assert.True(Has(plan, ProjectIssueCodes.HmiNoFreeDluSlot));
        Assert.Null(plan.HmiEdits);
    }

    [Fact]
    public void Plan_OperationOnRemovedElement_IsError()
    {
        var plan = Plan("""
            {"op":"remove","element":12,"expect":{"type":"label"}},
            {"op":"relabel","element":12,"expect":{"text":"Tytul"},"text":"X"}
            """);

        Assert.True(Has(plan, ProjectIssueCodes.HmiElementRemoved));
    }

    // --- clone ---

    [Fact]
    public void Plan_CloneButton_AssignsNewIdGuidAndOwnTouch()
    {
        var plan = Plan("""{"op":"clone","element":11,"expect":{"type":"button","text":"Start"},"x":100,"y":60,"touchOperand":"MB 20"}""", panelModel: PanelModel);

        Assert.False(plan.HasErrors);
        var clone = Assert.Single(plan.HmiEdits!.Clones);
        Assert.Equal(11, clone.SourceId);
        Assert.Equal(611, clone.SourceGuid);
        Assert.Equal(301, clone.NewId);
        Assert.Equal(1001, clone.NewGuid);
        Assert.Equal(301, (int)clone.Overrides["ID"]!);
        Assert.Equal(1001, (int)clone.Overrides["GUID"]!);
        Assert.Equal(-1, (int)clone.Overrides["GroupID"]!);
        Assert.Equal(-1, (int)clone.Overrides["DownLoadDirtyBit"]!);
        Assert.Equal(200, (int)clone.Overrides["OrderIndex"]!);
        Assert.Equal(100, (int)clone.Overrides["Xs"]!);
        Assert.Equal("Start", clone.Overrides["Text"]);
        Assert.Equal(20, (int)clone.Overrides["TouchOprndAddr"]!);
        Assert.Contains(clone.Operands, o => o.Purpose == 2 && o.Address == 20 && o.ElementId == 301);
        Assert.Contains(clone.Operands, o => o.Purpose == 5 && o.Address == 9);
        Assert.Equal(1, plan.Stats.HmiElementsCloned);
        Assert.Equal(0, plan.Stats.HmiElementsEdited);
    }

    [Fact]
    public void Plan_CloneButtonWithoutOwnTouch_IsTouchCollision()
    {
        var plan = Plan("""{"op":"clone","element":11,"expect":{"type":"button"},"x":100,"y":60}""", panelModel: PanelModel);

        Assert.True(Has(plan, ProjectIssueCodes.HmiTouchCollision));
    }

    [Fact]
    public void Plan_CloneLabelWithTouchOperand_IsUnsupported()
    {
        var plan = Plan("""{"op":"clone","element":12,"expect":{"type":"label"},"x":10,"y":120,"touchOperand":"MB 20"}""", panelModel: PanelModel);

        Assert.True(Has(plan, ProjectIssueCodes.HmiOperationUnsupported));
    }

    [Fact]
    public void Plan_CloneOutsidePanel_IsGeometryError()
    {
        var plan = Plan("""{"op":"clone","element":12,"expect":{"type":"label"},"x":300,"y":120}""", panelModel: PanelModel);

        Assert.True(Has(plan, ProjectIssueCodes.HmiGeometryOutOfScreen));
    }

    [Fact]
    public void Plan_CloneThenRelabelByAlias_AppliesEditToClone()
    {
        var plan = Plan("""
            {"op":"clone","element":12,"expect":{"type":"label","text":"Tytul"},"x":10,"y":140,"alias":"kopia"},
            {"op":"relabel","element":"@kopia","text":"Kopia"}
            """, panelModel: PanelModel);

        Assert.False(plan.HasErrors);
        var clone = Assert.Single(plan.HmiEdits!.Clones);
        Assert.Equal("Kopia", clone.Overrides["Text"]);
        Assert.Equal(140, (int)clone.Overrides["Ys"]!);
        Assert.Empty(plan.HmiEdits.Updates);
        Assert.Equal(1, Assert.Single(plan.HmiEdits.DirtyPages).PageId);
    }

    [Fact]
    public void Plan_TwoClones_GetConsecutiveIdsGuidsAndOrderIndexes()
    {
        var plan = Plan("""
            {"op":"clone","element":12,"expect":{"type":"label"},"x":10,"y":120},
            {"op":"clone","element":12,"expect":{"type":"label"},"x":10,"y":140}
            """, panelModel: PanelModel);

        Assert.False(plan.HasErrors);
        Assert.Equal(CloneIds, plan.HmiEdits!.Clones.Select(c => c.NewId).ToArray());
        Assert.Equal(CloneGuids, plan.HmiEdits.Clones.Select(c => c.NewGuid).ToArray());
        Assert.Equal(CloneOrderIndexes, plan.HmiEdits.Clones.Select(c => (int)c.Overrides["OrderIndex"]!).ToArray());
    }

    [Fact]
    public void Plan_CloneToOtherDisplay_MarksOnlyTargetPageDirty()
    {
        var plan = Plan("""{"op":"clone","element":12,"expect":{"type":"label"},"display":"Drugi","x":10,"y":50}""", panelModel: PanelModel);

        Assert.False(plan.HasErrors);
        var clone = Assert.Single(plan.HmiEdits!.Clones);
        Assert.Equal(2, clone.DisplayId);
        Assert.Equal(2, (int)clone.Overrides["DisplayID"]!);
        Assert.Equal(new PlannedDirtyPage(2, 501), Assert.Single(plan.HmiEdits.DirtyPages));
    }

    [Fact]
    public void Plan_CloneOfClone_IsUnsupported()
    {
        var plan = Plan("""
            {"op":"clone","element":12,"expect":{"type":"label"},"x":10,"y":120,"alias":"a"},
            {"op":"clone","element":"@a","x":10,"y":140}
            """, panelModel: PanelModel);

        Assert.True(Has(plan, ProjectIssueCodes.HmiOperationUnsupported));
    }

    // --- rename-display ---

    [Fact]
    public void Plan_RenameDisplay_PlansRenameAndDirtyPage()
    {
        var plan = Plan("""{"op":"rename-display","display":"Glowny","expect":{"name":"Glowny"},"name":"Panel glowny"}""");

        Assert.False(plan.HasErrors);
        Assert.Equal(new PlannedDisplayRename(1, "Panel glowny"), Assert.Single(plan.HmiEdits!.Renames));
        Assert.Equal(new PlannedDirtyPage(1, 500), Assert.Single(plan.HmiEdits.DirtyPages));
        Assert.Equal(1, plan.Stats.DisplaysRenamed);
    }

    [Fact]
    public void Plan_RenameDisplayToTakenName_IsInvalidName()
    {
        var plan = Plan("""{"op":"rename-display","display":"Glowny","expect":{"name":"Glowny"},"name":"drugi"}""");

        Assert.True(Has(plan, ProjectIssueCodes.HmiDisplayNameInvalid));
    }

    [Fact]
    public void Plan_RenameDisplayTooLong_IsInvalidName()
    {
        var longName = new string('x', 51);

        var plan = Plan($$$"""{"op":"rename-display","display":"Glowny","expect":{"name":"Glowny"},"name":"{{{longName}}}"}""");

        Assert.True(Has(plan, ProjectIssueCodes.HmiDisplayNameInvalid));
    }

    [Fact]
    public void Plan_RenameDisplayWithWrongExpect_IsExpectMismatch()
    {
        var plan = Plan("""{"op":"rename-display","display":"Glowny","expect":{"name":"Inny"},"name":"Nowy"}""");

        Assert.True(Has(plan, ProjectIssueCodes.HmiExpectMismatch));
    }

    [Fact]
    public void Plan_RenameUnknownDisplay_IsTargetNotFound()
    {
        var plan = Plan("""{"op":"rename-display","display":"Brak","expect":{"name":"Brak"},"name":"Nowy"}""");

        Assert.True(Has(plan, ProjectIssueCodes.HmiTargetNotFound));
    }

    // --- combined ---

    [Fact]
    public void Plan_EditsOnTwoDisplays_MarkBothPagesDirtyInOrder()
    {
        var plan = Plan("""
            {"op":"relabel","element":13,"expect":{"text":"Dalej"},"text":"Wroc"},
            {"op":"relabel","element":11,"expect":{"text":"Start"},"text":"Stop"}
            """);

        Assert.False(plan.HasErrors);
        Assert.Equal(DirtyPageIds, plan.HmiEdits!.DirtyPages.Select(p => p.PageId).ToArray());
        Assert.Equal(UpdatedIds, plan.HmiEdits.Updates.Select(u => u.ElementId).ToArray());
        Assert.Equal(2, plan.Stats.HmiElementsEdited);
    }

    [Fact]
    public void Plan_MultipleOperationsOnOneElement_MergeIntoSingleUpdate()
    {
        var plan = Plan("""
            {"op":"relabel","element":12,"expect":{"text":"Tytul"},"text":"Nowy"},
            {"op":"move","element":12,"expect":{"text":"Tytul"},"x":40,"y":100}
            """, panelModel: PanelModel);

        Assert.False(plan.HasErrors);
        var update = UpdateOf(plan, 12);
        Assert.Equal("Nowy", update.Columns["Text"]);
        Assert.Equal(40, Int(update, "Xs"));
    }

    [Fact]
    public void Plan_WithoutOperations_HasNoHmiEdits()
    {
        var manifest = ProjectManifest.Parse("""{"operands":[{"address":"MB 100","description":"Nowy"}]}""").Resolve(AppContext.BaseDirectory);

        var plan = ProjectPlanner.Plan(manifest, Snapshot());

        Assert.Null(plan.HmiEdits);
        Assert.Equal(0, plan.Stats.HmiElementsEdited);
        Assert.Equal(0, plan.Stats.HmiElementsRemoved);
        Assert.Equal(0, plan.Stats.HmiElementsCloned);
        Assert.Equal(0, plan.Stats.DisplaysRenamed);
    }

    [Fact]
    public void Plan_ErrorInOneOperation_KeepsRemainingOperationsPlanned()
    {
        var plan = Plan("""
            {"op":"remove","element":999,"expect":{"x":1}},
            {"op":"relabel","element":12,"expect":{"text":"Tytul"},"text":"Nowy"}
            """);

        Assert.True(plan.HasErrors);
        Assert.Contains(plan.Issues, i => i.Severity == ToolIssueSeverity.Error && i.Code == ProjectIssueCodes.HmiTargetNotFound);
        Assert.Equal(12, Assert.Single(plan.HmiEdits!.Updates).ElementId);
    }
}
