namespace VisiLogicGenerators.Core.Projects;

/// <summary>Finding codes of the <c>vlgen project</c> command (PRJ0xx: planning and writing) and of the project verifier (PRJ1xx).</summary>
public static class ProjectIssueCodes
{
    /// <summary>Prefix of the codes of the project command and the project verifier (list in <c>capabilities</c>).</summary>
    public const string Prefix = "PRJ";

    /// <summary>Error: operand address outside the range of the type.</summary>
    public const string OperandOutOfRange = "PRJ010";

    /// <summary>Warning: a new rung writes an operand that is already a write target in the project.</summary>
    public const string MultipleWrite = "PRJ011";

    /// <summary>Warning: a non-empty operand description is overwritten with a different one.</summary>
    public const string DescriptionOverwritten = "PRJ012";

    /// <summary>Error: the touch operand of an HMI button is not an MB bit.</summary>
    public const string TouchNotMb = "PRJ013";

    /// <summary>Warning: an MB bit set by HMI touch is also a write target in LAD (intended only when the bit is reset after handling).</summary>
    public const string TouchWrittenByLad = "PRJ014";

    /// <summary>Error: the subroutine name already exists in the project.</summary>
    public const string SubroutineExists = "PRJ020";

    /// <summary>Error: call of a nonexistent subroutine.</summary>
    public const string CallTargetMissing = "PRJ021";

    /// <summary>Error: a trend element without a trend name or with an unknown name.</summary>
    public const string TrendReference = "PRJ022";

    /// <summary>Error: the screen name collides with an existing page.</summary>
    public const string PageNameExists = "PRJ023";

    /// <summary>Error: the trend history memory limit is exceeded.</summary>
    public const string TrendHistoryLimit = "PRJ024";

    /// <summary>Error: the trend name already exists or is repeated in the manifest.</summary>
    public const string TrendNameExists = "PRJ025";

    /// <summary>Error: the identifier range (65535) is exceeded.</summary>
    public const string IdRangeExceeded = "PRJ026";

    /// <summary>Error: the trend property bag template does not contain the required keys or curve records.</summary>
    public const string TrendBagTemplate = "PRJ027";

    /// <summary>Error: a trend element smaller than 200x140.</summary>
    public const string TrendTooSmall = "PRJ028";

    /// <summary>Warning: no COM signature, new subroutines exported to separate .vlx files.</summary>
    public const string SubroutineExported = "PRJ030";

    /// <summary>Warning: a rung calling a new subroutine was skipped (no COM signature).</summary>
    public const string RungSkipped = "PRJ031";

    /// <summary>Error: a startup screen in base mode (the project already has a startup screen).</summary>
    public const string StartupInBase = "PRJ032";

    /// <summary>Error: in template mode more than one screen of the manifest has <c>startup</c>.</summary>
    public const string MultipleStartup = "PRJ033";

    /// <summary>Error: the startup screen of the template already has HMI elements, so it cannot be taken over.</summary>
    public const string StartupNotEmpty = "PRJ034";

    /// <summary>Information: empty rungs were removed from an existing template function (once per function).</summary>
    public const string EmptyRungsRemoved = "PRJ035";

    /// <summary>Error: the schema of the model package lacks tables or columns used when writing the manifest (<c>project --new</c> with <c>--manifest</c>).</summary>
    public const string ModelSchemaIncomplete = "PRJ036";

    /// <summary>Warning: PRJ1xx verification is not available for the model schema (empty <c>project --new</c> project from a model outside families A/B).</summary>
    public const string VerificationUnavailable = "PRJ037";

    /// <summary>Error: screens prepared for a higher resolution than the panel of the controller model.</summary>
    public const string PanelScreenMismatch = "PRJ038";

    /// <summary>Warning: the screen resolution differs from the panel (smaller) or the controller model has no known resolution; screens were not compared with the panel.</summary>
    public const string PanelScreenNotChecked = "PRJ039";

    /// <summary>Information: Data Tables written into the project.</summary>
    public const string DataTablesWritten = "PRJ040";

    // PRJ041 is retired and must not be reused.

    /// <summary>Error: the manifest requires a feature that the database schema of the project does not support (HMI screens and trends in the V130 and legacy families, edge contacts without the <c>RiseFallTbl</c> table).</summary>
    public const string SchemaFeatureUnsupported = "PRJ042";

    /// <summary>Error: the <c>rungExpect</c> of a ladder operation does not match the rung in the project (different stripId or content fingerprint); the plan is rejected, also with <c>--dry-run</c>.</summary>
    public const string RungExpectMismatch = "PRJ043";

    /// <summary>Error: the project already has a Data Table with this name (also twice in the manifest).</summary>
    public const string DataTableNameExists = "PRJ044";

    /// <summary>Error: the Data Tables of the manifest cannot be written (no readable <c>PLC_DB_Blocks</c>, UInt16 column, format limit, text outside the code page).</summary>
    public const string DataTablesNotWritable = "PRJ045";

    /// <summary>Warning: a Data Table setting is stored differently than given (read-only flag) or must be checked in VisiLogic (Timer values).</summary>
    public const string DataTableSettingAdjusted = "PRJ046";

    /// <summary>Error: rung number out of range or the guard comment does not match the rung comment in the project.</summary>
    public const string RungGuardMismatch = "PRJ050";

    /// <summary>Error: contradictory operations on the same rungs (deleted and used again, two replace/move, anchor deleted or moved).</summary>
    public const string LadderConflict = "PRJ051";

    /// <summary>Error: the Return Strip cannot be an edit target or an after anchor.</summary>
    public const string ReturnStripProtected = "PRJ052";

    /// <summary>Warning: the changed rung has a label (<c>LblName</c>); jumps to the label may need correction.</summary>
    public const string LabelledRungChanged = "PRJ053";

    /// <summary>Error: the element was not found at the given coordinates (missing, several, or a type or operand other than expected).</summary>
    public const string ElementNotFound = "PRJ054";

    /// <summary>Error: the element edit is not supported (different type family, no line to insert into, junction at the insertion point, wrong pin).</summary>
    public const string ElementEditUnsupported = "PRJ055";

    /// <summary>Error: operand replacement between incompatible classes (bit, number, timer, counter).</summary>
    public const string OperandClassMismatch = "PRJ056";

    /// <summary>Error: rebind found no binding to the given operand.</summary>
    public const string RebindNoMatch = "PRJ057";

    /// <summary>Error: the subroutine does not exist or is not editable (<c>_Start</c> and new subroutines from the manifest).</summary>
    public const string FunctionNotEditable = "PRJ058";

    /// <summary>Error: moving a rung to another subroutine (<c>toSubroutine</c>) is impossible: the target does not exist, is <c>_Start</c>, a new subroutine from the manifest, the same subroutine, or the rung has a label.</summary>
    public const string RungTransferInvalid = "PRJ059";

    // Hardware section of the manifest (I/O configuration, expansion modules, Memory Linked IO).

    /// <summary>Error: hardware model unknown in the catalog or of the wrong class (the I/O configuration must be of type 2, a module of type 3).</summary>
    public const string HardwareModelUnknown = "PRJ060";

    /// <summary>Error: model incompatible with the project unit (<c>CompatibleWith</c>).</summary>
    public const string HardwareIncompatible = "PRJ061";

    /// <summary>Error: module position outside 1..8, repeated, removal of an empty position, or a module with an internal adapter next to others.</summary>
    public const string HardwarePositionInvalid = "PRJ062";

    /// <summary>Error: unknown Memory Linked channel (no element at the position or no channel with the given IOGeneralIndex).</summary>
    public const string HardwareChannelUnknown = "PRJ063";

    /// <summary>Error: channel mode outside the channel options or unknown mode name.</summary>
    public const string HardwareModeInvalid = "PRJ064";

    /// <summary>Error: operands, filter or units of the assignment do not match the channel.</summary>
    public const string HardwareOperandsInvalid = "PRJ065";

    /// <summary>Warning: changing or removing an element deleted its Memory Linked assignments.</summary>
    public const string HardwareAssignmentsRemoved = "PRJ066";

    /// <summary>Error: inputs or outputs of the removed element are used in LAD or HMI.</summary>
    public const string HardwareIoInUse = "PRJ067";

    /// <summary>Information: configuration unchanged, or described I/O rows outside the new range were kept.</summary>
    public const string HardwareInfo = "PRJ068";

    /// <summary>Error: the project has no unit (GT1) or no I/O configuration row (GT2) in <c>HW_Elements</c>.</summary>
    public const string HardwareBaseMissing = "PRJ069";

    /// <summary>
    /// Error (warning when the conflict is already in the base file and the manifest does not touch it): two Memory Linked assignments
    /// on the same physical high-speed input or output (<c>DestOperand</c>) or the same channel assigned twice.
    /// </summary>
    public const string HardwareIoConflict = "PRJ070";

    // Editing of existing HMI screens (displays.operations).

    /// <summary>Error: the screen or HMI element referenced by an operation does not exist in the project (or is ambiguous).</summary>
    public const string HmiTargetNotFound = "PRJ071";

    /// <summary>Error: a value of the 'expect' field of an HMI operation differs from the project state; the plan is aborted, nothing was written.</summary>
    public const string HmiExpectMismatch = "PRJ072";

    /// <summary>Error: the HMI operation is not supported for this element type or has a forbidden combination of fields.</summary>
    public const string HmiOperationUnsupported = "PRJ073";

    /// <summary>Error: two elements of the same screen would have the same touch operand.</summary>
    public const string HmiTouchCollision = "PRJ074";

    /// <summary>Error: the element rectangle after the operation does not fit on the panel screen.</summary>
    public const string HmiGeometryOutOfScreen = "PRJ075";

    /// <summary>Error: the project has no free DLU slot (TopicType -1, InUse False) needed to remove an element.</summary>
    public const string HmiNoFreeDluSlot = "PRJ076";

    /// <summary>Error: the new screen name is empty, too long, contains control characters or repeats the name of another screen.</summary>
    public const string HmiDisplayNameInvalid = "PRJ077";

    /// <summary>Error: the operation concerns an element removed by an earlier operation of the manifest.</summary>
    public const string HmiElementRemoved = "PRJ078";

    /// <summary>Error: the clone alias is unknown (used before cloning) or repeated.</summary>
    public const string HmiAliasInvalid = "PRJ079";

    /// <summary>Error: the element property bag fails the check (round-trip, missing key, wrong value type or mismatched read after the change).</summary>
    public const string HmiBagMismatch = "PRJ080";

    // Project verifier.
    public const string VerifySummary = "PRJ100";
    public const string VerifyNotZip = "PRJ101";
    public const string VerifyNoDatabase = "PRJ102";
    public const string VerifyOrphans = "PRJ110";
    public const string VerifySequence = "PRJ111";
    public const string VerifyReturnStrip = "PRJ112";
    public const string VerifyOperandMissing = "PRJ113";
    public const string VerifyPageDlu = "PRJ114";
    public const string VerifyElementPage = "PRJ115";
    public const string VerifyElementDlu = "PRJ116";
    public const string VerifyDluCount = "PRJ117";
    public const string VerifyGuidDuplicate = "PRJ118";
    public const string VerifyFunctionDlu = "PRJ119";
    public const string VerifyCallTarget = "PRJ120";
    public const string VerifyTrendHistory = "PRJ121";
    public const string VerifySignature = "PRJ122";

    /// <summary>Information / warning: the signature was checked only against the formula, without the function table CRC (no COM or COM error).</summary>
    public const string VerifySignatureUnchecked = "PRJ123";

    /// <summary>Error: in one rung two elements that are not lines have the same coordinates (Xs, Ys).</summary>
    public const string VerifyElementOverlap = "PRJ124";

    /// <summary>Warning: a vertical line segment (101) does not touch the end of a 100 line or an element edge, or a 100 line passes through the contact point without a split.</summary>
    public const string VerifyJunctionGap = "PRJ125";

    /// <summary>Information: the database schema (e.g. legacy, DatabaseVersion 28) has no DLU registry or GUID columns, so the dependent checks were skipped.</summary>
    public const string VerifySchemaLimited = "PRJ126";

    /// <summary>Error: the same Memory Linked channel has several assignments or several channels share a physical high-speed input or output (VisiLogic reports duplicate definition).</summary>
    public const string VerifyHardwareIoConflict = "PRJ127";

    /// <summary>Warning: an input (I) or output (O) operand used in LAD or HMI has no plain I/O row (IOID -1) in <c>HW_Elements_Operands</c>.</summary>
    public const string VerifyIoWithoutHardware = "PRJ128";

    /// <summary>Warning: the same operand is assigned to two different Memory Linked assignments.</summary>
    public const string VerifyHardwareOperandShared = "PRJ129";

    /// <summary>Error: a Memory Linked assignment contradicts the element ini file (unknown channel, mode outside the options, wrong number or type of operands).</summary>
    public const string VerifyHardwareChannelInvalid = "PRJ130";

    /// <summary>Error or warning: invalid hardware layout (number of units and I/O configurations, module positions, orphaned operands, module incompatible with the unit).</summary>
    public const string VerifyHardwareLayout = "PRJ131";

    /// <summary>Information: hardware checks that need the catalog were skipped (no catalog, faulty catalog or models outside the catalog).</summary>
    public const string VerifyHardwareUnchecked = "PRJ132";

    /// <summary>Warning: the text of an HMI element (type 4, 5 or 11) does not fit in its field according to the project font metrics; an indicator label is measured as the wider of the state texts.</summary>
    public const string VerifyHmiTextOverflow = "PRJ133";

    /// <summary>Warning: the font of an HMI element is not in <c>tblFonts</c> of the project, so the text fit was not checked.</summary>
    public const string VerifyHmiFontUnknown = "PRJ134";

    /// <summary>Warning: text, variable and button elements (types 4, 5, 11) overlap on the same screen.</summary>
    public const string VerifyHmiOverlap = "PRJ135";

    /// <summary>Error: a mirror column of an HMI element (<c>TouchOprndAddr</c> or <c>VisibleOpAddr</c>) differs from the operand in <c>HMI_Operands</c>.</summary>
    public const string VerifyHmiMirrorMismatch = "PRJ136";

    /// <summary>Error: the same MB touch operand occurs in two elements of one screen (Build All: same touch operand address).</summary>
    public const string VerifyHmiDuplicateTouch = "PRJ137";

    /// <summary>Error: the Data Tables block is damaged (unreadable, wrong checksum, cell data of a wrong size).</summary>
    public const string VerifyDataTables = "PRJ138";

    /// <summary>Warning: nothing in the project sets the Run bit of a trend (power-up SET, ladder or HMI write), so the trend records nothing.</summary>
    public const string VerifyTrendNeverRuns = "PRJ139";
}
