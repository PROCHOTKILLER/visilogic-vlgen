using System.Globalization;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Planning of edits to existing HMI screens (<c>displays.operations</c>).</summary>
public static partial class ProjectPlanner
{
    private const int MaxHmiTextLength = 255;
    private const int FirstCloneOrderIndex = 200;

    private static readonly string[] ElementColumns =
    [
        "Xs", "Ys", "Dx", "Dy", "Text", "FontNumber", "ColorFore", "ColorBack", "ColorForeTouch", "ColorBackTouch", "Flat3D",
        "TouchOprndAddr", "VisibleOpAddr", "VarOprndType", "VarOprndAddr", "Binary",
    ];

    private static readonly string[] CloneAlwaysColumns = ["Xs", "Ys", "Dx", "Dy", "Text"];

    private sealed record EditOperand(int Type, int Address, int Purpose);

    // [INTENT AND RATIONALE]
    // Working state of one element: Original is the row in the project (the base of the diff written to the database), Baseline is the state
    // that 'expect' is compared with (for a clone, the state right after creation), and Values is the state that grows with successive operations.
    private sealed class HmiEditState
    {
        public HmiEditState(SnapshotHmiElement source, int id, int guid, bool isClone, IReadOnlyDictionary<string, object?> values, IEnumerable<EditOperand> operands)
        {
            Source = source;
            Id = id;
            Guid = guid;
            IsClone = isClone;
            DisplayId = source.DisplayId;
            Original = Columns(source);
            Values = new Dictionary<string, object?>(values, StringComparer.OrdinalIgnoreCase);
            Operands = [.. operands];
            Baseline = new Dictionary<string, object?>(Values, StringComparer.OrdinalIgnoreCase);
            BaselineOperands = [.. Operands];
            BaselineDisplayId = DisplayId;
            foreach (var column in ElementColumns)
            {
                if (!ValueEquals(Original[column], Values[column]))
                {
                    Changed.Add(column);
                }
            }
        }

        public SnapshotHmiElement Source { get; }

        public int Id { get; }

        public int Guid { get; }

        public bool IsClone { get; }

        public int DisplayId { get; set; }

        public int BaselineDisplayId { get; private set; }

        public Dictionary<string, object?> Original { get; }

        public Dictionary<string, object?> Values { get; }

        public Dictionary<string, object?> Baseline { get; private set; }

        public HashSet<string> Changed { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<EditOperand> Operands { get; }

        public List<EditOperand> BaselineOperands { get; private set; }

        public HashSet<int> TouchedPurposes { get; } = [];

        public int OrderIndex { get; set; }

        public static Dictionary<string, object?> Columns(SnapshotHmiElement e) => new(StringComparer.OrdinalIgnoreCase)
        {
            ["Xs"] = e.Xs,
            ["Ys"] = e.Ys,
            ["Dx"] = e.Dx,
            ["Dy"] = e.Dy,
            ["Text"] = e.Text,
            ["FontNumber"] = e.FontNumber,
            ["ColorFore"] = e.ColorFore,
            ["ColorBack"] = e.ColorBack,
            ["ColorForeTouch"] = e.ColorForeTouch,
            ["ColorBackTouch"] = e.ColorBackTouch,
            ["Flat3D"] = e.Flat3D,
            ["TouchOprndAddr"] = e.TouchOprndAddr,
            ["VisibleOpAddr"] = e.VisibleOpAddr,
            ["VarOprndType"] = e.VarOprndType,
            ["VarOprndAddr"] = e.VarOprndAddr,
            ["Binary"] = e.Binary,
        };

        public int Int(string column) => (int)Values[column]!;

        public void Set(string column, object? value)
        {
            Values[column] = value;
            if (ValueEquals(Original[column], value))
            {
                Changed.Remove(column);
            }
            else
            {
                Changed.Add(column);
            }
        }

        public void FreezeBaseline()
        {
            Baseline = new Dictionary<string, object?>(Values, StringComparer.OrdinalIgnoreCase);
            BaselineOperands = [.. Operands];
            BaselineDisplayId = DisplayId;
        }

        public EditOperand? Find(int purpose) => Operands.FirstOrDefault(o => o.Purpose == purpose);

        public void SetOperand(int purpose, int type, int address)
        {
            Operands.RemoveAll(o => o.Purpose == purpose);
            Operands.Add(new EditOperand(type, address, purpose));
            TouchedPurposes.Add(purpose);
        }

        public void RemoveOperand(int purpose)
        {
            Operands.RemoveAll(o => o.Purpose == purpose);
            TouchedPurposes.Add(purpose);
        }

        private static bool ValueEquals(object? left, object? right) =>
            left is byte[] a && right is byte[] b ? a.AsSpan().SequenceEqual(b) : Equals(left, right);
    }

    private sealed class HmiEditSession
    {
        public required Dictionary<int, SnapshotHmiElement> Elements { get; init; }

        public required ILookup<int, SnapshotHmiOperand> Operands { get; init; }

        public required Dictionary<int, SnapshotPage> Pages { get; init; }

        public required Dictionary<int, string> OriginalNames { get; init; }

        public required Dictionary<int, string> CurrentNames { get; init; }

        public Dictionary<int, HmiEditState> States { get; } = [];

        public Dictionary<string, HmiEditState> Aliases { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<HmiEditState> Clones { get; } = [];

        public List<PlannedHmiRemoval> Removals { get; } = [];

        public HashSet<int> Removed { get; } = [];

        public Dictionary<int, string> Renames { get; } = [];

        public List<int> RenamedPageOrder { get; } = [];

        public bool GeometryNoticeGiven { get; set; }
    }

    private sealed partial class Builder
    {
        private PlannedHmiEdits? _hmiEdits;
        private int _hmiElementsEdited;

        private void PlanDisplayOperations()
        {
            var operations = _manifest.Displays?.Operations;
            if (operations is null || operations.Count == 0)
            {
                return;
            }

            var schema = _snapshot.Schema;
            if (schema is not null && !ProjectHmiEditSchema.IsSupported(schema))
            {
                Error(
                    ProjectIssueCodes.SchemaFeatureUnsupported,
                    Msg.Format(ProjectText.HmiEdit_SchemaUnsupported, schema.Describe()),
                    "displays");
                return;
            }

            var names = _snapshot.Pages.ToDictionary(p => p.Id, p => InspectionBuilder.CleanText(p.Description) ?? string.Empty);
            var session = new HmiEditSession
            {
                Elements = _snapshot.HmiElements.GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First()),
                Operands = _snapshot.HmiOperands.ToLookup(o => o.ElementId),
                Pages = _snapshot.Pages.ToDictionary(p => p.Id),
                OriginalNames = names,
                CurrentNames = new Dictionary<int, string>(names),
            };

            foreach (var operation in operations)
            {
                var place = Msg.Format(ProjectText.HmiEdit_PlaceOperation, operation.Index);
                if (operation.Op == HmiOp.RenameDisplay)
                {
                    PlanRenameDisplay(session, operation, place);
                    continue;
                }

                var state = ResolveTarget(session, operation, place);
                if (state is null)
                {
                    continue;
                }

                if (operation.Expect is { } expect && !CheckExpect(session, state, expect, place))
                {
                    continue;
                }

                ApplyOperation(session, state, operation, place);
            }

            FinishDisplayOperations(session);
        }

        private HmiEditState? ResolveTarget(HmiEditSession session, ResolvedHmiOperation operation, string place)
        {
            if (operation.ElementAlias is { } alias)
            {
                if (!session.Aliases.TryGetValue(alias, out var cloned))
                {
                    Error(ProjectIssueCodes.HmiAliasInvalid, Msg.Format(ProjectText.HmiEdit_AliasInvalid, alias), place);
                    return null;
                }

                return cloned;
            }

            var id = operation.ElementId!.Value;
            if (session.Removed.Contains(id))
            {
                Error(ProjectIssueCodes.HmiElementRemoved, Msg.Format(ProjectText.HmiEdit_ElementAlreadyRemoved, id), place);
                return null;
            }

            if (session.States.TryGetValue(id, out var state))
            {
                return state;
            }

            if (!session.Elements.TryGetValue(id, out var source))
            {
                Error(ProjectIssueCodes.HmiTargetNotFound, Msg.Format(ProjectText.HmiEdit_ElementNotFound, id), place);
                return null;
            }

            var operands = session.Operands[id].Select(o => new EditOperand(o.Type, o.Address, o.Purpose));
            state = new HmiEditState(source, id, source.Guid, false, HmiEditState.Columns(source), operands);
            session.States[id] = state;
            return state;
        }

        // [ERROR HANDLING AND EDGE CASES]
        // 'expect' is compared with the state before the manifest (for a clone: the state right after creation), so the order of operations
        // on the same element does not change the check result; a mismatch collects all differences in one PRJ072 message.
        private bool CheckExpect(HmiEditSession session, HmiEditState state, ResolvedHmiExpect expect, string place)
        {
            var mismatches = new List<string>();
            var baseline = state.Baseline;
            var source = state.Source;

            if (expect.Type is { } expectedType)
            {
                var typeName = HmiElementTypeNames.TypeName(source.Type);
                var varName = source.VarType == 0 ? null : HmiElementTypeNames.VarTypeName(source.VarType);
                if (!string.Equals(expectedType, typeName, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(expectedType, varName, StringComparison.OrdinalIgnoreCase))
                {
                    mismatches.Add(Msg.Format(ProjectText.HmiEdit_MismatchType, expectedType, varName ?? typeName));
                }
            }

            if (expect.Display is { } expectedDisplay)
            {
                var actualName = session.OriginalNames.GetValueOrDefault(state.BaselineDisplayId) ?? string.Empty;
                var matches = int.TryParse(expectedDisplay, NumberStyles.None, CultureInfo.InvariantCulture, out var expectedId)
                    ? expectedId == state.BaselineDisplayId
                    : string.Equals(expectedDisplay, actualName, StringComparison.OrdinalIgnoreCase);
                if (!matches)
                {
                    mismatches.Add(Msg.Format(ProjectText.HmiEdit_MismatchDisplay, expectedDisplay, state.BaselineDisplayId, actualName));
                }
            }

            if (expect.Name is { } expectedPage)
            {
                var actualName = session.OriginalNames.GetValueOrDefault(state.BaselineDisplayId) ?? string.Empty;
                if (!string.Equals(expectedPage, actualName, StringComparison.OrdinalIgnoreCase))
                {
                    mismatches.Add(Msg.Format(ProjectText.HmiEdit_MismatchDisplayName, expectedPage, actualName));
                }
            }

            if (expect.Text is not null || expect.Texts is not null)
            {
                if (!TryReadTexts(source, baseline, out var primary, out var first, out var second, out var bagError))
                {
                    Error(ProjectIssueCodes.HmiBagMismatch, Msg.Format(ProjectText.HmiEdit_TextsUnreadable, state.Id, bagError), place);
                    return false;
                }

                if (expect.Text is { } expectedText && !string.Equals(expectedText, primary, StringComparison.Ordinal))
                {
                    mismatches.Add(Msg.Format(ProjectText.HmiEdit_MismatchText, expectedText, primary));
                }

                if (expect.Texts is { } expectedTexts
                    && (!string.Equals(expectedTexts[0], first, StringComparison.Ordinal) || !string.Equals(expectedTexts[1], second, StringComparison.Ordinal)))
                {
                    mismatches.Add(Msg.Format(ProjectText.HmiEdit_MismatchTexts, expectedTexts[0], expectedTexts[1], first, second));
                }
            }

            if (expect.Operand is { } expectedOperand)
            {
                var type = (int)baseline["VarOprndType"]!;
                var address = (int)baseline["VarOprndAddr"]!;
                if (expectedOperand.Type != type || expectedOperand.Address != address)
                {
                    mismatches.Add(Msg.Format(ProjectText.HmiEdit_MismatchOperand, OperandFormat.Format(expectedOperand.Type, expectedOperand.Address), OperandFormat.Format(type, address)));
                }
            }

            CompareGeometry(mismatches, "x", expect.X, (int)baseline["Xs"]!);
            CompareGeometry(mismatches, "y", expect.Y, (int)baseline["Ys"]!);
            CompareGeometry(mismatches, "w", expect.W, (int)baseline["Dx"]!);
            CompareGeometry(mismatches, "h", expect.H, (int)baseline["Dy"]!);

            if (mismatches.Count == 0)
            {
                return true;
            }

            Error(ProjectIssueCodes.HmiExpectMismatch, Msg.Format(ProjectText.HmiEdit_ElementExpectFailed, state.Id, string.Join("; ", mismatches)), place);
            return false;
        }

        private static void CompareGeometry(List<string> mismatches, string name, int? expected, int actual)
        {
            if (expected is { } value && value != actual)
            {
                mismatches.Add(Msg.Format(ProjectText.HmiEdit_MismatchGeometry, name, value, actual));
            }
        }

        // [ALGORITHM AND MATH]
        // The element text depends on the kind: label and button keep it in the Text column, binary text in the property bag
        // (txt_1, txt_2; the base text is the common part without the ':0' and ':1' suffixes), a numeric variable in the format and postfix keys.
        private static bool TryReadTexts(
            SnapshotHmiElement source,
            Dictionary<string, object?> values,
            out string primary,
            out string first,
            out string second,
            out string error)
        {
            error = string.Empty;
            var column = InspectionBuilder.CleanText(values["Text"] as string) ?? string.Empty;
            primary = column;
            first = column;
            second = column;
            if (source.VarType is not (HmiCodes.VarBinaryText or HmiCodes.VarNumeric))
            {
                return true;
            }

            if (values["Binary"] is not byte[] bag || !TryParseBag(bag, out var entries, out error))
            {
                error = string.IsNullOrEmpty(error) ? ProjectText.HmiEdit_ElementHasNoBag : error;
                return false;
            }

            if (source.VarType == HmiCodes.VarBinaryText)
            {
                first = entries.GetValueOrDefault("txt_1")?.TextValue ?? string.Empty;
                second = entries.GetValueOrDefault("txt_2")?.TextValue ?? string.Empty;
                primary = first;
                if (TryBaseText(first, second, out var baseText))
                {
                    primary = baseText;
                }

                return true;
            }

            var format = entries.GetValueOrDefault("format")?.TextValue ?? string.Empty;
            var postfix = entries.GetValueOrDefault("postfix")?.TextValue ?? string.Empty;
            primary = format + postfix;
            first = format;
            second = postfix;
            return true;
        }

        private static bool TryBaseText(string first, string second, out string baseText)
        {
            baseText = string.Empty;
            if (!first.EndsWith(":0", StringComparison.Ordinal) || !second.EndsWith(":1", StringComparison.Ordinal))
            {
                return false;
            }

            var left = first[..^2];
            if (!string.Equals(left, second[..^2], StringComparison.Ordinal))
            {
                return false;
            }

            baseText = left;
            return true;
        }

        private static bool TryParseBag(byte[] bag, out Dictionary<string, HmiPropertyBag.BagEntry> entries, out string error)
        {
            entries = new Dictionary<string, HmiPropertyBag.BagEntry>(StringComparer.OrdinalIgnoreCase);
            error = string.Empty;
            try
            {
                foreach (var entry in HmiPropertyBag.Parse(bag))
                {
                    entries.TryAdd(entry.Name, entry);
                }

                return true;
            }
            catch (InvalidDataException ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private void ApplyOperation(HmiEditSession session, HmiEditState state, ResolvedHmiOperation operation, string place)
        {
            switch (operation.Op)
            {
                case HmiOp.Relabel:
                    PlanRelabel(state, operation, place);
                    break;
                case HmiOp.Rebind:
                    PlanHmiRebind(state, operation, place);
                    break;
                case HmiOp.Move:
                    PlanGeometry(session, state, operation.X!.Value, operation.Y!.Value, state.Int("Dx"), state.Int("Dy"), place);
                    break;
                case HmiOp.Resize:
                    PlanGeometry(session, state, state.Int("Xs"), state.Int("Ys"), operation.W!.Value, operation.H!.Value, place);
                    break;
                case HmiOp.Style:
                    PlanStyle(state, operation, place);
                    break;
                case HmiOp.Remove:
                    PlanRemove(session, state, place);
                    break;
                case HmiOp.Clone:
                    PlanClone(session, state, operation, place);
                    break;
                default:
                    Error(ProjectIssueCodes.HmiOperationUnsupported, Msg.Format(ProjectText.HmiEdit_OperationUnsupported, operation.Op), place);
                    break;
            }
        }

        private void PlanRelabel(HmiEditState state, ResolvedHmiOperation operation, string place)
        {
            var type = state.Source.Type;
            if (type is HmiCodes.Label or HmiCodes.Button)
            {
                if (operation.Text is null)
                {
                    Error(ProjectIssueCodes.HmiOperationUnsupported, ProjectText.HmiEdit_SingleTextOnly, place);
                }
                else if (operation.Text.Length > MaxHmiTextLength || operation.Text.Any(char.IsControl))
                {
                    Error(ProjectIssueCodes.HmiOperationUnsupported, Msg.Format(ProjectText.HmiEdit_TextInvalid, MaxHmiTextLength), place);
                }
                else
                {
                    state.Set("Text", operation.Text);
                }

                return;
            }

            if (state.Source.VarType != HmiCodes.VarBinaryText)
            {
                Error(ProjectIssueCodes.HmiOperationUnsupported, Msg.Format(ProjectText.HmiEdit_RelabelUnsupported, state.Id, HmiElementTypeNames.TypeName(type)), place);
                return;
            }

            if (state.Values["Binary"] is not byte[] bag || !TryParseBag(bag, out var entries, out _))
            {
                Error(ProjectIssueCodes.HmiBagMismatch, Msg.Format(ProjectText.HmiEdit_BagUnreadable, state.Id), place);
                return;
            }

            string first;
            string second;
            if (operation.Texts is { } texts)
            {
                first = texts[0];
                second = texts[1];
            }
            else
            {
                var currentFirst = entries.GetValueOrDefault("txt_1")?.TextValue ?? string.Empty;
                var currentSecond = entries.GetValueOrDefault("txt_2")?.TextValue ?? string.Empty;
                if (!TryBaseText(currentFirst, currentSecond, out _))
                {
                    Error(
                        ProjectIssueCodes.HmiOperationUnsupported,
                        Msg.Format(ProjectText.HmiEdit_TextPatternMissing, state.Id, currentFirst, currentSecond),
                        place);
                    return;
                }

                first = $"{operation.Text}:0";
                second = $"{operation.Text}:1";
            }

            var changes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["txt_1"] = first,
                ["txt_2"] = second,
                ["drawingtext_txt"] = first,
            };
            TryEditBag(state, null, changes, place);
        }

        // [WARNINGS AND CONSEQUENCES]
        // The property bag is rewritten only when reading and rewriting the unchanged data gives identical bytes,
        // and after the change reading returns exactly the written values; otherwise the plan ends with error PRJ080.
        private bool TryEditBag(HmiEditState state, IReadOnlyDictionary<string, int>? ints, IReadOnlyDictionary<string, string>? texts, string place)
        {
            if (state.Values["Binary"] is not byte[] bag)
            {
                Error(ProjectIssueCodes.HmiBagMismatch, Msg.Format(ProjectText.HmiEdit_NoBag, state.Id), place);
                return false;
            }

            try
            {
                if (!BagRoundTrips(bag))
                {
                    Error(ProjectIssueCodes.HmiBagMismatch, Msg.Format(ProjectText.HmiEdit_BagRoundTripFailed, state.Id), place);
                    return false;
                }

                var rewritten = HmiPropertyBag.Rewrite(bag, ints, texts);
                if (!TryParseBag(rewritten, out var check, out var error) || !BagValuesMatch(check, ints, texts))
                {
                    Error(ProjectIssueCodes.HmiBagMismatch, Msg.Format(ProjectText.HmiEdit_BagVerificationFailed, state.Id, error).TrimEnd(), place);
                    return false;
                }

                state.Set("Binary", rewritten);
                return true;
            }
            catch (InvalidDataException ex)
            {
                Error(ProjectIssueCodes.HmiBagMismatch, Msg.Format(ProjectText.HmiEdit_BagError, state.Id, ex.Message), place);
                return false;
            }
        }

        private static bool BagRoundTrips(byte[] bag)
        {
            var entry = HmiPropertyBag.Parse(bag).FirstOrDefault(e => e.IntValue is not null);
            if (entry is null)
            {
                return true;
            }

            var same = new Dictionary<string, int> { [entry.Name] = entry.IntValue!.Value };
            return HmiPropertyBag.Rewrite(bag, same, null).AsSpan().SequenceEqual(bag);
        }

        private static bool BagValuesMatch(
            Dictionary<string, HmiPropertyBag.BagEntry> entries,
            IReadOnlyDictionary<string, int>? ints,
            IReadOnlyDictionary<string, string>? texts)
        {
            foreach (var pair in ints ?? new Dictionary<string, int>())
            {
                if (!entries.TryGetValue(pair.Key, out var entry) || entry.IntValue != pair.Value)
                {
                    return false;
                }
            }

            foreach (var pair in texts ?? new Dictionary<string, string>())
            {
                if (!entries.TryGetValue(pair.Key, out var entry) || !string.Equals(entry.TextValue, pair.Value, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return true;
        }

        private void PlanHmiRebind(HmiEditState state, ResolvedHmiOperation operation, string place)
        {
            var operand = operation.Operand;
            switch (operation.Purpose)
            {
                case HmiRebindPurpose.Variable:
                    if (state.Source.VarType == HmiCodes.VarNone)
                    {
                        Error(ProjectIssueCodes.HmiOperationUnsupported, Msg.Format(ProjectText.HmiEdit_NotAVariable, state.Id), place);
                        return;
                    }

                    if (operand is null)
                    {
                        Error(ProjectIssueCodes.HmiOperationUnsupported, ProjectText.HmiEdit_VariableOperandRequired, place);
                        return;
                    }

                    state.Set("VarOprndType", operand.Type);
                    state.Set("VarOprndAddr", operand.Address);
                    state.SetOperand(1, operand.Type, operand.Address);
                    TouchHmiOperand(operand);
                    break;
                case HmiRebindPurpose.Touch:
                    if (operand is null || operand.Type != HmiCodes.OperandMb)
                    {
                        Error(ProjectIssueCodes.TouchNotMb, ProjectText.Planner_TouchNotMb, place);
                        return;
                    }

                    if (state.Find(2) is null || state.Int("TouchOprndAddr") == -2)
                    {
                        Error(ProjectIssueCodes.HmiOperationUnsupported, Msg.Format(ProjectText.HmiEdit_NoTouchOperandToReplace, state.Id), place);
                        return;
                    }

                    state.SetOperand(2, operand.Type, operand.Address);
                    WarnTouchWrittenByLad(operand.Address, place);
                    TouchHmiOperand(operand);
                    break;
                default:
                    if (operation.ClearOperand)
                    {
                        state.RemoveOperand(5);
                    }
                    else if (operand is null || operand.Type != HmiCodes.OperandMb)
                    {
                        Error(ProjectIssueCodes.HmiOperationUnsupported, ProjectText.HmiEdit_VisibilityNeedsMb, place);
                        return;
                    }
                    else
                    {
                        state.SetOperand(5, operand.Type, operand.Address);
                        TouchHmiOperand(operand);
                    }

                    break;
            }

            if (operation.Name is { } text)
            {
                state.Set("Text", text);
            }
        }

        private void TouchHmiOperand(HmiOperandValue operand)
        {
            if (VlxOperandTypes.IsKnownCode(operand.Type))
            {
                Touch(operand.Type, operand.Address, null, null);
            }
        }

        private HmiScreen? ResolveEditScreen(HmiEditSession session, string place)
        {
            var panel = HmiScreen.ForModel(_options.PanelModel);
            if (panel is { } known)
            {
                return known;
            }

            var displays = _manifest.Displays!;
            if (displays.ScreenDeclared)
            {
                return displays.Screen;
            }

            if (!session.GeometryNoticeGiven)
            {
                session.GeometryNoticeGiven = true;
                Warning(
                    ProjectIssueCodes.PanelScreenNotChecked,
                    Msg.Format(ProjectText.HmiEdit_GeometryNotChecked, _options.PanelModel ?? ProjectText.Planner_UnknownPanelModel),
                    place);
            }

            return null;
        }

        private void PlanGeometry(HmiEditSession session, HmiEditState state, int x, int y, int width, int height, string place)
        {
            if (ResolveEditScreen(session, place) is { } screen && !screen.Contains(x, y, width, height))
            {
                Error(ProjectIssueCodes.HmiGeometryOutOfScreen, Msg.Format(ProjectText.HmiEdit_OutOfScreen, state.Id, x, y, width, height, screen), place);
                return;
            }

            state.Set("Xs", x);
            state.Set("Ys", y);
            state.Set("Dx", width);
            state.Set("Dy", height);
        }

        private void PlanStyle(HmiEditState state, ResolvedHmiOperation operation, string place)
        {
            var isText = state.Source.Type is HmiCodes.Label or HmiCodes.Button;
            if ((operation.Color is not null || operation.Background is not null) && !isText)
            {
                Error(ProjectIssueCodes.HmiOperationUnsupported, Msg.Format(ProjectText.HmiEdit_ColorsOnlyText, state.Id, HmiElementTypeNames.TypeName(state.Source.Type)), place);
                return;
            }

            if (operation.Font is { } font)
            {
                if (state.Source.VarType == HmiCodes.VarBinaryText)
                {
                    var ints = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["drawingtext_fontnumber"] = font };
                    if (!TryEditBag(state, ints, null, place))
                    {
                        return;
                    }
                }
                else if (state.Source.VarType == HmiCodes.VarNumeric)
                {
                    var ints = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["fontnumber"] = font,
                        ["drawingtext_fontnumber"] = font,
                    };
                    if (!TryEditBag(state, ints, null, place))
                    {
                        return;
                    }
                }

                state.Set("FontNumber", font);
            }

            if (operation.Flat3D is { } flat)
            {
                state.Set("Flat3D", flat);
            }

            if (operation.Color is { } fore)
            {
                state.Set("ColorFore", fore);
                state.Set("ColorForeTouch", fore);
            }

            if (operation.Background is { } back)
            {
                state.Set("ColorBack", back);
                if (state.Source.Type == HmiCodes.Button)
                {
                    state.Set("ColorBackTouch", back == HmiColors.ButtonBlue ? HmiColors.LightSteelBlue : HmiColors.ButtonBlue);
                }
            }
        }

        private void PlanRemove(HmiEditSession session, HmiEditState state, string place)
        {
            if (state.IsClone)
            {
                Error(ProjectIssueCodes.HmiOperationUnsupported, ProjectText.HmiEdit_CloneCannotBeRemoved, place);
                return;
            }

            if (!_snapshot.HasFreeDluSlot)
            {
                Error(
                    ProjectIssueCodes.HmiNoFreeDluSlot,
                    ProjectText.HmiEdit_NoFreeDluSlot,
                    place);
                return;
            }

            session.Removed.Add(state.Id);
            session.Removals.Add(new PlannedHmiRemoval(state.Id, state.Guid, state.DisplayId));
        }

        private void PlanClone(HmiEditSession session, HmiEditState state, ResolvedHmiOperation operation, string place)
        {
            if (state.IsClone)
            {
                Error(ProjectIssueCodes.HmiOperationUnsupported, ProjectText.HmiEdit_CloneOfClone, place);
                return;
            }

            var displayId = state.DisplayId;
            if (operation.Display is { } displayRef)
            {
                if (!TryFindPage(session, displayRef, place, out displayId))
                {
                    return;
                }
            }

            var x = operation.X!.Value;
            var y = operation.Y!.Value;
            var width = state.Int("Dx");
            var height = state.Int("Dy");
            if (ResolveEditScreen(session, place) is { } screen && !screen.Contains(x, y, width, height))
            {
                Error(ProjectIssueCodes.HmiGeometryOutOfScreen, Msg.Format(ProjectText.HmiEdit_CloneOutOfScreen, state.Id, x, y, width, height, screen), place);
                return;
            }

            var hasTouch = state.Find(2) is not null;
            if (hasTouch && operation.TouchOperand is null)
            {
                Error(ProjectIssueCodes.HmiTouchCollision, Msg.Format(ProjectText.HmiEdit_CloneTouchDuplicate, state.Id), place);
                return;
            }

            if (!hasTouch && operation.TouchOperand is not null)
            {
                Error(ProjectIssueCodes.HmiOperationUnsupported, Msg.Format(ProjectText.HmiEdit_CloneTouchNotApplicable, state.Id), place);
                return;
            }

            if (operation.TouchOperand is { } touch && touch.Type != HmiCodes.OperandMb)
            {
                Error(ProjectIssueCodes.TouchNotMb, ProjectText.Planner_TouchNotMb, place);
                return;
            }

            var id = _nextHmiElement++;
            var guid = _nextGuid++;
            var clone = new HmiEditState(state.Source, id, guid, true, state.Values, state.Operands)
            {
                DisplayId = displayId,
                OrderIndex = FirstCloneOrderIndex + session.Clones.Count,
            };
            clone.Set("Xs", x);
            clone.Set("Ys", y);
            clone.Set("Text", (clone.Values["Text"] as string ?? string.Empty).Trim('\0'));
            foreach (var column in CloneAlwaysColumns)
            {
                clone.Changed.Add(column);
            }

            if (operation.TouchOperand is { } touchOperand)
            {
                clone.SetOperand(2, touchOperand.Type, touchOperand.Address);
                WarnTouchWrittenByLad(touchOperand.Address, place);
                TouchHmiOperand(touchOperand);
            }

            clone.FreezeBaseline();
            session.Clones.Add(clone);
            if (operation.Alias is { } alias)
            {
                session.Aliases[alias] = clone;
            }
        }

        private bool TryFindPage(HmiEditSession session, string reference, string place, out int pageId)
        {
            pageId = 0;
            if (int.TryParse(reference, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && session.Pages.ContainsKey(id))
            {
                pageId = id;
                return true;
            }

            var matches = session.CurrentNames
                .Where(p => string.Equals(p.Value, reference, StringComparison.OrdinalIgnoreCase))
                .Select(p => p.Key)
                .ToList();
            if (matches.Count == 1)
            {
                pageId = matches[0];
                return true;
            }

            Error(
                ProjectIssueCodes.HmiTargetNotFound,
                Msg.Format(matches.Count == 0 ? ProjectText.HmiEdit_ScreenNotFound : ProjectText.HmiEdit_ScreenNameAmbiguous, reference),
                place);
            return false;
        }

        private void PlanRenameDisplay(HmiEditSession session, ResolvedHmiOperation operation, string place)
        {
            if (!TryFindPage(session, operation.Display!, place, out var pageId))
            {
                return;
            }

            if (operation.Expect is { } expect)
            {
                var actual = session.OriginalNames[pageId];
                var mismatches = new List<string>();
                if (expect.Name is { } expectedName && !string.Equals(expectedName, actual, StringComparison.OrdinalIgnoreCase))
                {
                    mismatches.Add(Msg.Format(ProjectText.HmiEdit_MismatchName, expectedName, actual));
                }

                if (expect.Display is { } expectedDisplay)
                {
                    var matches = int.TryParse(expectedDisplay, NumberStyles.None, CultureInfo.InvariantCulture, out var expectedId)
                        ? expectedId == pageId
                        : string.Equals(expectedDisplay, actual, StringComparison.OrdinalIgnoreCase);
                    if (!matches)
                    {
                        mismatches.Add(Msg.Format(ProjectText.HmiEdit_MismatchDisplay, expectedDisplay, pageId, actual));
                    }
                }

                if (expect.Type is not null || expect.Text is not null || expect.Texts is not null || expect.Operand is not null
                    || expect.X is not null || expect.Y is not null || expect.W is not null || expect.H is not null)
                {
                    Error(ProjectIssueCodes.HmiOperationUnsupported, ProjectText.HmiEdit_RenameExpectFields, place);
                    return;
                }

                if (mismatches.Count > 0)
                {
                    Error(ProjectIssueCodes.HmiExpectMismatch, Msg.Format(ProjectText.HmiEdit_ScreenExpectFailed, pageId, string.Join("; ", mismatches)), place);
                    return;
                }
            }

            var name = operation.Name!;
            if (name.Length > HmiEditManifestResolver.MaxDisplayNameLength || name.Any(char.IsControl))
            {
                Error(
                    ProjectIssueCodes.HmiDisplayNameInvalid,
                    Msg.Format(ProjectText.HmiEdit_ScreenNameInvalid, HmiEditManifestResolver.MaxDisplayNameLength),
                    place);
                return;
            }

            var taken = session.CurrentNames.Any(p => p.Key != pageId && string.Equals(p.Value, name, StringComparison.OrdinalIgnoreCase))
                || (_manifest.Displays?.Specs.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) ?? false);
            if (taken)
            {
                Error(ProjectIssueCodes.HmiDisplayNameInvalid, Msg.Format(ProjectText.HmiEdit_ScreenNameTaken, name), place);
                return;
            }

            session.CurrentNames[pageId] = name;
            if (!session.Renames.ContainsKey(pageId))
            {
                session.RenamedPageOrder.Add(pageId);
            }

            session.Renames[pageId] = name;
        }

        // [INTENT AND RATIONALE]
        // After all operations the mirror columns (TouchOprndAddr, VisibleOpAddr) are recalculated from the final rows
        // of HMI_Operands, because stale values cause the build error "2 or more elements with the same touch operand address".
        private void FinishDisplayOperations(HmiEditSession session)
        {
            var updates = new List<PlannedHmiElementUpdate>();
            var dirtyPages = new HashSet<int>();

            foreach (var state in session.States.Values.OrderBy(s => s.Id))
            {
                if (session.Removed.Contains(state.Id))
                {
                    continue;
                }

                SyncMirrors(state);
                var sets = BuildOperandSets(state);
                if (state.Changed.Count == 0 && sets.Count == 0)
                {
                    continue;
                }

                var columns = new Dictionary<string, object?>(StringComparer.Ordinal);
                foreach (var column in ElementColumns.Where(state.Changed.Contains))
                {
                    columns[column] = state.Values[column];
                }

                updates.Add(new PlannedHmiElementUpdate(state.Id, state.Guid, state.DisplayId, columns, sets));
                dirtyPages.Add(state.DisplayId);
            }

            var clones = new List<PlannedHmiClone>();
            foreach (var clone in session.Clones)
            {
                SyncMirrors(clone);
                var overrides = new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["ID"] = clone.Id,
                    ["GUID"] = clone.Guid,
                    ["DisplayID"] = clone.DisplayId,
                    ["GroupID"] = -1,
                    ["DownLoadDirtyBit"] = -1,
                };
                if (_snapshot.Schema is null || _snapshot.Schema.HasColumn("HMI_Elements", "OrderIndex"))
                {
                    overrides["OrderIndex"] = clone.OrderIndex;
                }

                foreach (var column in ElementColumns.Where(clone.Changed.Contains))
                {
                    overrides[column] = clone.Values[column];
                }

                var operands = clone.Operands.Select(o => new PlannedHmiOperand(clone.Id, o.Type, o.Address, o.Purpose)).ToList();
                clones.Add(new PlannedHmiClone(clone.Source.Id, clone.Source.Guid, clone.Id, clone.Guid, clone.DisplayId, overrides, operands));
                dirtyPages.Add(clone.DisplayId);
            }

            foreach (var removal in session.Removals)
            {
                dirtyPages.Add(removal.DisplayId);
            }

            CheckTouchCollisions(session);

            var renames = session.RenamedPageOrder.Select(id => new PlannedDisplayRename(id, session.Renames[id])).ToList();
            foreach (var rename in renames)
            {
                dirtyPages.Add(rename.PageId);
            }

            var dirty = dirtyPages
                .Where(session.Pages.ContainsKey)
                .OrderBy(id => id)
                .Select(id => new PlannedDirtyPage(id, session.Pages[id].Guid))
                .ToList();

            var edits = new PlannedHmiEdits(session.Removals, clones, updates, renames, dirty);
            _hmiElementsEdited = updates.Count;
            _hmiEdits = edits.IsEmpty ? null : edits;
        }

        private static void SyncMirrors(HmiEditState state)
        {
            // [ERROR HANDLING AND EDGE CASES]
            // -2 means a keypad entry field and stays unchanged even with a purpose 2 row in HMI_Operands.
            if (state.Int("TouchOprndAddr") != -2)
            {
                state.Set("TouchOprndAddr", state.Find(2)?.Address ?? -1);
            }

            state.Set("VisibleOpAddr", state.Find(5)?.Address ?? -1);
        }

        private static List<PlannedHmiOperandSet> BuildOperandSets(HmiEditState state)
        {
            var sets = new List<PlannedHmiOperandSet>();
            foreach (var purpose in state.TouchedPurposes.Order())
            {
                var current = state.Find(purpose);
                var before = state.BaselineOperands.FirstOrDefault(o => o.Purpose == purpose);
                if (current == before)
                {
                    continue;
                }

                sets.Add(new PlannedHmiOperandSet(purpose, current?.Type, current?.Address));
            }

            return sets;
        }

        private void CheckTouchCollisions(HmiEditSession session)
        {
            var edited = session.States.Values.Where(s => !session.Removed.Contains(s.Id)).Concat(session.Clones).ToList();
            var editedIds = new HashSet<int>(edited.Select(s => s.Id));
            var reported = new HashSet<(int Display, int Address)>();

            foreach (var state in edited)
            {
                var address = state.Int("TouchOprndAddr");
                if (address < 0 || state.Operands.All(o => o.Purpose != 2))
                {
                    continue;
                }

                var others = edited.Where(o => o.Id != state.Id && o.DisplayId == state.DisplayId && o.Int("TouchOprndAddr") == address)
                    .Select(o => o.Id)
                    .Concat(session.Elements.Values
                        .Where(e => !editedIds.Contains(e.Id) && !session.Removed.Contains(e.Id) && e.DisplayId == state.DisplayId && e.TouchOprndAddr == address)
                        .Select(e => e.Id))
                    .ToList();
                if (others.Count > 0 && reported.Add((state.DisplayId, address)))
                {
                    Error(
                        ProjectIssueCodes.HmiTouchCollision,
                        Msg.Format(ProjectText.HmiEdit_TouchCollision, address, state.DisplayId, state.Id, string.Join(", ", others)),
                        "displays");
                }
            }
        }
    }
}
