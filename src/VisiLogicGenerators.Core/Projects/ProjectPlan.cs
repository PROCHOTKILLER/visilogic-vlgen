using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Change in <c>LdrOperands</c>: a new operand (<see cref="IsNew"/>) or an update of the description and power-up value of an existing one.</summary>
/// <param name="Description">New description; null = the description of an existing operand is not changed.</param>
/// <param name="PowerUp">New initial value; null = no change.</param>
public sealed record PlannedOperandChange(
    int Type,
    int Address,
    int AddressingType,
    string? Description,
    decimal? PowerUp,
    int EnablePowerUp,
    int FormatView,
    bool IsNew);

/// <summary>Edge binding (contact 202/203) of an element in the <c>RiseFallTbl</c> table.</summary>
public sealed record PlannedRiseFall(int RiseFallId, int ElementId, int StripId, int Index);

/// <summary>Project rung: an ordinary rung or the Return Strip of a new function.</summary>
public sealed record PlannedProjectStrip(
    int StripId,
    int FuncId,
    int SeqNum,
    string Comment,
    bool IsReturn,
    int Height,
    IReadOnlyList<PlannedElement> Elements,
    IReadOnlyList<PlannedRiseFall> RiseFalls);

/// <summary>Project function: a new one (<see cref="IsNew"/>, with DLU GUIDs) or an existing one with appended rungs.</summary>
/// <param name="RemovedStripIds">Empty template rungs (<c>StripID</c>) to remove before appending the new ones; null = none (<c>--template</c> mode only).</param>
public sealed record PlannedFunction(
    int FuncId,
    string Name,
    bool IsNew,
    int Guid,
    int DataGuid,
    IReadOnlyList<PlannedProjectStrip> Strips,
    IReadOnlyList<int>? RemovedStripIds = null);

/// <summary>Trend curve (<c>Curves</c>).</summary>
public sealed record PlannedCurve(int CurveId, int LinkAddress, int Min, int Max, string Name, int Color);

/// <summary>
/// Trend (<c>Trends</c>) with its curves; <see cref="EraseHistoryAddress"/> is the MB bit that erases the history (column <c>EraseHistoryOpAddress</c>),
/// and <see cref="DescriptionOperandType"/>/<see cref="DescriptionOperandAddress"/> is the MI description operand (3 and the address) or 0/0.
/// </summary>
public sealed record PlannedTrend(
    int TrendId,
    string Name,
    int SamplingInterval,
    int HistoryPoints,
    int EraseHistoryAddress,
    IReadOnlyList<PlannedCurve> Curves,
    int DescriptionOperandType,
    int DescriptionOperandAddress);

/// <summary>New comment of an existing rung.</summary>
public sealed record PlannedStripComment(int StripId, string Comment);

/// <summary>Change of the type and/or geometry of an existing element (<c>ElmntType</c>, <c>Xs</c>, <c>Ys</c>, <c>Dx</c>, <c>Dy</c>); unchanged fields carry the current values of the element.</summary>
public sealed record PlannedElementChange(int ElementId, int Type, int Xs, int Ys, int Dx, int Dy);

/// <summary>Change of the operand of an existing element binding (key: element, <c>OprndInIdx</c>, <c>OprndOutIdx</c>).</summary>
public sealed record PlannedBindingChange(int ElementId, int InIdx, int OutIdx, int Type, int Address);

/// <summary>New <c>Index</c> value of an existing <c>RiseFallTbl</c> row.</summary>
public sealed record PlannedRiseFallIndex(int RiseFallId, int Index);

/// <summary>Rung to be marked as requiring compilation; <see cref="ClearCaches"/> also clears the cached blobs of the rung, and <see cref="Height"/> (when given) goes to <c>LdrStrips.Height</c>.</summary>
public sealed record PlannedDirtyStrip(int StripId, bool ClearCaches, int? Height = null);

/// <summary>Ladder changes of one existing subroutine (delete, insert, replace, comments, element edits).</summary>
/// <param name="DeletedStrips">Rungs to delete (with their elements, bindings and edges).</param>
/// <param name="NewStrips">New rungs (insert) with a temporary SeqNum.</param>
/// <param name="ReplacedStrips">Replaced rungs: existing <c>StripId</c>, new elements.</param>
/// <param name="DeletedElements">Elements to delete together with their bindings and edges.</param>
/// <param name="FinalOrder">All <c>StripID</c> values of the function in the target order, the Return Strip last.</param>
public sealed record PlannedLadderEdit(
    int FuncId,
    string Name,
    IReadOnlyList<int> DeletedStrips,
    IReadOnlyList<PlannedProjectStrip> NewStrips,
    IReadOnlyList<PlannedProjectStrip> ReplacedStrips,
    IReadOnlyList<PlannedStripComment> Comments,
    IReadOnlyList<int> DeletedElements,
    IReadOnlyList<PlannedElement> InsertedElements,
    IReadOnlyList<PlannedElementChange> ElementChanges,
    IReadOnlyList<PlannedBindingChange> BindingChanges,
    IReadOnlyList<PlannedRiseFall> RiseFallsAdded,
    IReadOnlyList<PlannedRiseFallIndex> RiseFallIndexes,
    IReadOnlyList<PlannedDirtyStrip> DirtyStrips,
    IReadOnlyList<int> FinalOrder);

/// <summary>Transfer of a rung between subroutines: <c>LdrStrips.FuncID</c> changes from <see cref="FromFuncId"/> to <see cref="ToFuncId"/>, done before the order in <see cref="PlannedLadderEdit.FinalOrder"/> is applied.</summary>
public sealed record PlannedStripTransfer(int StripId, int FromFuncId, int ToFuncId);

/// <summary>New <c>HW_Elements</c> row; the PNP texts come from the ini file of the element (after trimming).</summary>
public sealed record PlannedHwElement(int ElementId, int GeneralType, string Model, int RailIndex, int Position, string InputsPnp, string OutputsPnp);

/// <summary>New <c>HW_Elements_Operands</c> row (plain I/O: IOID -1; Memory Linked channel slot: the IOID of the channel).</summary>
public sealed record PlannedHwOperandRow(
    int ElementId,
    int IoId,
    int IoGeneralType,
    int IoType,
    int IoGeneralIndex,
    int OperandIndex,
    int OperandType,
    int Address,
    int NetworkId,
    int FilterType,
    int Units);

/// <summary>Removal of <c>HW_Elements_Operands</c> rows: all rows of an element (<see cref="IoId"/> null) or of one channel (<c>IOID</c>).</summary>
public sealed record PlannedHwOperandRemoval(int ElementId, int? IoId);

/// <summary>
/// Hardware changes: the write order is removal of operand rows, removal of elements, insertion of elements, insertion of
/// operand rows, and removal of <c>LdrOperands</c> rows of types 9/10 outside the new set of physical inputs and outputs.
/// </summary>
/// <param name="RemovedOperandRows"><c>HW_Elements_Operands</c> rows to remove.</param>
/// <param name="RemovedElementIds"><c>HW_Elements</c> elements to remove (their operand rows are in <paramref name="RemovedOperandRows"/>).</param>
/// <param name="InsertedElements">New elements in numbering order.</param>
/// <param name="InsertedOperandRows">New operand rows.</param>
/// <param name="RemovedLdrOperands">Operands (type 9 or 10, address) to remove from <c>LdrOperands</c>.</param>
public sealed record PlannedHardware(
    IReadOnlyList<PlannedHwOperandRemoval> RemovedOperandRows,
    IReadOnlyList<int> RemovedElementIds,
    IReadOnlyList<PlannedHwElement> InsertedElements,
    IReadOnlyList<PlannedHwOperandRow> InsertedOperandRows,
    IReadOnlyList<(int Type, int Address)> RemovedLdrOperands)
{
    /// <summary>Whether the plan changes no hardware table.</summary>
    public bool IsEmpty =>
        RemovedOperandRows.Count == 0 && RemovedElementIds.Count == 0 && InsertedElements.Count == 0 && InsertedOperandRows.Count == 0 && RemovedLdrOperands.Count == 0;
}

/// <summary>Change of the <c>HMI_Operands</c> row of an element with purpose <paramref name="Purpose"/>: a null <c>Type</c> removes the row, otherwise the row replaces the previous one.</summary>
public sealed record PlannedHmiOperandSet(int Purpose, int? Type, int? Address);

/// <summary>
/// Update of an existing HMI element: <paramref name="Columns"/> holds only the changed columns (column name, int, string or byte[] value);
/// the writer also always sets the dirty bit of the element and marks its DLU for recompilation.
/// </summary>
public sealed record PlannedHmiElementUpdate(
    int ElementId,
    int Guid,
    int DisplayId,
    IReadOnlyDictionary<string, object?> Columns,
    IReadOnlyList<PlannedHmiOperandSet> OperandSets);

/// <summary>Removal of an HMI element: its operand and image rows, the element, and release of the DLU slot (the <c>Guid</c> stays as free).</summary>
public sealed record PlannedHmiRemoval(int ElementId, int Guid, int DisplayId);

/// <summary>
/// Clone of an HMI element: a copy of the whole source <c>HMI_Elements</c> row with the <paramref name="Overrides"/>, a copy of the source DLU row
/// under the new <paramref name="NewGuid"/>, and the <paramref name="Operands"/> rows (the target ones, already after the touch change).
/// </summary>
public sealed record PlannedHmiClone(
    int SourceId,
    int SourceGuid,
    int NewId,
    int NewGuid,
    int DisplayId,
    IReadOnlyDictionary<string, object?> Overrides,
    IReadOnlyList<PlannedHmiOperand> Operands);

/// <summary>Rename of an existing screen: <c>Pages.Description</c> and the description of the page operand (<c>LdrOperands</c> type 30).</summary>
public sealed record PlannedDisplayRename(int PageId, string Name);

/// <summary>Screen marked as requiring compilation (<c>Pages.DownLoadDirtyBit</c> and the DLU with <c>Pages.GUID</c>).</summary>
public sealed record PlannedDirtyPage(int PageId, int PageGuid);

/// <summary>Changes of existing HMI screens collected from <c>displays.operations</c>; the writer executes them in this order: removals, clones, updates, names, screen dirty bits.</summary>
public sealed record PlannedHmiEdits(
    IReadOnlyList<PlannedHmiRemoval> Removals,
    IReadOnlyList<PlannedHmiClone> Clones,
    IReadOnlyList<PlannedHmiElementUpdate> Updates,
    IReadOnlyList<PlannedDisplayRename> Renames,
    IReadOnlyList<PlannedDirtyPage> DirtyPages)
{
    /// <summary>Whether the plan changes no screen and no HMI element.</summary>
    public bool IsEmpty => Removals.Count == 0 && Clones.Count == 0 && Updates.Count == 0 && Renames.Count == 0 && DirtyPages.Count == 0;
}

/// <summary>Plan statistics printed in the command summary.</summary>
public sealed record ProjectPlanStats(
    int OperandsAdded,
    int OperandsUpdated,
    int SubroutinesCreated,
    int SubroutinesExported,
    int RungsAppended,
    int DisplaysAdded,
    int HmiElementsAdded,
    int TrendsAdded,
    int DataTables,
    int RungsDeleted,
    int RungsMoved,
    int RungsInserted,
    int RungsReplaced,
    int ElementsEdited,
    IReadOnlyList<string> SkippedRungs,
    bool HardwareIoConfigurationChanged = false,
    int HardwareModulesAdded = 0,
    int HardwareModulesRemoved = 0,
    int HardwareAssignmentsSet = 0,
    int HardwareAssignmentsRemoved = 0,
    int HmiElementsEdited = 0,
    int HmiElementsRemoved = 0,
    int HmiElementsCloned = 0,
    int DisplaysRenamed = 0,
    int RungCommentsChanged = 0,
    int RungsTransferred = 0);

/// <summary>Complete, pure (database-free) change plan of a .vlp project.</summary>
public sealed record ProjectPlan(
    IReadOnlyList<PlannedOperandChange> Operands,
    IReadOnlyList<PlannedFunction> Functions,
    IReadOnlyList<PlannedDisplay> Displays,
    IReadOnlyList<PlannedHmiElement> Elements,
    IReadOnlyList<PlannedHmiOperand> HmiOperands,
    IReadOnlyList<PlannedJump> Jumps,
    IReadOnlyList<PlannedTrend> Trends,
    IReadOnlyList<DataTableSpec> DataTables,
    IReadOnlyList<VlxPlan> SubroutineExports,
    IReadOnlyList<PlannedLadderEdit> LadderEdits,
    IReadOnlyList<ToolIssue> Issues,
    ProjectPlanStats Stats,
    PlannedHardware? Hardware = null,
    PlannedHmiEdits? HmiEdits = null)
{
    /// <summary>Rung transfers between subroutines (empty when the manifest does not use <c>toSubroutine</c>).</summary>
    public IReadOnlyList<PlannedStripTransfer> LadderTransfers { get; init; } = [];

    /// <summary>New contents of <c>PLC_DB_Blocks</c>; null = Data Tables unchanged.</summary>
    public PlcDbImage? DataTablesImage { get; init; }

    /// <summary>Whether the cells of "part of project" columns (row 3) differ from the project.</summary>
    public bool DataTablesProjectCellsChanged { get; init; }

    public bool HasErrors => Issues.Any(i => i.Severity == ToolIssueSeverity.Error);

    /// <summary>Whether the plan adds a new function (requires the PT58 signature when the signature mode is COM).</summary>
    public bool AddsFunction => Functions.Any(f => f.IsNew);

    /// <summary>Whether any screen of the manifest takes over the empty startup page of the template.</summary>
    public bool StartupReplaced => Displays.Any(d => d.ReplacesExisting);

    /// <summary>Total number of empty template rungs to be removed.</summary>
    public int EmptyRungsRemoved => Functions.Sum(f => f.RemovedStripIds?.Count ?? 0);
}

/// <summary>Planning options: whether functions can be created in the database and whether the base project is a template.</summary>
/// <param name="CanCreateFunctions">When false (no COM signature), new subroutines go to .vlx files.</param>
/// <param name="IsTemplateMode"><c>--template</c> mode: the startup screen takes over the empty startup page of the template, and empty template rungs in functions with append are removed.</param>
/// <param name="TrendBagTemplate">Trend property bag template used to validate the keys in the plan (null = no validation).</param>
/// <param name="PanelModel">Unit model of the controller (HW_Elements); the planner uses it to compare the screen resolution with the panel (null = unknown).</param>
/// <param name="Hardware">Hardware catalog (<c>templates\hwcfg</c>) needed by the <c>hardware</c> section of the manifest; null = no catalog (the hardware section ends with error PRJ060).</param>
public sealed record ProjectPlanOptions(
    bool CanCreateFunctions,
    bool IsTemplateMode,
    byte[]? TrendBagTemplate = null,
    string? PanelModel = null,
    HardwareCatalog? Hardware = null);
