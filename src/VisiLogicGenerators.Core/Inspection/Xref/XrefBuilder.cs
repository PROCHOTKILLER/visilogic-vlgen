using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Inspection.Xref;

/// <summary>
/// Pure logic that compiles operand uses (ladder, HMI, trends, hardware) from a database snapshot; no OleDb, testable.
/// </summary>
/// <remarks>
/// [ARCHITECTURE AND ADR]
/// Rung numbering is the same as in <c>inspect --section ladder</c> (per function by SeqNum, then StripId, from 1),
/// so an xref result can be used directly in a <c>ladder</c> manifest. XRF findings have Info severity and are aggregated:
/// one finding per code and query with a list of operands (the first <see cref="MaxListed"/>).
/// </remarks>
public static class XrefBuilder
{
    private const int MaxListed = 10;
    private const string CoilDirectName = "coil-direct";

    internal static readonly HashSet<int> SystemTypes =
    [
        OperandTypeCodes.Input,
        OperandTypeCodes.Sb,
        OperandTypeCodes.Si,
        OperandTypeCodes.Sl,
        OperandTypeCodes.Sdw,
    ];

    /// <summary>Builds the report for the queries; queries are independent and the result keeps their order.</summary>
    public static XrefResult Build(string file, string kind, InspectionSnapshot snapshot, IReadOnlyList<XrefOperandSpec> queries)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(queries);

        var issues = new List<ToolIssue>();
        foreach (var error in snapshot.ReadErrors)
        {
            issues.Add(new ToolIssue(ToolIssueSeverity.Warning, InspectionIssueCodes.ReadError, error));
        }

        var index = new SnapshotIndex(snapshot);
        var unknownCodes = new SortedDictionary<int, List<string>>();
        var results = new List<XrefQueryResult>();
        foreach (var query in queries)
        {
            results.Add(BuildQuery(query, index, issues, unknownCodes));
        }

        foreach (var (code, operands) in unknownCodes)
        {
            issues.Add(new ToolIssue(
                ToolIssueSeverity.Info,
                XrefIssueCodes.UnknownElementCode,
                Msg.Format(CoreText.Xref_UnknownElementCode, code, Listed(operands))));
        }

        return new XrefResult(new XrefReport(file, kind, results), issues);
    }

    private static XrefQueryResult BuildQuery(
        XrefOperandSpec query,
        SnapshotIndex index,
        List<ToolIssue> issues,
        SortedDictionary<int, List<string>> unknownCodes)
    {
        var items = new List<XrefItem>();
        var noWriter = new List<string>();
        var noReader = new List<string>();
        var both = new List<string>();
        var multiCoil = new List<string>();
        var single = query.From == query.To;

        for (var address = query.From; address <= query.To; address++)
        {
            var key = (query.TypeCode, address);
            var operandText = OperandFormat.Format(query.TypeCode, address);
            var ladder = BuildLadderUses(key, index, operandText, unknownCodes);
            var hmi = BuildHmiUses(key, index);
            index.Operands.TryGetValue(key, out var operand);
            var description = InspectionBuilder.CleanText(operand?.Description);
            var powerUp = operand is { PowerUpEnabled: true } ? InspectionBuilder.CleanText(operand.PowerUp) : null;
            var hardware = index.HardwareIo.Contains(key);

            if (!single && ladder.Count == 0 && hmi.Count == 0 && description is null && powerUp is null && !hardware)
            {
                continue;
            }

            var summary = Summarize(ladder, hmi);
            items.Add(new XrefItem(operandText, address, description, powerUp, hardware, summary, ladder, hmi));
            Analyze(query.TypeCode, operandText, hardware, ladder, hmi, noWriter, noReader, both, multiCoil);
        }

        AddFinding(issues, XrefIssueCodes.NoWriter, query.Text, CoreText.Xref_MeaningNoWriter, noWriter);
        AddFinding(issues, XrefIssueCodes.NoReader, query.Text, CoreText.Xref_MeaningNoReader, noReader);
        AddFinding(issues, XrefIssueCodes.WrittenByLadderAndHmi, query.Text, CoreText.Xref_MeaningBothWrite, both);
        AddFinding(issues, XrefIssueCodes.MultipleDirectCoils, query.Text, CoreText.Xref_MeaningMultipleCoils, multiCoil);

        var total = new XrefUsageSummary(
            items.Sum(i => i.Summary.Reads),
            items.Sum(i => i.Summary.Writes),
            items.Sum(i => i.Summary.HmiUses));
        return new XrefQueryResult(query.Text, query.TypeName, query.From, query.To, total, items);
    }

    internal static List<XrefLadderUse> BuildLadderUses(
        (int Type, int Address) key,
        SnapshotIndex index,
        string operandText,
        SortedDictionary<int, List<string>> unknownCodes)
    {
        var uses = new List<XrefLadderUse>();
        foreach (var binding in index.Bindings[key])
        {
            if (!index.Elements.TryGetValue(binding.ElementId, out var element)
                || !index.Strips.TryGetValue(element.StripId, out var strip)
                || !index.RungByStrip.TryGetValue(strip.StripId, out var rung))
            {
                continue;
            }

            var access = XrefAccess.Classify(element.Type, binding.InIdx, binding.OutIdx);
            if (access is not { } info)
            {
                continue;
            }

            if (info.Inferred)
            {
                if (!unknownCodes.TryGetValue(element.Type, out var names))
                {
                    names = [];
                    unknownCodes[element.Type] = names;
                }

                if (!names.Contains(operandText))
                {
                    names.Add(operandText);
                }
            }

            uses.Add(new XrefLadderUse(
                index.FunctionNames.GetValueOrDefault(strip.FuncId, string.Empty),
                strip.FuncId,
                rung,
                strip.StripId,
                VlxElementNames.NameOf(element.Type),
                element.Xs,
                element.Ys,
                InspectionBuilder.PinName(binding),
                info.Access,
                info.Inferred ? true : null));
        }

        return uses
            .OrderBy(u => u.Subroutine, StringComparer.Ordinal)
            .ThenBy(u => u.Rung)
            .ThenBy(u => u.X)
            .ThenBy(u => u.Y)
            .ThenBy(u => u.Pin, StringComparer.Ordinal)
            .ToList();
    }

    internal static List<XrefHmiUse> BuildHmiUses((int Type, int Address) key, SnapshotIndex index)
    {
        var uses = new List<XrefHmiUse>();
        foreach (var row in index.HmiOperands[key])
        {
            index.HmiElements.TryGetValue(row.ElementId, out var element);
            var purpose = HmiElementTypeNames.PurposeName(row.Purpose);
            uses.Add(new XrefHmiUse(
                "HMI_Operands",
                purpose,
                HmiAccess(row.Purpose, element),
                element?.DisplayId,
                ScreenName(index, element?.DisplayId),
                row.ElementId,
                element?.Type is { } type ? HmiElementTypeNames.TypeName(type) : null,
                null));
        }

        foreach (var row in index.OperandRefs[key])
        {
            var isElement = string.Equals(row.Source, "HMI_Elements", StringComparison.Ordinal);
            HmiElementRow? element = null;
            if (isElement)
            {
                index.HmiElements.TryGetValue(row.OwnerId, out element);
            }

            uses.Add(new XrefHmiUse(
                row.Source,
                row.Role,
                row.Access,
                row.PageId,
                ScreenName(index, row.PageId),
                isElement ? row.OwnerId : null,
                element?.Type is { } type ? HmiElementTypeNames.TypeName(type) : null,
                isElement ? null : row.OwnerId));
        }

        return uses
            .OrderBy(u => u.Screen ?? int.MaxValue)
            .ThenBy(u => u.ElementId ?? int.MaxValue)
            .ThenBy(u => u.OwnerId ?? int.MaxValue)
            .ThenBy(u => u.Source, StringComparer.Ordinal)
            .ThenBy(u => u.Purpose, StringComparer.Ordinal)
            .ToList();
    }

    // [INTENT AND RATIONALE]
    // The 'variable' purpose displays the operand value (read); keypad entry (VarKeyPadEntry != 0) adds a write from the HMI.
    // Touch always writes the bit; limits and visibility are read.
    private static string HmiAccess(int purpose, HmiElementRow? element) => purpose switch
    {
        1 => element?.VarKeyPadEntry is { } keypad && keypad != 0 ? XrefAccess.ReadWrite : XrefAccess.Read,
        2 => XrefAccess.Write,
        3 or 5 => XrefAccess.Read,
        _ => XrefAccess.Unknown,
    };

    internal static string? ScreenName(SnapshotIndex index, int? screen) =>
        screen is { } id && index.Pages.TryGetValue(id, out var page) ? InspectionBuilder.CleanText(page.Description) : null;

    private static XrefUsageSummary Summarize(List<XrefLadderUse> ladder, List<XrefHmiUse> hmi) =>
        new(
            ladder.Count(u => u.Access is XrefAccess.Read or XrefAccess.ReadWrite),
            ladder.Count(u => u.Access is XrefAccess.Write or XrefAccess.ReadWrite),
            hmi.Count);

    private static void Analyze(
        int typeCode,
        string operandText,
        bool hardware,
        List<XrefLadderUse> ladder,
        List<XrefHmiUse> hmi,
        List<string> noWriter,
        List<string> noReader,
        List<string> both,
        List<string> multiCoil)
    {
        var ladderWrites = ladder.Count(u => u.Access is XrefAccess.Write or XrefAccess.ReadWrite);
        var hmiWrites = hmi.Count(u => u.Access is XrefAccess.Write or XrefAccess.ReadWrite);
        var reads = ladder.Count(u => u.Access is XrefAccess.Read or XrefAccess.ReadWrite)
            + hmi.Count(u => u.Access is XrefAccess.Read or XrefAccess.ReadWrite);
        var writes = ladderWrites + hmiWrites;
        var undetermined = ladder.Any(u => u.Access == XrefAccess.Unknown) || hmi.Any(u => u.Access == XrefAccess.Unknown);

        if (reads > 0 && writes == 0 && !undetermined && !hardware && !SystemTypes.Contains(typeCode))
        {
            noWriter.Add(operandText);
        }

        if (writes > 0 && reads == 0 && !undetermined && !hardware && typeCode != OperandTypeCodes.Output)
        {
            noReader.Add(operandText);
        }

        if (ladderWrites > 0 && hmiWrites > 0)
        {
            both.Add(operandText);
        }

        if (ladder.Count(u => u.Access == XrefAccess.Write && u.Element == CoilDirectName) >= 2)
        {
            multiCoil.Add(operandText);
        }
    }

    private static void AddFinding(List<ToolIssue> issues, string code, string query, string meaning, List<string> operands)
    {
        if (operands.Count == 0)
        {
            return;
        }

        issues.Add(new ToolIssue(
            ToolIssueSeverity.Info,
            code,
            Msg.Format(CoreText.Xref_Finding, meaning, Listed(operands), operands.Count, query),
            query));
    }

    private static string Listed(List<string> operands)
    {
        var shown = string.Join(", ", operands.Take(MaxListed));
        return operands.Count > MaxListed
            ? Msg.Format(CoreText.Xref_MoreListed, shown, operands.Count - MaxListed)
            : shown;
    }

    /// <summary>Snapshot indexes built once per call so that a range query does not scan the lists linearly.</summary>
    internal sealed class SnapshotIndex
    {
        public SnapshotIndex(InspectionSnapshot snapshot)
        {
            foreach (var function in snapshot.LadderFunctions)
            {
                FunctionNames.TryAdd(function.Id, InspectionBuilder.CleanText(function.Name) ?? string.Empty);
            }

            foreach (var strip in snapshot.LadderStrips)
            {
                Strips[strip.StripId] = strip;
            }

            foreach (var group in snapshot.LadderStrips.GroupBy(s => s.FuncId))
            {
                var number = 0;
                foreach (var strip in group.OrderBy(s => s.SeqNum).ThenBy(s => s.StripId))
                {
                    number++;
                    RungByStrip[strip.StripId] = number;
                }
            }

            foreach (var element in snapshot.LadderElements)
            {
                Elements.TryAdd(element.ElementId, element);
            }

            foreach (var operand in snapshot.Operands)
            {
                Operands.TryAdd((operand.TypeCode, operand.Address), operand);
            }

            foreach (var hardware in snapshot.HwOperands)
            {
                HardwareIo.Add((hardware.TypeCode, hardware.Address));
            }

            foreach (var element in snapshot.HmiElements)
            {
                HmiElements.TryAdd(element.Id, element);
            }

            foreach (var page in snapshot.Pages)
            {
                Pages.TryAdd(page.Id, page);
            }

            Bindings = snapshot.LadderBindings.ToLookup(b => (b.TypeCode, b.Address));
            HmiOperands = snapshot.HmiOperands.ToLookup(o => (o.TypeCode, o.Address));
            OperandRefs = snapshot.OperandRefs.ToLookup(r => (r.TypeCode, r.Address));
        }

        public Dictionary<int, string> FunctionNames { get; } = new();

        public Dictionary<int, LadderStripRow> Strips { get; } = new();

        public Dictionary<int, int> RungByStrip { get; } = new();

        public Dictionary<int, LadderElementRow> Elements { get; } = new();

        public Dictionary<(int Type, int Address), OperandRow> Operands { get; } = new();

        public HashSet<(int Type, int Address)> HardwareIo { get; } = new();

        public Dictionary<int, HmiElementRow> HmiElements { get; } = new();

        public Dictionary<int, PageRow> Pages { get; } = new();

        public ILookup<(int Type, int Address), LadderBindingRow> Bindings { get; }

        public ILookup<(int Type, int Address), HmiOperandRow> HmiOperands { get; }

        public ILookup<(int Type, int Address), OperandRefRow> OperandRefs { get; }
    }
}
