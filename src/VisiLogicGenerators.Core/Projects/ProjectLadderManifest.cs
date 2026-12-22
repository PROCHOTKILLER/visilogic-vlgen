using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Serialization;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Operands;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Reference to a rung of an existing subroutine: number and guard comment.</summary>
[Description("Reference to a rung of an existing subroutine. Both fields are required: the number (SeqNum in the source file, from 1, the Return Strip is last) and the rung comment as a guard (compared after trimming spaces, case-sensitive; an empty text means a rung without a comment).")]
public sealed class RungReferenceDefinition
{
    [Description("Rung number in the source file, from 1. All numbers within one subroutine refer to the file state before any operation.")]
    public int? Number { get; set; }

    [Description("Rung comment in the project (guard); a mismatch aborts the plan with code PRJ050. An empty text means a rung without a comment.")]
    public string? Comment { get; set; }
}

/// <summary>Expected rung identity (stripId and fingerprint), checked before an operation on the rung.</summary>
[Description("Expected identity of the rung given in the field 'rung', checked before the operation on that rung. At least one of the fields 'stripId' and 'fingerprint' is required (both values are returned by inspect --section ladder). A mismatch aborts the whole plan with code PRJ043, also with --dry-run, and no file is created.")]
public sealed class RungExpectDefinition
{
    [Description("Expected StripID of the rung in the database (integer >= 1), as in the stripId field of the inspect --section ladder report.")]
    public int? StripId { get; set; }

    [Description("Expected fingerprint of the rung content in the format 'fp1:' followed by 16 hexadecimal digits (field fingerprint of the inspect --section ladder report). The fingerprint does not depend on the comment, label or identifiers (ElementID, StripID), and changes when an operand, a constant value, the type or the geometry of an element changes.")]
    public string? Fingerprint { get; set; }
}

/// <summary>Element coordinates on the rung grid.</summary>
[Description("Element coordinates in a rung: column x and power line y (values from the command inspect --section ladder).")]
public sealed class ElementPositionDefinition
{
    [Description("Column (Xs) of the top left corner of the element, integer >= 0.")]
    public int? X { get; set; }

    [Description("Power line (Ys) of the element, integer >= 0.")]
    public int? Y { get; set; }
}

/// <summary>Expected type (and optionally operand) of the element at the given coordinates.</summary>
[Description("Expectations for the element at the given coordinates; a mismatch aborts the plan with code PRJ054.")]
public sealed class ElementExpectDefinition
{
    [Description("Expected element type (required), a name from the inspect command, e.g. contact-no, contact-nc, contact-rising, contact-falling, coil-direct, coil-set, coil-reset, coil-toggle, compare-lt, compare-gt, compare-eq, compare-le, compare-ge, compare-ne, math-add, math-sub, math-mul, math-div, math-mod, store, inc, dec, call, linearize; an unknown block is fb-<code>.")]
    public string? Type { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Expected operand (optional): an address like 'MB 257' or a numeric constant. The operand of the operation pin 'pin' is checked, and without it the first input operand of the element (the first output one if there are no inputs).")]
    public string? Operand { get; set; }
}

/// <summary>A single operation on the ladder of an existing subroutine.</summary>
[Description("Ladder operation. Field 'op': delete (rung), move (rung + exactly one of before, after, position, optionally toSubroutine: transfer to another subroutine), insert (one of after, before, position + rungs), replace (rung + rungs with one rung), comment (rung + text), rebind (from, to, optionally rung), element (rung, at, expect, action + action fields). Unused fields are ignored.")]
public sealed class LadderOperationDefinition
{
    [Description("Operation kind: delete, move, insert, replace, comment, rebind or element.")]
    public string? Op { get; set; }

    [Description("Target rung (delete, move, replace, comment, element; optional in rebind: absent means the whole subroutine). The Return Strip cannot be a target.")]
    public RungReferenceDefinition? Rung { get; set; }

    [Description("Optional identity check of the rung 'rung' (delete, move, replace, comment, element and rebind with the field 'rung'): stripId and/or fingerprint from inspect --section ladder. A mismatch aborts the plan with code PRJ043. Not allowed without the field 'rung' and with insert.")]
    public RungExpectDefinition? RungExpect { get; set; }

    [Description("Anchor 'before the rung' (move, insert). Pointing at the Return Strip means the end of the subroutine.")]
    public RungReferenceDefinition? Before { get; set; }

    [Description("Anchor 'after the rung' (move, insert). The Return Strip cannot be an 'after' anchor.")]
    public RungReferenceDefinition? After { get; set; }

    [Description("Absolute position (move, insert): the only allowed value is 'end' (at the end, before the rungs from the append section and the Return Strip).")]
    public string? Position { get; set; }

    [Description("Transfer of the rung to another subroutine (move, optional): name of an existing target subroutine (FunctionType 2 or 3, case-insensitive, not _Start, not a new subroutine from the subroutines section and not the same subroutine). The anchors before, after and position then refer to the target subroutine (numbers and guard comments from the source file); before pointing at the Return Strip of the target means the end of the target. A rung with a label cannot be transferred (PRJ059). Omitted means a move within the subroutine.")]
    public string? ToSubroutine { get; set; }

    [Description("Rungs to insert (insert: at least one) or the replacing rung (replace: exactly one; when its 'comment' is omitted, the old comment is kept).")]
    public List<RungDefinition>? Rungs { get; set; }

    [Description("New rung comment (comment), max. 255 characters; an empty text removes the comment.")]
    public string? Text { get; set; }

    [Description("Operand to replace (rebind): an address of type MB, SB, MI, SI, ML, SL, MF, I, O, T, C, MDW or SDW, e.g. 'O 5'.")]
    public string? From { get; set; }

    [Description("Replacing operand (rebind): an address of the same class as 'from' (bit with bit, number with number, T with T, C with C), e.g. 'MB 120'.")]
    public string? To { get; set; }

    [Description("Element coordinates (element): column x and power line y; the element is looked up by (x, y), lines 100 and 101 are skipped.")]
    public ElementPositionDefinition? At { get; set; }

    [Description("Expectations for the element (element, required): type and optionally operand.")]
    public ElementExpectDefinition? Expect { get; set; }

    [Description("Action on the element (element): set-kind (change of variant within a family, field 'kind'), set-operand (field 'operand', optionally 'pin'), remove (contact and compare only, replaced with a line), insert-before or insert-after (field 'element': contact or compare, inserted into an existing horizontal line), add-parallel (field 'branch' required, optionally 'until' and 'untilExpect': adds a parallel OR branch below the element 'at' or below the range from 'at' to 'until' in the same row).")]
    public string? Action { get; set; }

    [Description("New variant (set-kind): contact no, nc, rising, falling; coil direct, inverted, set, reset, toggle; compare lt, gt, eq, le, ge, ne; math add, sub, mul, div, mod. Change only within the same family.")]
    public string? Kind { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("New operand (set-operand): an address or a numeric constant (constant only on an input pin, written as in read fields: a text that does not start with a letter).")]
    public string? Operand { get; set; }

    [Description("Element pin (set-operand): in1..in5 or out1. Omitting it is allowed only when the element has one operand.")]
    public string? Pin { get; set; }

    [Description("Inserted element (insert-before, insert-after): definition like a rung element, type contact or compare.")]
    public ElementDefinition? Element { get; set; }

    [Description("End of the parallel branch range (add-parallel, optional): x and y coordinates of the last element of the range; y must equal 'at.y' and x must not be less than 'at.x'. Omitted means a range of the single element 'at'. Only contacts, compares and horizontal lines without gaps may lie in the range.")]
    public ElementPositionDefinition? Until { get; set; }

    [Description("Expectations for the last element of the range (add-parallel, optional; requires the field 'until'): type and optionally operand; a mismatch aborts the plan with code PRJ054.")]
    public ElementExpectDefinition? UntilExpect { get; set; }

    [Description("Elements of the new parallel branch (add-parallel, required, at least one): contact and compare only, from left to right, without gaps between elements. The total width must not exceed the width of the range; a narrower branch is padded with a horizontal line.")]
    public List<ElementDefinition>? Branch { get; set; }
}

/// <summary>Ladder changes of one existing subroutine.</summary>
[Description("Ladder edit of an existing subroutine (not _Start and not a new one from the subroutines section): operand descriptions for the new rungs and a list of operations performed against the source file state.")]
public sealed class ProjectLadderEntry
{
    [Description("Name of an existing subroutine (FunctionType 2 or 3), case-insensitive. One subroutine may appear in the section only once.")]
    public string? Subroutine { get; set; }

    [Description("Descriptions of the operands used in the new rungs and inserted elements (optional).")]
    public List<SubroutineOperandDefinition>? Operands { get; set; }

    [Description("Non-empty list of operations. Rung numbers refer to the source file, regardless of the order of the operations.")]
    public List<LadderOperationDefinition>? Operations { get; set; }
}

/// <summary>Kind of ladder operation.</summary>
public enum LadderOp
{
    Delete,
    Move,
    Insert,
    Replace,
    Comment,
    Rebind,
    Element,
}

/// <summary>Where a rung is inserted or moved relative to the anchor.</summary>
public enum LadderPlacement
{
    None,
    Before,
    After,
    End,
}

/// <summary>Action on a single rung element.</summary>
public enum ElementAction
{
    None,
    SetKind,
    SetOperand,
    Remove,
    InsertBefore,
    InsertAfter,
    AddParallel,
}

/// <summary>Validated rung reference: number in the source file and guard comment (after <c>Trim</c>).</summary>
/// <param name="StripId">Expected StripID (rungExpect), or null when not required.</param>
/// <param name="Fingerprint">Expected rung fingerprint (lower case), or null when not required.</param>
public sealed record ResolvedRungRef(int Number, string Comment, int? StripId = null, string? Fingerprint = null);

/// <summary>Element pin: input <c>inN</c> (<c>OprndInIdx</c> = N) or output <c>out1</c> (<c>OprndOutIdx</c> = 1).</summary>
public sealed record LadderPin(bool IsOutput, int Index);

/// <summary>Expected type (element code) and optionally operand of an element.</summary>
public sealed record ResolvedElementExpect(int TypeCode, VlxValue? Operand);

/// <summary>Validated ladder operation; which fields are used depends on <see cref="Op"/>.</summary>
/// <param name="Index">Operation number within the manifest entry (from 1), used to locate messages.</param>
/// <param name="Spec">New rungs (insert, replace) or a rung with the inserted element; carries the entry operand descriptions.</param>
/// <param name="KeepComment">Replace: the comment of the new rung is omitted, so the old one is kept.</param>
/// <param name="UntilX">add-parallel: column of the last element of the range (null = single element range).</param>
/// <param name="UntilY">add-parallel: row of the last element of the range (null = single element range).</param>
/// <param name="UntilExpect">add-parallel: expectations for the last element of the range.</param>
/// <param name="Branch">add-parallel: elements of the new branch (contacts and compares only), left to right.</param>
/// <param name="ToSubroutine">move: target subroutine name for a transfer between subroutines (null = local move).</param>
public sealed record ResolvedLadderOperation(
    int Index,
    LadderOp Op,
    ResolvedRungRef? Rung,
    ResolvedRungRef? Anchor,
    LadderPlacement Placement,
    VlxSubroutineSpec? Spec,
    bool KeepComment,
    string? Text,
    VlxValue? From,
    VlxValue? To,
    int X,
    int Y,
    ResolvedElementExpect? Expect,
    ElementAction Action,
    VlxOpcode? Kind,
    VlxValue? Operand,
    LadderPin? Pin,
    VlxElementSpec? Element,
    int? UntilX = null,
    int? UntilY = null,
    ResolvedElementExpect? UntilExpect = null,
    IReadOnlyList<VlxElementSpec>? Branch = null,
    string? ToSubroutine = null);

/// <summary>Validated entry of the <c>ladder</c> section: subroutine, its operand descriptions and operations.</summary>
public sealed record ResolvedLadderEntry(
    int Index,
    string Subroutine,
    IReadOnlyDictionary<(int TypeCode, int Address), VlxOperandInfo> OperandInfo,
    IReadOnlyList<ResolvedLadderOperation> Operations);

/// <summary>Validation of the manifest <c>ladder</c> section: errors are collected, with the location of the entry and operation.</summary>
internal static class LadderManifestResolver
{
    private const int MaxPin = 5;

    private static readonly string[] Actions = ["set-kind", "set-operand", "remove", "insert-before", "insert-after", "add-parallel"];

    private static readonly string[] Operations = ["delete", "move", "insert", "replace", "comment", "rebind", "element"];

    public static List<ResolvedLadderEntry> Resolve(IReadOnlyList<ProjectLadderEntry?>? entries, DefinitionErrors errors)
    {
        var result = new List<ResolvedLadderEntry>();
        for (var i = 0; i < (entries?.Count ?? 0); i++)
        {
            var location = Msg.Format(ManifestText.EntryLocation, "ladder", i + 1);
            var entry = entries![i];
            if (entry is null)
            {
                errors.Add(location, CoreText.Operands_EntryEmpty);
                continue;
            }

            var resolved = ResolveEntry(entry, i + 1, location, errors);
            if (resolved is not null)
            {
                result.Add(resolved);
            }
        }

        return result;
    }

    private static ResolvedLadderEntry? ResolveEntry(ProjectLadderEntry entry, int index, string location, DefinitionErrors errors)
    {
        var before = errors.Count;
        var name = entry.Subroutine?.Trim() ?? string.Empty;
        if (name.Length is 0 or > SubroutineDefinition.MaxNameLength || name.Any(char.IsControl))
        {
            errors.Add(location, Msg.Format(ManifestText.SubroutineNameMissing, SubroutineDefinition.MaxNameLength));
        }

        var info = ResolveOperandInfo(entry, name, location, errors);

        if (entry.Operations is null || entry.Operations.Count == 0)
        {
            errors.Add(location, ManifestText.OperationsMissing);
            return null;
        }

        var operations = new List<ResolvedLadderOperation>();
        for (var j = 0; j < entry.Operations.Count; j++)
        {
            var operation = ResolveOperation(entry.Operations[j], j + 1, Msg.Format(ManifestText.OperationLocation, location, j + 1), name, info, errors);
            if (operation is not null)
            {
                operations.Add(operation);
            }
        }

        return errors.Count > before ? null : new ResolvedLadderEntry(index, name, info, operations);
    }

    // [INTENT AND RATIONALE]
    // The operand descriptions of an entry are checked once (through a dummy single-rung subroutine) and not for every operation,
    // so that an error in a description is not repeated as many times as the entry has operations.
    private static Dictionary<(int TypeCode, int Address), VlxOperandInfo> ResolveOperandInfo(ProjectLadderEntry entry, string name, string location, DefinitionErrors errors)
    {
        if (entry.Operands is null || entry.Operands.Count == 0)
        {
            return new Dictionary<(int TypeCode, int Address), VlxOperandInfo>();
        }

        var dummy = new SubroutineDefinition
        {
            Name = string.IsNullOrEmpty(name) ? "ladder" : name,
            Operands = entry.Operands,
            Rungs = [new RungDefinition { Elements = [], Output = new ElementDefinition { Type = "coil", Operand = "MB 0" } }],
        };

        try
        {
            return new Dictionary<(int TypeCode, int Address), VlxOperandInfo>(dummy.Resolve(location).OperandInfo);
        }
        catch (DefinitionException ex)
        {
            Merge(errors, location, ex);
            return new Dictionary<(int TypeCode, int Address), VlxOperandInfo>();
        }
    }

    private static ResolvedLadderOperation? ResolveOperation(
        LadderOperationDefinition? definition,
        int index,
        string location,
        string subroutine,
        IReadOnlyDictionary<(int TypeCode, int Address), VlxOperandInfo> info,
        DefinitionErrors errors)
    {
        if (definition is null)
        {
            errors.Add(location, ManifestText.OperationEmpty);
            return null;
        }

        var op = definition.Op?.Trim().ToLowerInvariant();
        var kind = op switch
        {
            "delete" => LadderOp.Delete,
            "move" => LadderOp.Move,
            "insert" => LadderOp.Insert,
            "replace" => LadderOp.Replace,
            "comment" => LadderOp.Comment,
            "rebind" => LadderOp.Rebind,
            "element" => LadderOp.Element,
            _ => (LadderOp?)null,
        };

        if (kind is null)
        {
            errors.Add(location, Msg.Format(ManifestText.UnknownOperation, definition.Op, string.Join(", ", Operations)));
            return null;
        }

        var before = errors.Count;
        if (definition.RungExpect is not null && (definition.Rung is null || kind.Value == LadderOp.Insert))
        {
            errors.Add(location, ManifestText.RungExpectRequiresRung);
        }

        if (definition.ToSubroutine is not null && kind.Value != LadderOp.Move)
        {
            errors.Add(location, ManifestText.ToSubroutineOnlyMove);
        }

        var context = new OperationContext(definition, index, location, subroutine, info, errors);
        var resolved = kind.Value switch
        {
            LadderOp.Delete => context.Build(LadderOp.Delete, rung: context.RequiredRung()),
            LadderOp.Move => context.BuildMove(),
            LadderOp.Insert => context.BuildInsert(),
            LadderOp.Replace => context.BuildReplace(),
            LadderOp.Comment => context.BuildComment(),
            LadderOp.Rebind => context.BuildRebind(),
            _ => context.BuildElement(),
        };

        return errors.Count > before ? null : resolved;
    }

    private static void Merge(DefinitionErrors errors, string prefix, DefinitionException exception)
    {
        foreach (var issue in exception.Issues)
        {
            errors.Add(string.IsNullOrEmpty(issue.Location) ? prefix : $"{prefix}, {issue.Location}", issue.Message);
        }
    }

    private sealed class OperationContext(
        LadderOperationDefinition definition,
        int index,
        string location,
        string subroutine,
        IReadOnlyDictionary<(int TypeCode, int Address), VlxOperandInfo> info,
        DefinitionErrors errors)
    {
        private string SafeName => string.IsNullOrEmpty(subroutine) ? "ladder" : subroutine;

        public ResolvedLadderOperation Build(
            LadderOp op,
            ResolvedRungRef? rung = null,
            ResolvedRungRef? anchor = null,
            LadderPlacement placement = LadderPlacement.None,
            VlxSubroutineSpec? spec = null,
            bool keepComment = false,
            string? text = null,
            VlxValue? from = null,
            VlxValue? to = null,
            int x = 0,
            int y = 0,
            ResolvedElementExpect? expect = null,
            ElementAction action = ElementAction.None,
            VlxOpcode? kind = null,
            VlxValue? operand = null,
            LadderPin? pin = null,
            VlxElementSpec? element = null,
            int? untilX = null,
            int? untilY = null,
            ResolvedElementExpect? untilExpect = null,
            IReadOnlyList<VlxElementSpec>? branch = null,
            string? toSubroutine = null) =>
            new(index, op, rung, anchor, placement, spec, keepComment, text, from, to, x, y, expect, action, kind, operand, pin, element, untilX, untilY, untilExpect, branch, toSubroutine);

        public ResolvedRungRef? RequiredRung() => ReadRung(definition.Rung, "rung", required: true);

        public ResolvedLadderOperation BuildMove()
        {
            var rung = RequiredRung();
            var (anchor, placement) = ReadPlacement();
            string? target = null;
            if (definition.ToSubroutine is not null)
            {
                target = definition.ToSubroutine.Trim();
                if (target.Length is 0 or > SubroutineDefinition.MaxNameLength || target.Any(char.IsControl))
                {
                    errors.Add(location, Msg.Format(ManifestText.ToSubroutineLength, SubroutineDefinition.MaxNameLength));
                    target = null;
                }
            }

            return Build(LadderOp.Move, rung: rung, anchor: anchor, placement: placement, toSubroutine: target);
        }

        public ResolvedLadderOperation BuildInsert()
        {
            var (anchor, placement) = ReadPlacement();
            var spec = ReadRungs(1, exact: false);
            return Build(LadderOp.Insert, anchor: anchor, placement: placement, spec: spec);
        }

        public ResolvedLadderOperation BuildReplace()
        {
            var rung = RequiredRung();
            var spec = ReadRungs(1, exact: true);
            var keep = definition.Rungs is { Count: 1 } && definition.Rungs[0] is { Comment: null };
            return Build(LadderOp.Replace, rung: rung, spec: spec, keepComment: keep);
        }

        public ResolvedLadderOperation BuildComment()
        {
            var rung = RequiredRung();
            string? text = null;
            if (definition.Text is null)
            {
                errors.Add(location, ManifestText.CommentTextMissing);
            }
            else
            {
                text = definition.Text.Trim();
                if (text.Length > SubroutineDefinition.MaxCommentLength || text.Any(char.IsControl))
                {
                    errors.Add(location, Msg.Format(ManifestText.CommentTextInvalid, SubroutineDefinition.MaxCommentLength));
                }
            }

            return Build(LadderOp.Comment, rung: rung, text: text);
        }

        public ResolvedLadderOperation BuildRebind()
        {
            var rung = definition.Rung is null ? null : ReadRung(definition.Rung, "rung", required: false);
            var from = ReadAddress(definition.From, "from");
            var to = ReadAddress(definition.To, "to");
            if (from is not null && to is not null && from == to)
            {
                errors.Add(location, ManifestText.RebindSameOperand);
            }

            return Build(LadderOp.Rebind, rung: rung, from: from, to: to);
        }

        public ResolvedLadderOperation BuildElement()
        {
            var rung = RequiredRung();
            var (x, y) = ReadAt();
            var expect = ReadExpect();

            var actionName = definition.Action?.Trim().ToLowerInvariant();
            var action = actionName switch
            {
                "set-kind" => ElementAction.SetKind,
                "set-operand" => ElementAction.SetOperand,
                "remove" => ElementAction.Remove,
                "insert-before" => ElementAction.InsertBefore,
                "insert-after" => ElementAction.InsertAfter,
                "add-parallel" => ElementAction.AddParallel,
                _ => ElementAction.None,
            };

            if (action == ElementAction.None)
            {
                errors.Add(location, Msg.Format(ManifestText.UnknownAction, definition.Action, string.Join(", ", Actions)));
                return Build(LadderOp.Element, rung: rung, x: x, y: y, expect: expect);
            }

            if (action != ElementAction.AddParallel && (definition.Until is not null || definition.UntilExpect is not null || definition.Branch is not null))
            {
                errors.Add(location, ManifestText.AddParallelOnlyFields);
            }

            VlxOpcode? kind = null;
            VlxValue? operand = null;
            LadderPin? pin = null;
            VlxElementSpec? element = null;
            VlxSubroutineSpec? spec = null;
            int? untilX = null;
            int? untilY = null;
            ResolvedElementExpect? untilExpect = null;
            IReadOnlyList<VlxElementSpec>? branch = null;

            switch (action)
            {
                case ElementAction.SetKind:
                    if (VlxElementNames.TryGetKind(definition.Kind, out var opcode))
                    {
                        kind = opcode;
                    }
                    else
                    {
                        errors.Add(location, Msg.Format(ManifestText.KindInvalid, definition.Kind, string.Join(", ", VlxElementNames.KindNames)));
                    }

                    break;
                case ElementAction.SetOperand:
                    pin = ReadPin();
                    operand = ReadValue(definition.Operand, "operand", allowConstant: pin is null || !pin.IsOutput);
                    break;
                case ElementAction.InsertBefore:
                case ElementAction.InsertAfter:
                    (element, spec) = ReadElement();
                    break;
                case ElementAction.AddParallel:
                    (untilX, untilY, untilExpect) = ReadUntil(x, y);
                    branch = ReadBranch();
                    break;
                default:
                    break;
            }

            return Build(
                LadderOp.Element,
                rung: rung,
                spec: spec,
                x: x,
                y: y,
                expect: expect,
                action: action,
                kind: kind,
                operand: operand,
                pin: pin,
                element: element,
                untilX: untilX,
                untilY: untilY,
                untilExpect: untilExpect,
                branch: branch);
        }

        // [INTENT AND RATIONALE]
        // The end of an add-parallel range lies in the same row as 'at' and not earlier; no 'until' means a single element range,
        // and 'untilExpect' without 'until' is an error (there would be nothing to check).
        private (int? X, int? Y, ResolvedElementExpect? Expect) ReadUntil(int atX, int atY)
        {
            if (definition.Until is null)
            {
                if (definition.UntilExpect is not null)
                {
                    errors.Add(location, ManifestText.UntilExpectRequiresUntil);
                }

                return (null, null, null);
            }

            var x = definition.Until.X;
            var y = definition.Until.Y;
            if (x is not >= 0 || y is not >= 0)
            {
                errors.Add(location, ManifestText.UntilRequiresXy);
                return (null, null, null);
            }

            if (y.Value != atY)
            {
                errors.Add(location, Msg.Format(ManifestText.UntilRowMismatch, y.Value, atY));
            }

            if (x.Value < atX)
            {
                errors.Add(location, Msg.Format(ManifestText.UntilColumnBeforeAt, x.Value, atX));
            }

            var expect = definition.UntilExpect is null ? null : ReadExpectOf(definition.UntilExpect, "untilExpect");
            return (x.Value, y.Value, expect);
        }

        private List<VlxElementSpec>? ReadBranch()
        {
            if (definition.Branch is not { Count: > 0 })
            {
                errors.Add(location, ManifestText.BranchMissing);
                return null;
            }

            var ok = true;
            for (var k = 0; k < definition.Branch.Count; k++)
            {
                var type = definition.Branch[k]?.Type?.Trim().ToLowerInvariant();
                if (type is not ("contact" or "compare"))
                {
                    errors.Add(location, Msg.Format(ManifestText.BranchElementType, k + 1, definition.Branch[k]?.Type));
                    ok = false;
                }
            }

            if (!ok)
            {
                return null;
            }

            var spec = ResolveSpec(new SubroutineDefinition
            {
                Name = SafeName,
                Rungs = [new RungDefinition { Elements = definition.Branch, Output = new ElementDefinition { Type = "coil", Operand = "MB 0" } }],
            });

            if (spec is not { Rungs: [{ } rung] })
            {
                return null;
            }

            var elements = new List<VlxElementSpec>();
            foreach (var item in rung.Items)
            {
                if (item is not VlxSingleItem single)
                {
                    errors.Add(location, ManifestText.NestedBranchNotAllowed);
                    return null;
                }

                elements.Add(single.Element);
            }

            return elements;
        }

        private ResolvedRungRef? ReadRung(RungReferenceDefinition? reference, string field, bool required)
        {
            if (reference is null)
            {
                if (required)
                {
                    errors.Add(location, Msg.Format(ManifestText.RungReferenceMissing, field));
                }

                return null;
            }

            var ok = true;
            if (reference.Number is not >= 1)
            {
                errors.Add(location, Msg.Format(ManifestText.RungNumberInvalid, field));
                ok = false;
            }

            if (reference.Comment is null)
            {
                errors.Add(location, Msg.Format(ManifestText.RungCommentMissing, field));
                ok = false;
            }

            if (!string.Equals(field, "rung", StringComparison.Ordinal))
            {
                return ok ? new ResolvedRungRef(reference.Number!.Value, reference.Comment!.Trim()) : null;
            }

            var (stripId, fingerprint, expectOk) = ReadRungExpect();
            return ok && expectOk
                ? new ResolvedRungRef(reference.Number!.Value, reference.Comment!.Trim(), stripId, fingerprint)
                : null;
        }

        // [ERROR HANDLING AND EDGE CASES]
        // rungExpect without any field, stripId < 1 or a badly formatted fingerprint is a manifest error (not PRJ043), because the plan has nothing to compare.
        private (int? StripId, string? Fingerprint, bool Ok) ReadRungExpect()
        {
            var expect = definition.RungExpect;
            if (expect is null)
            {
                return (null, null, true);
            }

            var ok = true;
            if (expect.StripId is null && expect.Fingerprint is null)
            {
                errors.Add(location, ManifestText.RungExpectEmpty);
                return (null, null, false);
            }

            if (expect.StripId is < 1)
            {
                errors.Add(location, ManifestText.RungExpectStripId);
                ok = false;
            }

            string? fingerprint = null;
            if (expect.Fingerprint is not null)
            {
                fingerprint = expect.Fingerprint.Trim().ToLowerInvariant();
                if (!VisiLogicGenerators.Core.Inspection.RungFingerprint.IsValid(fingerprint))
                {
                    errors.Add(location, ManifestText.RungExpectFingerprint);
                    ok = false;
                }
            }

            return (expect.StripId, fingerprint, ok);
        }

        private (ResolvedRungRef? Anchor, LadderPlacement Placement) ReadPlacement()
        {
            var count = (definition.Before is null ? 0 : 1) + (definition.After is null ? 0 : 1) + (definition.Position is null ? 0 : 1);
            if (count != 1)
            {
                errors.Add(location, ManifestText.PlacementExactlyOne);
                return (null, LadderPlacement.None);
            }

            if (definition.Before is not null)
            {
                return (ReadRung(definition.Before, "before", required: true), LadderPlacement.Before);
            }

            if (definition.After is not null)
            {
                return (ReadRung(definition.After, "after", required: true), LadderPlacement.After);
            }

            if (!string.Equals(definition.Position?.Trim(), "end", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(location, Msg.Format(ManifestText.PositionOnlyEnd, definition.Position));
                return (null, LadderPlacement.None);
            }

            return (null, LadderPlacement.End);
        }

        private VlxSubroutineSpec? ReadRungs(int minimum, bool exact)
        {
            var count = definition.Rungs?.Count ?? 0;
            if (count < minimum || (exact && count != minimum))
            {
                errors.Add(location, Msg.Format(exact ? ManifestText.RungsExactly : ManifestText.RungsAtLeast, minimum));
                return null;
            }

            return ResolveSpec(new SubroutineDefinition { Name = SafeName, Rungs = definition.Rungs });
        }

        private VlxSubroutineSpec? ResolveSpec(SubroutineDefinition source)
        {
            try
            {
                var spec = source.Resolve(location);
                return spec with { OperandInfo = new Dictionary<(int TypeCode, int Address), VlxOperandInfo>(info) };
            }
            catch (DefinitionException ex)
            {
                Merge(errors, location, ex);
                return null;
            }
        }

        private (VlxElementSpec? Element, VlxSubroutineSpec? Spec) ReadElement()
        {
            var source = definition.Element;
            if (source is null)
            {
                errors.Add(location, ManifestText.InsertedElementMissing);
                return (null, null);
            }

            var type = source.Type?.Trim().ToLowerInvariant();
            if (type is not ("contact" or "compare"))
            {
                errors.Add(location, Msg.Format(ManifestText.InsertedElementType, source.Type));
                return (null, null);
            }

            var wrapper = new SubroutineDefinition
            {
                Name = SafeName,
                Rungs = [new RungDefinition { Elements = [source], Output = new ElementDefinition { Type = "coil", Operand = "MB 0" } }],
            };

            var spec = ResolveSpec(wrapper);
            return spec is { Rungs: [{ Items: [VlxSingleItem { Element: var element }] }] } ? (element, spec) : (null, null);
        }

        private (int X, int Y) ReadAt()
        {
            if (definition.At is null)
            {
                errors.Add(location, ManifestText.AtMissing);
                return (0, 0);
            }

            var x = definition.At.X;
            var y = definition.At.Y;
            if (x is not >= 0 || y is not >= 0)
            {
                errors.Add(location, ManifestText.AtRequiresXy);
                return (0, 0);
            }

            return (x.Value, y.Value);
        }

        private ResolvedElementExpect? ReadExpect()
        {
            if (definition.Expect is null)
            {
                errors.Add(location, ManifestText.ExpectMissing);
                return null;
            }

            return ReadExpectOf(definition.Expect, "expect");
        }

        private ResolvedElementExpect? ReadExpectOf(ElementExpectDefinition source, string field)
        {
            if (!VlxElementNames.TryGetCode(source.Type, out var code))
            {
                errors.Add(location, Msg.Format(ManifestText.ElementTypeUnknown, field, source.Type));
                return null;
            }

            VlxValue? operand = null;
            if (!string.IsNullOrWhiteSpace(source.Operand))
            {
                operand = ReadValue(source.Operand, $"{field}.operand", allowConstant: true);
                if (operand is null)
                {
                    return null;
                }
            }

            return new ResolvedElementExpect(code, operand);
        }

        private LadderPin? ReadPin()
        {
            if (string.IsNullOrWhiteSpace(definition.Pin))
            {
                return null;
            }

            var text = definition.Pin.Trim().ToLowerInvariant();
            if (text == "out1")
            {
                return new LadderPin(true, 1);
            }

            if (text.Length == 3 && text.StartsWith("in", StringComparison.Ordinal) && char.IsAsciiDigit(text[2]) && text[2] - '0' is >= 1 and <= MaxPin)
            {
                return new LadderPin(false, text[2] - '0');
            }

            errors.Add(location, Msg.Format(ManifestText.PinInvalid, definition.Pin, MaxPin));
            return null;
        }

        private VlxValue? ReadAddress(string? text, string field) => ReadValue(text, field, allowConstant: false);

        private VlxValue? ReadValue(string? text, string field, bool allowConstant)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                errors.Add(location, Msg.Format(ManifestText.FieldMissing, field));
                return null;
            }

            var trimmed = text.Trim();
            if (!char.IsAsciiLetter(trimmed[0]))
            {
                if (!allowConstant)
                {
                    errors.Add(location, Msg.Format(ManifestText.ConstantNotAllowed, field, trimmed));
                    return null;
                }

                if (!decimal.TryParse(trimmed, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
                {
                    errors.Add(location, Msg.Format(ManifestText.NotAddressNorNumber, field, trimmed));
                    return null;
                }

                return VlxValue.ForConstant(number);
            }

            if (!OperandAddress.TryParse(trimmed, out var address, out var error))
            {
                errors.Add(location, $"'{field}': {error}");
                return null;
            }

            if (!VlxOperandTypes.TryGetCode(address.Type, out var code))
            {
                errors.Add(location, Msg.Format(ManifestText.FieldUnsupportedType, field, address.Type, string.Join(", ", VlxOperandTypes.KnownTypes)));
                return null;
            }

            if (address.Index >= OperandsCsvFormat.AddressCount)
            {
                errors.Add(location, Msg.Format(ManifestText.FieldAddressOutOfRange, field, address, OperandsCsvFormat.AddressCount - 1));
                return null;
            }

            return new VlxValue(code, address.Index);
        }
    }
}
