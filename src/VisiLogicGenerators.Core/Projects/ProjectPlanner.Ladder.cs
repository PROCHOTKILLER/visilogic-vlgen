using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Projects;

public static partial class ProjectPlanner
{
    /// <summary>Mutable planning state of one edited subroutine (collected changes and insertion points relative to anchors).</summary>
    private sealed class LadderWork
    {
        public List<PlannedProjectStrip> NewStrips { get; } = [];

        public List<PlannedProjectStrip> ReplacedStrips { get; } = [];

        public Dictionary<int, string> Comments { get; } = [];

        public Dictionary<int, LadderStripModel> Models { get; } = [];

        public Dictionary<int, bool> Dirty { get; } = [];

        public Dictionary<int, List<int>> Before { get; } = [];

        public Dictionary<int, List<int>> After { get; } = [];

        public List<int> End { get; } = [];

        public void MarkDirty(int stripId, bool clearCaches) => Dirty[stripId] = clearCaches || Dirty.GetValueOrDefault(stripId);

        public void Place(LadderPlacement placement, int? anchorId, int stripId)
        {
            if (placement == LadderPlacement.End || anchorId is null)
            {
                End.Add(stripId);
                return;
            }

            var target = placement == LadderPlacement.Before ? Before : After;
            if (!target.TryGetValue(anchorId.Value, out var list))
            {
                list = [];
                target[anchorId.Value] = list;
            }

            list.Add(stripId);
        }
    }

    private sealed partial class Builder
    {
        private const int FamilyCompareHeight = 10;

        private readonly List<PlannedLadderEdit> _ladderEdits = [];
        private readonly LadderStats _ladderStats = new();
        private readonly List<LadderContext> _ladderContexts = [];
        private readonly Dictionary<int, LadderContext> _contextsByFuncId = [];
        private readonly List<PlannedStripTransfer> _ladderTransfers = [];

        private ILookup<int, SnapshotElement>? _elementsByStrip;
        private ILookup<int, SnapshotBinding>? _bindingsByElement;
        private Dictionary<int, SnapshotRiseFall>? _riseByElement;
        private Dictionary<(int, int), int>? _writerCounts;
        private Dictionary<int, string?>? _fingerprintConstants;
        private Dictionary<int, string?>? _fingerprintNames;

        private ILookup<int, SnapshotElement> ElementsByStrip => _elementsByStrip ??= _snapshot.Elements.ToLookup(e => e.StripId);

        private ILookup<int, SnapshotBinding> BindingsByElement => _bindingsByElement ??= _snapshot.Bindings.ToLookup(b => b.ElementId);

        private Dictionary<int, SnapshotRiseFall> RiseByElement => _riseByElement ??= IndexRiseFalls(_snapshot.RiseFalls);

        private Dictionary<(int, int), int> WriterCounts => _writerCounts ??= _snapshot.Bindings
            .Where(b => b.OutIdx > 0 && IsWriterType(b.Type))
            .GroupBy(b => (b.Type, b.Address))
            .ToDictionary(g => g.Key, g => g.Count());

        private static Dictionary<int, SnapshotRiseFall> IndexRiseFalls(IReadOnlyList<SnapshotRiseFall> rows)
        {
            var result = new Dictionary<int, SnapshotRiseFall>();
            foreach (var row in rows)
            {
                result.TryAdd(row.ElementId, row);
            }

            return result;
        }

        private static bool IsWriterType(int type) => type != VlxOperandTypes.Constant && type != VlxOperandTypes.SubroutineCall;

        private static string CommentOf(SnapshotStrip strip) => strip.Comment.Replace("\0", string.Empty, StringComparison.Ordinal).Trim();

        // [INTENT AND RATIONALE]
        // Phase 1 of the ladder section runs BEFORE any CheckWrites: it checks rung references (number + guard comment),
        // operation conflicts and releases operands written only by deleted or replaced rungs, so that new rungs
        // with the same write do not get a false PRJ011 warning.
        private void PrepareLadder()
        {
            if (_manifest.Ladder.Count == 0)
            {
                return;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var explicitContexts = new List<LadderContext>();
            foreach (var entry in _manifest.Ladder)
            {
                var place = Msg.Format(ProjectText.Ladder_PlaceSubroutine, entry.Subroutine);
                if (!seen.Add(entry.Subroutine))
                {
                    Error(ProjectIssueCodes.LadderConflict, Msg.Format(ProjectText.Ladder_DuplicateSubroutine, entry.Subroutine), place);
                    continue;
                }

                var function = _snapshot.Functions.FirstOrDefault(f => string.Equals(f.Name, entry.Subroutine, StringComparison.OrdinalIgnoreCase));
                var isNewName = _manifest.Subroutines.Any(s => string.Equals(s.Name, entry.Subroutine, StringComparison.OrdinalIgnoreCase));
                if (function is null || isNewName)
                {
                    Error(ProjectIssueCodes.FunctionNotEditable, Msg.Format(ProjectText.Ladder_SubroutineMissing, entry.Subroutine), place);
                    continue;
                }

                if (function.FunctionType is not (2 or 3))
                {
                    Error(
                        ProjectIssueCodes.FunctionNotEditable,
                        Msg.Format(ProjectText.Ladder_SubroutineNotEditable, entry.Subroutine, function.FunctionType),
                        place);
                    continue;
                }

                var strips = _snapshot.Strips.Where(s => s.FuncId == function.FuncId).OrderBy(s => s.SeqNum).ToList();
                if (strips.Count == 0)
                {
                    Error(ProjectIssueCodes.FunctionNotEditable, Msg.Format(ProjectText.Ladder_NoRungs, entry.Subroutine), place);
                    continue;
                }

                var context = new LadderContext(entry, function, strips);
                _contextsByFuncId[function.FuncId] = context;
                explicitContexts.Add(context);
                _ladderContexts.Add(context);
            }

            // [ARCHITECTURE AND ADR]
            // All explicit contexts are created before steps are resolved, so a move target is found regardless of
            // the order of entries in the manifest. A target without its own ladder entry gets an implicit context (appended to the list).
            foreach (var context in explicitContexts)
            {
                ResolveLadderSteps(context);
            }

            CheckTransferAnchors();
            foreach (var context in _ladderContexts.Where(c => c.Valid))
            {
                ReleaseRemovedWriters(context);
            }
        }

        // [ERROR HANDLING AND EDGE CASES]
        // A move target must be an existing subroutine of type 2 or 3, different from the source and not a new one from the subroutines section.
        // Every violation is PRJ059 (plan rejected), and the caller invalidates the source context.
        private LadderContext? ResolveTransferTarget(LadderContext source, string name, string place)
        {
            var function = _snapshot.Functions.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
            var isNewName = _manifest.Subroutines.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (function is null || isNewName)
            {
                Error(ProjectIssueCodes.RungTransferInvalid, Msg.Format(ProjectText.Ladder_TargetMissing, place, name));
                return null;
            }

            if (function.FuncId == source.Function.FuncId)
            {
                Error(ProjectIssueCodes.RungTransferInvalid, Msg.Format(ProjectText.Ladder_TargetIsSource, place, name));
                return null;
            }

            if (function.FunctionType is not (2 or 3))
            {
                Error(
                    ProjectIssueCodes.RungTransferInvalid,
                    Msg.Format(ProjectText.Ladder_TargetTypeInvalid, place, name, function.FunctionType));
                return null;
            }

            if (_contextsByFuncId.TryGetValue(function.FuncId, out var existing))
            {
                return existing;
            }

            var strips = _snapshot.Strips.Where(s => s.FuncId == function.FuncId).OrderBy(s => s.SeqNum).ToList();
            if (strips.Count == 0)
            {
                Error(ProjectIssueCodes.RungTransferInvalid, Msg.Format(ProjectText.Ladder_TargetNoRungs, place, name));
                return null;
            }

            var entry = new ResolvedLadderEntry(0, function.Name, new Dictionary<(int TypeCode, int Address), VlxOperandInfo>(), []);
            var implicitContext = new LadderContext(entry, function, strips) { IsImplicit = true };
            _contextsByFuncId[function.FuncId] = implicitContext;
            _ladderContexts.Add(implicitContext);
            return implicitContext;
        }

        // [ERROR HANDLING AND EDGE CASES]
        // An anchor in the target subroutine must not be deleted or moved there. The check has to run after all entries
        // are resolved, because the target's Deleted and Moved sets are only filled in its own CheckLadderConflicts.
        private void CheckTransferAnchors()
        {
            foreach (var context in _ladderContexts)
            {
                foreach (var step in context.Steps.Where(s => s.Target is not null && s.Anchor is not null))
                {
                    var target = step.Target!;
                    var anchor = step.Anchor!;
                    if (target.Deleted.Contains(anchor.StripId) || target.Moved.Contains(anchor.StripId))
                    {
                        LadderConflict(
                            context,
                            step,
                            Msg.Format(ProjectText.Ladder_TargetAnchorChanged, target.NumberOf(anchor), target.Function.Name));
                    }
                }
            }
        }

        // [INTENT AND RATIONALE]
        // owner is the context invalidated on a reference error. For an anchor in the target subroutine this is the source
        // context, not the target (an error in the source manifest must not block editing of the target).
        private SnapshotStrip? ResolveRung(LadderContext context, ResolvedRungRef reference, string place, string field, LadderContext? owner = null)
        {
            var failed = owner ?? context;
            if (reference.Number < 1 || reference.Number > context.Strips.Count)
            {
                Error(
                    ProjectIssueCodes.RungGuardMismatch,
                    Msg.Format(ProjectText.Ladder_RungOutOfRange, place, field, reference.Number, context.Strips.Count));
                failed.Valid = false;
                return null;
            }

            var strip = context.Strips[reference.Number - 1];
            var actual = CommentOf(strip);
            if (!string.Equals(actual, reference.Comment, StringComparison.Ordinal))
            {
                Error(
                    ProjectIssueCodes.RungGuardMismatch,
                    Msg.Format(ProjectText.Ladder_CommentMismatch, place, field, reference.Number, reference.Comment, actual));
                failed.Valid = false;
                return null;
            }

            if (!CheckRungExpect(failed, reference, strip, place, field))
            {
                return null;
            }

            return strip;
        }

        // [INTENT AND RATIONALE]
        // rungExpect (stripId and/or fingerprint from inspect) confirms that the rung number still points to the same rung the agent saw.
        // A mismatch ends with error PRJ043 (plan rejected also with --dry-run), so nothing is written.
        private bool CheckRungExpect(LadderContext context, ResolvedRungRef reference, SnapshotStrip strip, string place, string field)
        {
            if (reference.StripId is { } expectedId && expectedId != strip.StripId)
            {
                Error(
                    ProjectIssueCodes.RungExpectMismatch,
                    Msg.Format(ProjectText.Ladder_StripIdMismatch, place, field, reference.Number, expectedId, strip.StripId));
                context.Valid = false;
                return false;
            }

            if (reference.Fingerprint is { } expectedFingerprint)
            {
                var actual = FingerprintOf(strip);
                if (!string.Equals(actual, expectedFingerprint, StringComparison.Ordinal))
                {
                    Error(
                        ProjectIssueCodes.RungExpectMismatch,
                        Msg.Format(ProjectText.Ladder_FingerprintMismatch, place, field, reference.Number, expectedFingerprint, actual));
                    context.Valid = false;
                    return false;
                }
            }

            return true;
        }

        private string FingerprintOf(SnapshotStrip strip)
        {
            _fingerprintConstants ??= IndexFingerprintConstants();
            _fingerprintNames ??= IndexFingerprintNames();
            var constants = _fingerprintConstants;
            var names = _fingerprintNames;
            return Inspection.RungFingerprint.Compute(ElementsByStrip[strip.StripId].Select(e => new Inspection.FingerprintElement(
                e.Type,
                e.Xs,
                e.Ys,
                e.Dx,
                e.Dy,
                e.Flow,
                BindingsByElement[e.ElementId]
                    .Select(b => new Inspection.FingerprintPin(
                        b.InIdx,
                        b.OutIdx,
                        Inspection.RungFingerprint.OperandText(
                            b.Type,
                            b.Address,
                            address => constants.GetValueOrDefault(address),
                            address => names.GetValueOrDefault(address))))
                    .ToList())));
        }

        private Dictionary<int, string?> IndexFingerprintConstants()
        {
            var result = new Dictionary<int, string?>();
            foreach (var constant in _snapshot.Constants)
            {
                result.TryAdd(constant.Address, Inspection.RungFingerprint.NormalizeConstant(constant.Value));
            }

            return result;
        }

        private Dictionary<int, string?> IndexFingerprintNames()
        {
            var result = new Dictionary<int, string?>();
            foreach (var function in _snapshot.Functions)
            {
                result.TryAdd(function.FuncId, Inspection.RungFingerprint.NormalizeName(function.Name));
            }

            return result;
        }

        private void ResolveLadderSteps(LadderContext context)
        {
            foreach (var op in context.Entry.Operations)
            {
                var place = Msg.Format(ProjectText.Ladder_PlaceOperation, context.Function.Name, op.Index);
                SnapshotStrip? strip = null;
                SnapshotStrip? anchor = null;
                var placement = op.Placement;
                var ok = true;

                var transfer = op.ToSubroutine is not null;
                LadderContext? target = null;
                if (transfer)
                {
                    target = ResolveTransferTarget(context, op.ToSubroutine!, place);
                    ok = target is not null;
                }

                if (op.Rung is not null)
                {
                    strip = ResolveRung(context, op.Rung, place, "rung");
                    ok = strip is not null && ok;
                    if (strip is { IsReturn: true } && op.Op != LadderOp.Rebind)
                    {
                        Error(ProjectIssueCodes.ReturnStripProtected, Msg.Format(ProjectText.Ladder_ReturnStripTarget, place, op.Rung.Number, op.Op));
                        ok = false;
                    }
                }

                if (op.Anchor is not null && (!transfer || target is not null))
                {
                    var anchorField = placement == LadderPlacement.Before ? "before" : "after";
                    if (target is not null)
                    {
                        anchorField = Msg.Format(ProjectText.Ladder_AnchorFieldTarget, anchorField, target.Function.Name);
                    }

                    anchor = ResolveRung(target ?? context, op.Anchor, place, anchorField, context);
                    if (anchor is null)
                    {
                        ok = false;
                    }
                    else if (anchor.IsReturn)
                    {
                        if (placement == LadderPlacement.After)
                        {
                            Error(ProjectIssueCodes.ReturnStripProtected, Msg.Format(ProjectText.Ladder_AfterReturnStrip, place, op.Anchor.Number));
                            ok = false;
                        }
                        else
                        {
                            anchor = null;
                            placement = LadderPlacement.End;
                        }
                    }
                }

                if (!ok)
                {
                    context.Valid = false;
                    continue;
                }

                if (target is not null)
                {
                    target.Sources.Add(context);
                }

                context.Steps.Add(new LadderStep(op, place, strip, anchor, placement, target));
            }

            CheckLadderConflicts(context);
        }

        private void LadderConflict(LadderContext context, LadderStep step, string text)
        {
            Error(ProjectIssueCodes.LadderConflict, $"{step.Place}: {text}");
            context.Valid = false;
        }

        private void CheckLadderConflicts(LadderContext context)
        {
            var structural = new HashSet<int>();
            foreach (var step in context.Steps.Where(s => s.Op.Op is LadderOp.Delete or LadderOp.Replace or LadderOp.Move))
            {
                var strip = step.Strip!;
                if (!structural.Add(strip.StripId))
                {
                    LadderConflict(context, step, Msg.Format(ProjectText.Ladder_RungInMultipleOperations, context.NumberOf(strip)));
                    continue;
                }

                var target = step.Op.Op switch
                {
                    LadderOp.Delete => context.Deleted,
                    LadderOp.Replace => context.Replaced,
                    _ => context.Moved,
                };
                target.Add(strip.StripId);

                if (!string.IsNullOrWhiteSpace(strip.Label) && step.Target is not null)
                {
                    Error(
                        ProjectIssueCodes.RungTransferInvalid,
                        Msg.Format(ProjectText.Ladder_LabelledRungTransfer, step.Place, context.NumberOf(strip), strip.Label.Trim()));
                    context.Valid = false;
                }
                else if (!string.IsNullOrWhiteSpace(strip.Label))
                {
                    Warning(
                        ProjectIssueCodes.LabelledRungChanged,
                        Msg.Format(ProjectText.Ladder_LabelledRungChanged, step.Place, context.NumberOf(strip), strip.Label.Trim()));
                }
            }

            foreach (var step in context.Steps)
            {
                if (step.Strip is not null && step.Op.Op is LadderOp.Comment or LadderOp.Element or LadderOp.Rebind)
                {
                    if (context.Deleted.Contains(step.Strip.StripId))
                    {
                        LadderConflict(context, step, Msg.Format(ProjectText.Ladder_RungDeletedElsewhere, context.NumberOf(step.Strip)));
                    }
                    else if (context.Replaced.Contains(step.Strip.StripId))
                    {
                        LadderConflict(context, step, Msg.Format(ProjectText.Ladder_RungReplaced, context.NumberOf(step.Strip)));
                    }
                }

                if (step.Anchor is not null && step.Target is null && (context.Deleted.Contains(step.Anchor.StripId) || context.Moved.Contains(step.Anchor.StripId)))
                {
                    LadderConflict(context, step, Msg.Format(ProjectText.Ladder_AnchorChanged, context.NumberOf(step.Anchor)));
                }
            }
        }

        private void ReleaseRemovedWriters(LadderContext context)
        {
            foreach (var stripId in context.Deleted.Concat(context.Replaced))
            {
                foreach (var element in ElementsByStrip[stripId])
                {
                    foreach (var binding in BindingsByElement[element.ElementId])
                    {
                        if (binding.OutIdx > 0 && IsWriterType(binding.Type))
                        {
                            ReleaseWriter((binding.Type, binding.Address));
                        }
                    }
                }
            }
        }

        private void ReleaseWriter((int Type, int Address) key)
        {
            var counts = WriterCounts;
            if (counts.TryGetValue(key, out var count) && count > 0)
            {
                counts[key] = count - 1;
                if (count == 1)
                {
                    _written.Remove(key);
                }
            }
        }

        private void AcquireWriter((int Type, int Address) key, string place)
        {
            var counts = WriterCounts;
            counts[key] = counts.GetValueOrDefault(key) + 1;
            if (!_written.Add(key) && _writeWarned.Add(key))
            {
                Warning(
                    ProjectIssueCodes.MultipleWrite,
                    Msg.Format(ProjectText.Planner_MultipleWrite, key.Type, key.Address),
                    place);
            }
        }

        // [ARCHITECTURE AND ADR]
        // Steps of all subroutines are planned before a target edit is completed: a move writes the rung into the target's
        // LadderWork, so the target's CompleteLadderEdit can run only after all its sources are planned. Without moves
        // the edits complete in the same order as the steps, which determines the numbering of new identifiers.
        private void PlanLadder()
        {
            var contexts = _ladderContexts.Where(c => c.Valid).ToList();
            var stepped = new HashSet<LadderContext>();
            var completed = new HashSet<LadderContext>();
            foreach (var context in contexts)
            {
                PlanLadderSteps(context);
                stepped.Add(context);
                CompleteReadyLadders(contexts, stepped, completed);
            }
        }

        private void CompleteReadyLadders(List<LadderContext> contexts, HashSet<LadderContext> stepped, HashSet<LadderContext> completed)
        {
            foreach (var context in contexts)
            {
                if (completed.Contains(context) || !stepped.Contains(context) || context.Sources.Any(s => s.Valid && !stepped.Contains(s)))
                {
                    continue;
                }

                completed.Add(context);
                if (context.IsImplicit && context.InboundTransfers == 0)
                {
                    continue;
                }

                _ladderEdits.Add(CompleteLadderEdit(context, context.Work));
            }
        }

        private void PlanTransfer(LadderContext context, LadderStep step)
        {
            var target = step.Target!;
            if (!target.Valid)
            {
                return;
            }

            var stripId = step.Strip!.StripId;
            _ladderStats.Transferred++;
            target.Work.Place(step.Placement, step.Anchor?.StripId, stripId);
            target.Work.MarkDirty(stripId, clearCaches: true);
            target.InboundTransfers++;
            _ladderTransfers.Add(new PlannedStripTransfer(stripId, context.Function.FuncId, target.Function.FuncId));
        }

        private void PlanLadderSteps(LadderContext context)
        {
            var work = context.Work;
            foreach (var step in context.Steps)
            {
                switch (step.Op.Op)
                {
                    case LadderOp.Delete:
                        _ladderStats.Deleted++;
                        break;
                    case LadderOp.Move when step.Target is not null:
                        PlanTransfer(context, step);
                        break;
                    case LadderOp.Move:
                        _ladderStats.Moved++;
                        work.Place(step.Placement, step.Anchor?.StripId, step.Strip!.StripId);
                        work.MarkDirty(step.Strip.StripId, clearCaches: false);
                        break;
                    case LadderOp.Insert:
                        PlanInsert(context, step, work);
                        break;
                    case LadderOp.Replace:
                        PlanReplace(context, step, work);
                        break;
                    case LadderOp.Comment:
                        work.Comments[step.Strip!.StripId] = step.Op.Text ?? string.Empty;
                        work.MarkDirty(step.Strip.StripId, clearCaches: false);
                        _ladderStats.CommentsChanged++;
                        break;
                    case LadderOp.Rebind:
                        PlanRebind(context, step, work);
                        break;
                    default:
                        PlanElementOperation(context, step, work);
                        break;
                }
            }
        }

        private bool RejectNewSubroutineCalls(VlxSubroutineSpec spec, string place)
        {
            if (_options.CanCreateFunctions || !spec.Rungs.Any(r => CallsOf(r).Any(_newNames.Contains)))
            {
                return false;
            }

            Error(ToolIssueCodes.InputInvalid, ProjectText.Ladder_NewSubroutineCall, place);
            return true;
        }

        private void PlanInsert(LadderContext context, LadderStep step, LadderWork work)
        {
            var spec = step.Op.Spec!;
            if (RejectNewSubroutineCalls(spec, step.Place))
            {
                return;
            }

            CheckBindings(spec, step.Place);
            CheckCalls(spec, step.Place);
            CheckWrites(spec, step.Place);

            try
            {
                var built = BuildStrips(spec, context.Function.FuncId, includeReturn: false, firstSequence: LadderSequenceBase + work.NewStrips.Count + 1);
                foreach (var strip in built)
                {
                    work.NewStrips.Add(strip);
                    work.Place(step.Placement, step.Anchor?.StripId, strip.StripId);
                }

                _ladderStats.Inserted += built.Count;
            }
            catch (InvalidDataException ex)
            {
                Error(ToolIssueCodes.InputInvalid, ex.Message, step.Place);
            }
        }

        private void PlanReplace(LadderContext context, LadderStep step, LadderWork work)
        {
            var spec = step.Op.Spec!;
            if (RejectNewSubroutineCalls(spec, step.Place))
            {
                return;
            }

            CheckBindings(spec, step.Place);
            CheckCalls(spec, step.Place);
            CheckWrites(spec, step.Place);

            try
            {
                var built = BuildStrips(spec, context.Function.FuncId, includeReturn: false, firstSequence: LadderSequenceBase + work.NewStrips.Count + 1);
                var fresh = built[0];

                // [INTENT AND RATIONALE]
                // A replaced rung keeps its StripID (jumps and references point to the identifier), so the number assigned
                // by BuildStrips returns to the pool if it was the last one issued.
                if (fresh.StripId == _nextStrip - 1)
                {
                    _nextStrip--;
                }

                var old = step.Strip!;
                work.ReplacedStrips.Add(fresh with
                {
                    StripId = old.StripId,
                    SeqNum = old.SeqNum,
                    Comment = step.Op.KeepComment ? CommentOf(old) : fresh.Comment,
                    Elements = fresh.Elements.Select(e => e with { StripId = old.StripId }).ToList(),
                    RiseFalls = fresh.RiseFalls.Select(r => r with { StripId = old.StripId }).ToList(),
                });
                work.MarkDirty(old.StripId, clearCaches: true);
                _ladderStats.Replaced++;
            }
            catch (InvalidDataException ex)
            {
                Error(ToolIssueCodes.InputInvalid, ex.Message, step.Place);
            }
        }

        private static int OperandClassOf(int typeCode) => typeCode switch
        {
            1 or 2 or 9 or 10 => 1,
            3 or 4 or 5 or 6 or 7 or 16 or 36 => 2,
            11 => 3,
            12 => 4,
            _ => 0,
        };

        private void PlanRebind(LadderContext context, LadderStep step, LadderWork work)
        {
            var source = step.Op.From!;
            var to = step.Op.To!;
            var fromClass = OperandClassOf(source.TypeCode);
            var toClass = OperandClassOf(to.TypeCode);
            if (fromClass != toClass || (fromClass == 0 && source.TypeCode != to.TypeCode))
            {
                Error(
                    ProjectIssueCodes.OperandClassMismatch,
                    Msg.Format(ProjectText.Ladder_OperandClassMismatch, step.Place, source.TypeCode, to.TypeCode));
                return;
            }

            List<SnapshotStrip> targets = step.Strip is not null
                ? [step.Strip]
                : context.Strips.Where(s => !s.IsReturn && !context.Deleted.Contains(s.StripId) && !context.Replaced.Contains(s.StripId)).ToList();

            var fromKey = (source.TypeCode, source.Address);
            var toKey = (to.TypeCode, to.Address);
            var hits = 0;
            foreach (var strip in targets)
            {
                var model = GetModel(work, strip.StripId);
                var stripHits = 0;
                foreach (var element in model.Elements.Where(e => !e.Deleted))
                {
                    foreach (var binding in element.Bindings.Where(b => b.Type == source.TypeCode && b.Address == source.Address))
                    {
                        binding.Type = to.TypeCode;
                        binding.Address = to.Address;
                        stripHits++;
                        if (binding.OutIdx > 0)
                        {
                            ReleaseWriter(fromKey);
                            AcquireWriter(toKey, step.Place);
                        }
                    }
                }

                if (stripHits > 0)
                {
                    work.MarkDirty(strip.StripId, clearCaches: false);
                }

                hits += stripHits;
            }

            if (hits == 0)
            {
                Error(ProjectIssueCodes.RebindNoMatch, Msg.Format(ProjectText.Ladder_RebindNoMatch, step.Place, source.TypeCode, source.Address));
                return;
            }

            TouchWithInfo(context.Entry, to.TypeCode, to.Address);
            _ladderStats.ElementsEdited += hits;
        }

        private void TouchWithInfo(ResolvedLadderEntry entry, int type, int address)
        {
            var info = entry.OperandInfo.TryGetValue((type, address), out var found) ? found : null;
            var description = info?.Description;
            decimal? preset = type == 11 && info is not null && info.PresetValue != 0m ? info.PresetValue : null;
            Touch(type, address, string.IsNullOrEmpty(description) ? null : description, preset);
        }

        private LadderStripModel GetModel(LadderWork work, int stripId)
        {
            if (!work.Models.TryGetValue(stripId, out var model))
            {
                model = BuildModel(stripId);
                work.Models[stripId] = model;
            }

            return model;
        }

        private LadderStripModel BuildModel(int stripId)
        {
            var model = new LadderStripModel(stripId, _snapshot.Strips.FirstOrDefault(s => s.StripId == stripId)?.Height ?? 0);
            foreach (var row in ElementsByStrip[stripId].OrderBy(e => e.Ys).ThenBy(e => e.Xs).ThenBy(e => e.ElementId))
            {
                var element = new LadderElement
                {
                    Id = row.ElementId,
                    Type = row.Type,
                    Xs = row.Xs,
                    Ys = row.Ys,
                    Dx = row.Dx,
                    Dy = row.Dy,
                    Flow = row.Flow,
                    OriginalType = row.Type,
                    OriginalXs = row.Xs,
                    OriginalYs = row.Ys,
                    OriginalDx = row.Dx,
                    OriginalDy = row.Dy,
                    RiseFallId = RiseByElement.TryGetValue(row.ElementId, out var rise) ? rise.RiseFallId : null,
                };

                foreach (var binding in BindingsByElement[row.ElementId].OrderBy(b => b.InIdx).ThenBy(b => b.OutIdx))
                {
                    element.Bindings.Add(new LadderBinding
                    {
                        Type = binding.Type,
                        Address = binding.Address,
                        InIdx = binding.InIdx,
                        OutIdx = binding.OutIdx,
                        OriginalType = binding.Type,
                        OriginalAddress = binding.Address,
                    });
                }

                model.Elements.Add(element);
            }

            return model;
        }

        private static LadderBinding? FindBinding(LadderElement element, LadderPin? pin) =>
            pin is null
                ? element.Bindings.OrderBy(b => b.InIdx).ThenBy(b => b.OutIdx).FirstOrDefault()
                : element.Bindings.FirstOrDefault(b => pin.IsOutput ? b.OutIdx == pin.Index && b.InIdx == 0 : b.InIdx == pin.Index && b.OutIdx == 0);

        private bool MatchesOperand(LadderBinding? binding, VlxValue expected)
        {
            if (binding is null)
            {
                return false;
            }

            if (expected.IsConstant)
            {
                return binding.Type == VlxOperandTypes.Constant
                    && _constants.TryGetValue(expected.Constant!.Value, out var address)
                    && address == binding.Address;
            }

            return binding.Type == expected.TypeCode && binding.Address == expected.Address;
        }

        private LadderElement? LocateElement(LadderContext context, LadderStep step, LadderStripModel model) =>
            LocateAt(context, step, model, step.Op.X, step.Op.Y, step.Op.Expect, step.Op.Pin);

        // [INTENT AND RATIONALE]
        // Shared locator of an element by (x, y) and expectations; used for 'at' and for 'until' (add-parallel).
        private LadderElement? LocateAt(LadderContext context, LadderStep step, LadderStripModel model, int x, int y, ResolvedElementExpect? expect, LadderPin? pin)
        {
            var number = context.NumberOf(step.Strip!);
            var found = model.Elements
                .Where(e => !e.Deleted && !VlxElementNames.IsWire(e.Type) && e.Xs == x && e.Ys == y)
                .ToList();
            if (found.Count != 1)
            {
                Error(
                    ProjectIssueCodes.ElementNotFound,
                    Msg.Format(ProjectText.Ladder_ElementCount, step.Place, number, x, y, found.Count));
                return null;
            }

            var element = found[0];
            if (expect is null)
            {
                return element;
            }

            if (element.Type != expect.TypeCode)
            {
                Error(
                    ProjectIssueCodes.ElementNotFound,
                    Msg.Format(ProjectText.Ladder_ElementTypeMismatch, step.Place, x, y, number, VlxElementNames.NameOf(element.Type), VlxElementNames.NameOf(expect.TypeCode)));
                return null;
            }

            if (expect.Operand is not null && !MatchesOperand(FindBinding(element, pin), expect.Operand))
            {
                Error(ProjectIssueCodes.ElementNotFound, Msg.Format(ProjectText.Ladder_ElementOperandMismatch, step.Place, x, y, number));
                return null;
            }

            return element;
        }

        private void PlanElementOperation(LadderContext context, LadderStep step, LadderWork work)
        {
            var model = GetModel(work, step.Strip!.StripId);
            var element = LocateElement(context, step, model);
            if (element is null)
            {
                return;
            }

            var ok = step.Op.Action switch
            {
                ElementAction.SetKind => ApplySetKind(step, model, element, work),
                ElementAction.SetOperand => ApplySetOperand(context, step, element, work),
                ElementAction.Remove => ApplyRemove(step, model, element, work),
                ElementAction.InsertBefore or ElementAction.InsertAfter => ApplyInsertElement(context, step, model, element, work),
                ElementAction.AddParallel => ApplyAddParallel(context, step, model, element, work),
                _ => false,
            };

            if (ok)
            {
                _ladderStats.ElementsEdited++;
            }
        }

        private bool ApplySetKind(LadderStep step, LadderStripModel model, LadderElement element, LadderWork work)
        {
            var kind = (int)step.Op.Kind!.Value;
            var family = VlxElementNames.FamilyOf(element.Type);
            if (family == VlxElementFamily.None || family != VlxElementNames.FamilyOf(kind))
            {
                Error(
                    ProjectIssueCodes.ElementEditUnsupported,
                    Msg.Format(ProjectText.Ladder_SetKindFamily, step.Place, VlxElementNames.NameOf(element.Type), VlxElementNames.NameOf(kind)));
                return false;
            }

            if (kind == element.Type)
            {
                return true;
            }

            if (VlxElementNames.IsEdgeContact(element.Type) != VlxElementNames.IsEdgeContact(kind))
            {
                model.RiseDirty = true;
            }

            element.Type = kind;
            work.MarkDirty(model.StripId, clearCaches: true);
            return true;
        }

        private bool ApplySetOperand(LadderContext context, LadderStep step, LadderElement element, LadderWork work)
        {
            if (element.Type == (int)VlxOpcode.CallSub)
            {
                Error(ProjectIssueCodes.ElementEditUnsupported, Msg.Format(ProjectText.Ladder_CallOperandNotEditable, step.Place));
                return false;
            }

            LadderBinding? binding;
            if (step.Op.Pin is null)
            {
                if (element.Bindings.Count != 1)
                {
                    Error(ProjectIssueCodes.ElementEditUnsupported, Msg.Format(ProjectText.Ladder_PinRequired, step.Place, element.Bindings.Count));
                    return false;
                }

                binding = element.Bindings[0];
            }
            else
            {
                binding = FindBinding(element, step.Op.Pin);
                if (binding is null)
                {
                    Error(ProjectIssueCodes.ElementEditUnsupported, Msg.Format(ProjectText.Ladder_PinMissing, step.Place));
                    return false;
                }
            }

            var value = step.Op.Operand!;
            if (value.IsConstant && binding.OutIdx > 0)
            {
                Error(ProjectIssueCodes.ElementEditUnsupported, Msg.Format(ProjectText.Ladder_ConstantOnOutput, step.Place));
                return false;
            }

            int type;
            int address;
            if (value.IsConstant)
            {
                type = VlxOperandTypes.Constant;
                address = GetConstant(value.Constant!.Value);
            }
            else
            {
                type = value.TypeCode;
                address = value.Address;
                CheckAddress(address, Msg.Format(ProjectText.Planner_OperandTypeLabel, type), step.Place);
                TouchWithInfo(context.Entry, type, address);
            }

            if (binding.OutIdx > 0)
            {
                if (IsWriterType(binding.Type))
                {
                    ReleaseWriter((binding.Type, binding.Address));
                }

                AcquireWriter((type, address), step.Place);
            }

            binding.Type = type;
            binding.Address = address;
            work.MarkDirty(step.Strip!.StripId, clearCaches: false);
            return true;
        }

        private bool ApplyRemove(LadderStep step, LadderStripModel model, LadderElement element, LadderWork work)
        {
            var family = VlxElementNames.FamilyOf(element.Type);
            if (family is not (VlxElementFamily.Contact or VlxElementFamily.Compare))
            {
                Error(ProjectIssueCodes.ElementEditUnsupported, Msg.Format(ProjectText.Ladder_RemoveUnsupported, step.Place, VlxElementNames.NameOf(element.Type)));
                return false;
            }

            var width = VlxGeometry.WidthOf(element.Type) ?? 0;
            element.Deleted = true;
            if (VlxElementNames.IsEdgeContact(element.Type))
            {
                model.RiseDirty = true;
            }

            model.Elements.Add(new LadderElement
            {
                Id = _nextElement++,
                Type = (int)VlxOpcode.WireHorizontal,
                Xs = element.Xs,
                Ys = element.Ys,
                Dx = width,
                Dy = 0,
                OriginalType = (int)VlxOpcode.WireHorizontal,
                OriginalXs = element.Xs,
                OriginalDx = width,
                IsNew = true,
            });
            work.MarkDirty(model.StripId, clearCaches: true);
            return true;
        }

        // [ALGORITHM AND MATH]
        // The new element takes a slice of an existing horizontal line in the same row: after the element (start = Xs + width of E)
        // or before it (start = Xs - width of the new one). The line shrinks by the width of the new element; Dx = 0 means it is removed.
        // Too little room, a junction (vertical line) in the occupied segment or an occupied comparison rectangle end with PRJ055.
        private bool ApplyInsertElement(LadderContext context, LadderStep step, LadderStripModel model, LadderElement anchor, LadderWork work)
        {
            var after = step.Op.Action == ElementAction.InsertAfter;
            var spec = step.Op.Element!;
            var width = spec.Width;
            var anchorWidth = VlxGeometry.WidthOf(anchor.Type) ?? anchor.Dx;
            if (anchorWidth <= 0)
            {
                Error(ProjectIssueCodes.ElementEditUnsupported, Msg.Format(ProjectText.Ladder_WidthUnknown, step.Place, VlxElementNames.NameOf(anchor.Type)));
                return false;
            }

            var start = after ? anchor.Xs + anchorWidth : anchor.Xs - width;
            var wire = model.Elements.FirstOrDefault(w =>
                !w.Deleted
                && w.Type == (int)VlxOpcode.WireHorizontal
                && w.Ys == anchor.Ys
                && w.Dx >= width
                && (after ? w.Xs == start : w.Xs + w.Dx == anchor.Xs));
            if (wire is null)
            {
                Error(
                    ProjectIssueCodes.ElementEditUnsupported,
                    Msg.Format(after ? ProjectText.Ladder_NoWireAfter : ProjectText.Ladder_NoWireBefore, step.Place, width, anchor.Xs, anchor.Ys));
                return false;
            }

            var end = start + width;
            if (model.Elements.Any(w => !w.Deleted && w.Type == (int)VlxOpcode.WireVertical && w.Xs > start && w.Xs < end && w.Ys <= anchor.Ys && anchor.Ys <= w.Ys + w.Dy))
            {
                Error(ProjectIssueCodes.ElementEditUnsupported, Msg.Format(ProjectText.Ladder_JunctionAtInsert, step.Place, start, end));
                return false;
            }

            if (VlxElementNames.FamilyOf((int)spec.Opcode) == VlxElementFamily.Compare
                && model.Elements.Any(o => !o.Deleted && !ReferenceEquals(o, wire) && o.Xs >= start && o.Xs < end && o.Ys > anchor.Ys && o.Ys < anchor.Ys + FamilyCompareHeight))
            {
                Error(ProjectIssueCodes.ElementEditUnsupported, Msg.Format(ProjectText.Ladder_ElementsBelowCompare, step.Place, start, end));
                return false;
            }

            wire.Dx -= width;
            if (after)
            {
                wire.Xs += width;
            }

            if (wire.Dx == 0)
            {
                wire.Deleted = true;
            }

            var created = CreateElement(context, step, spec, start, anchor.Ys);
            if (VlxElementNames.IsEdgeContact(created.Type))
            {
                model.RiseDirty = true;
            }

            model.Elements.Add(created);
            work.MarkDirty(model.StripId, clearCaches: true);
            return true;
        }

        // [INTENT AND RATIONALE]
        // A new rung element with operands: addresses are checked (CheckAddress) and added to the operands (TouchWithInfo),
        // constants go into the constant pool (GetConstant). Shared by insert-before/after and add-parallel.
        private LadderElement CreateElement(LadderContext context, LadderStep step, VlxElementSpec spec, int xs, int ys)
        {
            var created = new LadderElement
            {
                Id = _nextElement++,
                Type = (int)spec.Opcode,
                Xs = xs,
                Ys = ys,
                Dx = 0,
                Dy = 0,
                OriginalType = (int)spec.Opcode,
                OriginalXs = xs,
                OriginalYs = ys,
                OriginalDx = 0,
                IsNew = true,
            };

            foreach (var binding in spec.Bindings)
            {
                int type;
                int address;
                if (binding.Value.IsConstant)
                {
                    type = VlxOperandTypes.Constant;
                    address = GetConstant(binding.Value.Constant!.Value);
                }
                else
                {
                    type = binding.Value.TypeCode;
                    address = binding.Value.Address;
                    CheckAddress(address, Msg.Format(ProjectText.Planner_OperandTypeLabel, type), step.Place);
                    TouchWithInfo(context.Entry, type, address);
                }

                created.Bindings.Add(new LadderBinding
                {
                    Type = type,
                    Address = address,
                    InIdx = binding.InIndex,
                    OutIdx = binding.OutIndex,
                    OriginalType = type,
                    OriginalAddress = address,
                });
            }

            return created;
        }

        private LadderElement NewWire(int xs, int ys, int dx) => new()
        {
            Id = _nextElement++,
            Type = (int)VlxOpcode.WireHorizontal,
            Xs = xs,
            Ys = ys,
            Dx = dx,
            Dy = 0,
            Flow = VlxGeometry.FlowHorizontal,
            OriginalType = (int)VlxOpcode.WireHorizontal,
            OriginalXs = xs,
            OriginalYs = ys,
            OriginalDx = dx,
            IsNew = true,
        };

        private LadderElement NewVertical(int xs, int ys, int dy, int flow) => new()
        {
            Id = _nextElement++,
            Type = (int)VlxOpcode.WireVertical,
            Xs = xs,
            Ys = ys,
            Dx = 0,
            Dy = dy,
            Flow = flow,
            OriginalType = (int)VlxOpcode.WireVertical,
            OriginalXs = xs,
            OriginalYs = ys,
            OriginalDx = 0,
            OriginalDy = dy,
            IsNew = true,
        };

        // [ARCHITECTURE AND ADR]
        // add-parallel: a new OR branch below the range [s, e] of one row of an existing rung. All geometry (anchor row,
        // target row, optional band, 101 junctions, splitting of 100 lines, rung height) is built in the in-memory model,
        // and the writer only saves the difference. All geometry errors have code PRJ055 and are reported before elements are created.
        private const int LineRowSpacing = 7;
        private const int MaxChainLength = 64;
        private const int UnknownBlockWidth = VlxGeometry.BlockWidth;

        private static bool IsSeriesLogic(int type) =>
            VlxElementNames.FamilyOf(type) is VlxElementFamily.Contact or VlxElementFamily.Compare;

        private bool Unsupported(LadderStep step, string text)
        {
            Error(ProjectIssueCodes.ElementEditUnsupported, $"{step.Place}: {text}");
            return false;
        }

        // [ERROR HANDLING AND EDGE CASES]
        // Element width: line 100 = Dx, line 101 = 0, known types from VlxGeometry; an unknown width reaches to the start
        // of the next object in the same row, and without one the block width (13) is assumed.
        private static int ExtentX(LadderStripModel model, LadderElement element)
        {
            if (element.Type == (int)VlxOpcode.WireHorizontal)
            {
                return element.Dx;
            }

            if (element.Type == (int)VlxOpcode.WireVertical)
            {
                return 0;
            }

            if (VlxGeometry.WidthOf(element.Type) is { } known)
            {
                return known;
            }

            var next = model.Elements
                .Where(o => !o.Deleted && !ReferenceEquals(o, element) && o.Ys == element.Ys && o.Xs > element.Xs)
                .Select(o => o.Xs)
                .DefaultIfEmpty(int.MaxValue)
                .Min();
            return next == int.MaxValue ? UnknownBlockWidth : next - element.Xs;
        }

        // [ALGORITHM AND MATH]
        // The chain of 101 segments in column 'column' starting at row 'start': each segment connects two adjacent rows,
        // so we walk down by Ys + Dy to the row without a further segment. The result is the lowest row of the existing OR group (anchor row).
        private static int FollowChain(LadderStripModel model, int column, int start)
        {
            var row = start;
            for (var guard = 0; guard < MaxChainLength; guard++)
            {
                var next = model.Elements.FirstOrDefault(o =>
                    !o.Deleted && o.Type == (int)VlxOpcode.WireVertical && o.Xs == column && o.Ys == row && o.Dy > 0);
                if (next is null)
                {
                    break;
                }

                row = next.Ys + next.Dy;
            }

            return row;
        }

        // [ALGORITHM AND MATH]
        // Occupancy: element = [Xs, Xs + width] x [Ys, Ys + height), line 100 = [Xs, Xs + Dx] x {Ys}, line 101 = {Xs} x [Ys, Ys + Dy].
        // We check the rectangle of the new branch R = [s, e] x [c, c + hNew) (ends closed horizontally, so that a neighbour touching
        // a junction point is also a collision) and the vertical junction paths {e} (and {s} for s > 0) between the anchor row yb and row c.
        // Elements of the anchor row itself (Ys == yb) are skipped in the paths, because they define the connection point.
        private static bool IsBlocked(LadderStripModel model, int s, int e, int yb, int c, int hNew)
        {
            var bandEnd = c + hNew;
            foreach (var o in model.Elements.Where(o => !o.Deleted))
            {
                if (o.Type == (int)VlxOpcode.WireVertical)
                {
                    var bottom = o.Ys + o.Dy;
                    if (o.Xs >= s && o.Xs <= e && o.Ys < bandEnd && bottom >= c)
                    {
                        return true;
                    }

                    if ((o.Xs == e || (s > 0 && o.Xs == s)) && o.Ys < c && bottom > yb)
                    {
                        return true;
                    }

                    continue;
                }

                var x0 = o.Xs;
                var x1 = o.Xs + ExtentX(model, o);
                if (o.Type == (int)VlxOpcode.WireHorizontal)
                {
                    if (o.Ys >= c && o.Ys < bandEnd && x0 <= e && x1 >= s)
                    {
                        return true;
                    }
                }
                else
                {
                    var y1 = o.Ys + VlxGeometry.HeightOf(o.Type);
                    if (o.Ys < bandEnd && y1 > c && x0 <= e && x1 >= s)
                    {
                        return true;
                    }
                }

                if (o.Ys > yb && o.Ys < c && ((x0 <= e && e <= x1) || (s > 0 && x0 <= s && s <= x1)))
                {
                    return true;
                }
            }

            return false;
        }

        // [INTENT AND RATIONALE]
        // A band is an empty slice of height 'height' at row 'row' across the whole rung: elements and lines from that row down move
        // down, and 101 segments connecting rows on both sides of the band get longer (power flow stays continuous).
        private static void InsertBand(LadderStripModel model, int row, int height)
        {
            foreach (var o in model.Elements.Where(o => !o.Deleted))
            {
                if (o.Ys >= row)
                {
                    o.Ys += height;
                }
                else if (o.Type == (int)VlxOpcode.WireVertical && o.Ys + o.Dy >= row)
                {
                    o.Dy += height;
                }
            }
        }

        // [INTENT AND RATIONALE]
        // Line splitting rule at a contact point: a horizontal line passing through the column where a 101 line touches it is split
        // into two, so that the 101 segment shares an end with the 100 line (VisiLogic connects only ends).
        private void SplitWire(LadderStripModel model, int row, int column)
        {
            var wire = model.Elements.FirstOrDefault(o =>
                !o.Deleted && o.Type == (int)VlxOpcode.WireHorizontal && o.Ys == row && o.Xs < column && o.Xs + o.Dx > column);
            if (wire is null)
            {
                return;
            }

            var tail = NewWire(column, row, wire.Xs + wire.Dx - column);
            wire.Dx = column - wire.Xs;
            model.Elements.Add(tail);
        }

        // [ALGORITHM AND MATH]
        // 1) Range [s, e]: s = Xs of element 'at', e = Xs of element 'until' + its width; only contacts, comparisons
        //    and 100 lines in the range, without gaps and without 101 junctions inside (s, e).
        // 2) Anchor row yb: the end of the 101 chain in column e (and s for s > 0, both must give the same row); without a chain yb = y.
        // 3) Target row c = yb + max height of the elements of row yb in the range (lines only: 7); hNew = max height of the branch.
        // 4) Occupied rectangle [s, e] x [c, c + hNew) or junction paths: a band at row c; then check again.
        // 5) Junctions: 101 (e, yb, c - yb) flow 1, and for s > 0 also (s, yb, c - yb) flow 2; split the 100 line of row yb at e and s.
        // 6) The branch has no gaps from x = s, padded with a 100 line up to e; rung height = max(old, max(Ys + h) + 3).
        private bool ApplyAddParallel(LadderContext context, LadderStep step, LadderStripModel model, LadderElement first, LadderWork work)
        {
            var op = step.Op;
            var branch = op.Branch!;
            var last = first;
            if (op.UntilX is { } untilX && op.UntilY is { } untilY)
            {
                var located = LocateAt(context, step, model, untilX, untilY, op.UntilExpect, pin: null);
                if (located is null)
                {
                    return false;
                }

                last = located;
            }

            if (!IsSeriesLogic(first.Type) || !IsSeriesLogic(last.Type))
            {
                return Unsupported(step, ProjectText.Ladder_ParallelSeriesOnly);
            }

            var s = first.Xs;
            var y = first.Ys;
            if (last.Ys != y || last.Xs < s)
            {
                return Unsupported(step, ProjectText.Ladder_ParallelUntilPosition);
            }

            var e = last.Xs + (VlxGeometry.WidthOf(last.Type) ?? VlxGeometry.ContactWidth);

            if (!CheckParallelRange(model, step, s, e, y))
            {
                return false;
            }

            var width = branch.Sum(b => b.Width);
            if (width > e - s)
            {
                return Unsupported(step, Msg.Format(ProjectText.Ladder_ParallelBranchTooWide, width, s, e, e - s));
            }

            var hNew = branch.Max(b => VlxGeometry.HeightOf((int)b.Opcode));
            var yb = FollowChain(model, e, y);
            if (s > 0 && FollowChain(model, s, y) != yb)
            {
                return Unsupported(step, Msg.Format(ProjectText.Ladder_ParallelAnchorRows, s, e));
            }

            var blocksInRow = model.Elements
                .Where(o => !o.Deleted && o.Ys == yb && !VlxElementNames.IsWire(o.Type) && o.Xs < e && o.Xs + ExtentX(model, o) > s)
                .ToList();
            var c = yb + (blocksInRow.Count == 0 ? LineRowSpacing : blocksInRow.Max(o => VlxGeometry.HeightOf(o.Type)));

            if (IsBlocked(model, s, e, yb, c, hNew))
            {
                InsertBand(model, c, hNew);
                if (IsBlocked(model, s, e, yb, c, hNew))
                {
                    return Unsupported(step, Msg.Format(ProjectText.Ladder_ParallelBandCrossed, c, s, e));
                }
            }

            model.Elements.Add(NewVertical(e, yb, c - yb, VlxGeometry.FlowJoin));
            if (s > 0)
            {
                model.Elements.Add(NewVertical(s, yb, c - yb, VlxGeometry.FlowBranch));
                SplitWire(model, yb, s);
            }

            SplitWire(model, yb, e);

            var x = s;
            foreach (var spec in branch)
            {
                var created = CreateElement(context, step, spec, x, c);
                if (VlxElementNames.IsEdgeContact(created.Type))
                {
                    model.RiseDirty = true;
                }

                model.Elements.Add(created);
                x += spec.Width;
            }

            if (width < e - s)
            {
                model.Elements.Add(NewWire(s + width, c, e - s - width));
            }

            var bottom = model.Elements
                .Where(o => !o.Deleted && !VlxElementNames.IsWire(o.Type))
                .Max(o => o.Ys + VlxGeometry.HeightOf(o.Type)) + VlxGeometry.StripHeightMargin;
            model.NewHeight = Math.Max(model.NewHeight ?? model.OriginalHeight, bottom);
            work.MarkDirty(model.StripId, clearCaches: true);
            return true;
        }

        private bool CheckParallelRange(LadderStripModel model, LadderStep step, int s, int e, int y)
        {
            var spans = new List<(int Start, int End)>();
            foreach (var o in model.Elements.Where(o => !o.Deleted && o.Ys == y && o.Type != (int)VlxOpcode.WireVertical))
            {
                var start = o.Xs;
                var end = o.Xs + ExtentX(model, o);
                if (end <= s || start >= e)
                {
                    continue;
                }

                if (start < s || end > e)
                {
                    return Unsupported(step, Msg.Format(ProjectText.Ladder_RangeCutsElement, s, e, VlxElementNames.NameOf(o.Type), start, end, y));
                }

                if (o.Type != (int)VlxOpcode.WireHorizontal && !IsSeriesLogic(o.Type))
                {
                    return Unsupported(step, Msg.Format(ProjectText.Ladder_RangeForbiddenElement, s, e, y, VlxElementNames.NameOf(o.Type)));
                }

                spans.Add((start, end));
            }

            var cursor = s;
            foreach (var span in spans.OrderBy(p => p.Start))
            {
                if (span.Start > cursor)
                {
                    return Unsupported(step, Msg.Format(ProjectText.Ladder_RangeGap, s, e, y, cursor, span.Start));
                }

                cursor = Math.Max(cursor, span.End);
            }

            if (cursor < e)
            {
                return Unsupported(step, Msg.Format(ProjectText.Ladder_RangeShort, s, e, y, cursor));
            }

            if (model.Elements.Any(o => !o.Deleted && o.Type == (int)VlxOpcode.WireVertical && o.Xs > s && o.Xs < e && o.Ys <= y && y <= o.Ys + o.Dy))
            {
                return Unsupported(step, Msg.Format(ProjectText.Ladder_RangeCrossesJunction, s, e, y));
            }

            return true;
        }

        private static int? NewHeightOf(LadderWork work, int stripId) =>
            work.Models.TryGetValue(stripId, out var model) && model.NewHeight is { } height && height > model.OriginalHeight ? height : null;

        private PlannedLadderEdit CompleteLadderEdit(LadderContext context, LadderWork work)
        {
            var deletedElements = new List<int>();
            var inserted = new List<PlannedElement>();
            var changes = new List<PlannedElementChange>();
            var bindingChanges = new List<PlannedBindingChange>();
            var riseAdded = new List<PlannedRiseFall>();
            var riseIndexes = new List<PlannedRiseFallIndex>();

            foreach (var model in work.Models.Values.OrderBy(m => m.StripId))
            {
                foreach (var element in model.Elements)
                {
                    if (element.Deleted)
                    {
                        if (!element.IsNew)
                        {
                            deletedElements.Add(element.Id);
                        }

                        continue;
                    }

                    if (element.IsNew)
                    {
                        var bindings = element.Bindings.Select(b => new PlannedBinding(b.Type, b.Address, b.InIdx, b.OutIdx)).ToList();
                        inserted.Add(new PlannedElement(element.Id, model.StripId, element.Type, element.Xs, element.Ys, element.Dx, element.Dy, string.Empty, bindings, element.Flow));
                        continue;
                    }

                    if (element.Type != element.OriginalType
                        || element.Xs != element.OriginalXs
                        || element.Ys != element.OriginalYs
                        || element.Dx != element.OriginalDx
                        || element.Dy != element.OriginalDy)
                    {
                        changes.Add(new PlannedElementChange(element.Id, element.Type, element.Xs, element.Ys, element.Dx, element.Dy));
                    }

                    foreach (var binding in element.Bindings.Where(b => b.Type != b.OriginalType || b.Address != b.OriginalAddress))
                    {
                        bindingChanges.Add(new PlannedBindingChange(element.Id, binding.InIdx, binding.OutIdx, binding.Type, binding.Address));
                    }
                }

                if (model.RiseDirty)
                {
                    PlanRiseFalls(model, riseAdded, riseIndexes);
                }
            }

            var comments = work.Comments.OrderBy(c => c.Key).Select(c => new PlannedStripComment(c.Key, c.Value)).ToList();
            var dirty = work.Dirty
                .OrderBy(d => d.Key)
                .Select(d => new PlannedDirtyStrip(d.Key, d.Value, NewHeightOf(work, d.Key)))
                .ToList();
            var deletedStrips = context.Strips.Where(s => context.Deleted.Contains(s.StripId)).Select(s => s.StripId).ToList();

            return new PlannedLadderEdit(
                context.Function.FuncId,
                context.Function.Name,
                deletedStrips,
                work.NewStrips,
                work.ReplacedStrips,
                comments,
                deletedElements,
                inserted,
                changes,
                bindingChanges,
                riseAdded,
                riseIndexes,
                dirty,
                ComputeFinalOrder(context, work));
        }

        // [ERROR HANDLING AND EDGE CASES]
        // RiseFallTbl indexes are recalculated after every change in the number or type of edge contacts: 0..n-1 by (Ys, Xs).
        // A row gets a new RiseFallID only if the edge element did not have one before.
        private void PlanRiseFalls(LadderStripModel model, List<PlannedRiseFall> added, List<PlannedRiseFallIndex> indexes)
        {
            var edges = model.Elements
                .Where(e => !e.Deleted && VlxElementNames.IsEdgeContact(e.Type))
                .OrderBy(e => e.Ys)
                .ThenBy(e => e.Xs)
                .ToList();

            for (var i = 0; i < edges.Count; i++)
            {
                var edge = edges[i];
                if (edge.RiseFallId is { } id)
                {
                    if (!RiseByElement.TryGetValue(edge.Id, out var row) || row.Index != i)
                    {
                        indexes.Add(new PlannedRiseFallIndex(id, i));
                    }
                }
                else
                {
                    added.Add(new PlannedRiseFall(_nextRiseFall++, edge.Id, model.StripId, i));
                }
            }
        }

        // [ARCHITECTURE AND ADR]
        // Final order: source rungs without Return, minus deleted and moved ones, with insertions relative to anchors
        // (before precedes the anchor, after follows it, in manifest order), then 'end', then rungs from the append section, Return last.
        private List<int> ComputeFinalOrder(LadderContext context, LadderWork work)
        {
            var order = new List<int>();
            foreach (var strip in context.Strips.Where(s => !s.IsReturn))
            {
                if (context.Deleted.Contains(strip.StripId) || context.Moved.Contains(strip.StripId))
                {
                    continue;
                }

                if (work.Before.TryGetValue(strip.StripId, out var before))
                {
                    order.AddRange(before);
                }

                order.Add(strip.StripId);
                if (work.After.TryGetValue(strip.StripId, out var after))
                {
                    order.AddRange(after);
                }
            }

            order.AddRange(work.End);
            foreach (var function in _functions.Where(f => !f.IsNew && f.FuncId == context.Function.FuncId))
            {
                order.AddRange(function.Strips.Where(s => !s.IsReturn).Select(s => s.StripId));
            }

            var returnStrip = context.Strips.FirstOrDefault(s => s.IsReturn);
            if (returnStrip is not null)
            {
                order.Add(returnStrip.StripId);
            }

            return order;
        }
    }
}
