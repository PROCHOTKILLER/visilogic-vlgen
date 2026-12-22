using System.Globalization;
using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>Report together with the findings (INS001–INS006; INS007 is the <see cref="DisplayNotFoundException"/> exception).</summary>
public sealed record InspectionResult(InspectionReport Report, IReadOnlyList<ToolIssue> Issues);

/// <summary>
/// Pure logic aggregating a database snapshot into a report (without OleDb, testable).
/// </summary>
public static class InspectionBuilder
{
    /// <param name="subroutine">Optional function name limiting the <c>ladder</c> section (case-insensitive).</param>
    /// <param name="displays">Optional list of screens (Id or name) for the details of the <c>displays</c> section; an unknown screen throws <see cref="DisplayNotFoundException"/> (INS007).</param>
    public static InspectionResult Build(
        string file,
        ExtractedDatabase source,
        InspectionSnapshot snapshot,
        InspectSections sections,
        string? subroutine = null,
        IReadOnlyList<string>? displays = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(snapshot);

        var issues = new List<ToolIssue>();
        foreach (var error in snapshot.ReadErrors)
        {
            issues.Add(new ToolIssue(ToolIssueSeverity.Warning, InspectionIssueCodes.ReadError, error));
        }

        foreach (var table in snapshot.MissingTables)
        {
            issues.Add(new ToolIssue(ToolIssueSeverity.Info, InspectionIssueCodes.MissingTable, Msg.Format(CoreText.Inspection_MissingTable, table)));
        }

        var report = new InspectionReport(
            file,
            KindName(source.Kind),
            source.EntryName,
            sections.HasFlag(InspectSections.Hardware) ? BuildHardware(snapshot) : null,
            sections.HasFlag(InspectSections.Subroutines) ? BuildSubroutines(snapshot, issues) : null,
            sections.HasFlag(InspectSections.Operands) ? BuildOperands(snapshot, issues) : null,
            sections.HasFlag(InspectSections.Displays) ? BuildDisplays(snapshot, displays, issues) : null,
            sections.HasFlag(InspectSections.Trends) ? BuildTrends(snapshot) : null,
            sections.HasFlag(InspectSections.Tables)
                ? snapshot.Tables.OrderBy(t => t.Name, StringComparer.Ordinal).ToList()
                : null,
            sections.HasFlag(InspectSections.Ladder) ? BuildLadder(snapshot, subroutine, issues) : null)
        {
            DataTables = sections.HasFlag(InspectSections.Tables) ? BuildDataTables(snapshot) : null,
        };
        return new InspectionResult(report, issues);
    }

    private static List<DataTableInfo>? BuildDataTables(InspectionSnapshot snapshot) =>
        snapshot.DataTables?.Select(table => new DataTableInfo(
            table.TableId,
            table.Name,
            table.RowCount,
            table.Columns.All(c => c.PartOfProject),
            table.Columns.Select(c => new DataTableColumnInfo(
                c.ColumnId,
                c.Name,
                DataTableTypes.FromFieldType(c.FieldType)?.ToString() ?? string.Create(CultureInfo.InvariantCulture, $"type {c.FieldType}"),
                c.ElementCount,
                c.ByteSize)).ToList())).ToList();

    /// <summary>Compact form of addresses: <c>0-3,7,10-12</c> (sorted, without duplicates; a run of two consecutive ones is also a range).</summary>
    public static string FormatRanges(IEnumerable<int> addresses)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        var sorted = addresses.Distinct().Order().ToList();
        var parts = new List<string>();
        var i = 0;
        while (i < sorted.Count)
        {
            var start = sorted[i];
            var end = start;
            while (i + 1 < sorted.Count && sorted[i + 1] == end + 1)
            {
                end = sorted[++i];
            }

            parts.Add(start == end
                ? start.ToString(CultureInfo.InvariantCulture)
                : string.Create(CultureInfo.InvariantCulture, $"{start}-{end}"));
            i++;
        }

        return string.Join(',', parts);
    }

    internal static string KindName(VisiLogicFileKind kind) => kind switch
    {
        VisiLogicFileKind.Project => "vlp",
        VisiLogicFileKind.Subroutine => "vlx",
        VisiLogicFileKind.Displays => "vld",
        _ => "udb",
    };

    // Descriptions in the database end with a NUL character: cut from the first \0.
    internal static string? CleanText(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var nul = text.IndexOf('\0', StringComparison.Ordinal);
        var cleaned = (nul >= 0 ? text[..nul] : text).Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    private static HardwareInfo? BuildHardware(InspectionSnapshot snapshot)
    {
        if (snapshot.HwElements.Count == 0)
        {
            return null;
        }

        var model = snapshot.HwElements.FirstOrDefault(e => e.GeneralType == 2 && !string.IsNullOrWhiteSpace(e.Model))?.Model
            ?? snapshot.HwElements.FirstOrDefault(e => e.GeneralType == 1 && !string.IsNullOrWhiteSpace(e.Model))?.Model;
        // [ERROR HANDLING AND EDGE CASES]
        // Operands without ElementId (basic read) do not build element lists, but are included in IoAssignments.
        var operandsByElement = snapshot.HwOperands
            .Where(o => o.ElementId.HasValue)
            .ToLookup(o => o.ElementId!.Value);
        var elements = snapshot.HwElements
            .OrderBy(e => e.GeneralType)
            .ThenBy(e => e.RailIndex)
            .ThenBy(e => e.ElementPosition)
            .Select(e => BuildHardwareElement(e, operandsByElement))
            .ToList();
        return new HardwareInfo(model?.Trim(), elements, snapshot.HwOperands.Count);
    }

    private static HardwareElementInfo BuildHardwareElement(HwElementRow row, ILookup<int, HwOperandRow> operandsByElement)
    {
        var info = new HardwareElementInfo(row.GeneralType, row.Model, row.RailIndex, row.ElementPosition)
        {
            ElementId = row.ElementId,
            InputsPnp = CleanText(row.InputsPnp),
            OutputsPnp = CleanText(row.OutputsPnp),
        };
        if (row.ElementId is not { } id)
        {
            return info;
        }

        var rows = operandsByElement[id].ToList();
        var inputs = BuildRanges(rows.Where(o => o.IoId == -1 && o.TypeCode == OperandTypeCodes.Input).Select(o => o.Address));
        var outputs = BuildRanges(rows.Where(o => o.IoId == -1 && o.TypeCode == OperandTypeCodes.Output).Select(o => o.Address));
        // [ERROR HANDLING AND EDGE CASES]
        // The IOID of a Memory Linked function is sometimes counted from 0 (REF_HW: TA24 on the rail, V1210 with E3B); only -1 means plain I/O.
        var linked = rows
            .Where(o => o.IoId >= 0 && o.IoGeneralType > 0)
            .GroupBy(o => o.IoId!.Value)
            .OrderBy(g => g.Key)
            .Select(BuildMemoryLinked)
            .ToList();
        return info with
        {
            Inputs = inputs.Count == 0 ? null : inputs,
            Outputs = outputs.Count == 0 ? null : outputs,
            MemoryLinked = linked.Count == 0 ? null : linked,
        };
    }

    // Ranges from sorted unique addresses: consecutive numbers merge into one range (From..To inclusive).
    private static List<HardwareAddressRange> BuildRanges(IEnumerable<int> addresses)
    {
        var sorted = addresses.Distinct().Order().ToList();
        var result = new List<HardwareAddressRange>();
        var i = 0;
        while (i < sorted.Count)
        {
            var start = sorted[i];
            var end = start;
            while (i + 1 < sorted.Count && sorted[i + 1] == end + 1)
            {
                end = sorted[++i];
            }

            result.Add(new HardwareAddressRange(start, end));
            i++;
        }

        return result;
    }

    private static HardwareMemoryLinkedInfo BuildMemoryLinked(IGrouping<int, HwOperandRow> group)
    {
        var first = group.First();
        var generalType = first.IoGeneralType ?? 0;
        var ioType = first.IoType ?? 0;
        var bindings = group
            .OrderBy(o => o.OperandIndex ?? 0)
            .Select(o => new HardwareOperandBinding(
                o.OperandIndex ?? 0,
                OperandTypeCodes.NameOf(o.TypeCode) ?? string.Create(CultureInfo.InvariantCulture, $"#{o.TypeCode}"),
                o.Address)
            {
                NetworkId = o.NetworkId is { } net and not 0 ? net : null,
            })
            .ToList();
        var info = new HardwareMemoryLinkedInfo(
            group.Key,
            generalType,
            HardwareIniReader.IoKindOf(generalType).ToString(),
            ioType,
            HardwareOptionCodes.ModeName(generalType, ioType),
            first.IoGeneralIndex ?? 0,
            bindings);
        if (generalType != 3)
        {
            return info;
        }

        // For analog inputs Units = 1 means Fast mode (contrary to the column name).
        return info with
        {
            FilterType = first.FilterType,
            Filter = first.FilterType is { } filter ? HardwareOptionCodes.FilterName(filter) : null,
            Fast = first.Units is { } units ? units == 1 : null,
        };
    }

    private static List<SubroutineInfo> BuildSubroutines(InspectionSnapshot snapshot, List<ToolIssue> issues)
    {
        var functionIds = snapshot.Functions.Select(f => f.Id).ToHashSet();
        var stripIds = snapshot.Strips.Select(s => s.StripId).ToHashSet();
        var elementsPerStrip = snapshot.Elements
            .GroupBy(e => e.StripId)
            .ToDictionary(g => g.Key, g => g.Count());

        var orphanStrips = snapshot.Strips.Count(s => !functionIds.Contains(s.FuncId));
        if (orphanStrips > 0)
        {
            issues.Add(new ToolIssue(
                ToolIssueSeverity.Warning,
                InspectionIssueCodes.Orphans,
                Msg.Format(CoreText.Inspection_OrphanRungFunctions, orphanStrips)));
        }

        var orphanElements = snapshot.Elements.Count(e => !stripIds.Contains(e.StripId));
        if (orphanElements > 0)
        {
            issues.Add(new ToolIssue(
                ToolIssueSeverity.Warning,
                InspectionIssueCodes.Orphans,
                Msg.Format(CoreText.Inspection_OrphanElements, orphanElements)));
        }

        var stripsByFunction = snapshot.Strips.ToLookup(s => s.FuncId);
        var result = new List<SubroutineInfo>();
        foreach (var function in snapshot.Functions)
        {
            var strips = stripsByFunction[function.Id].ToList();
            var elementCount = strips.Sum(s => elementsPerStrip.GetValueOrDefault(s.StripId));
            result.Add(new SubroutineInfo(
                function.Id,
                CleanText(function.Name) ?? string.Empty,
                strips.Count,
                elementCount,
                strips.Any(s => s.IsReturnStrip)));
        }

        return result;
    }

    // [INTENT AND RATIONALE]
    // The ladder section gives the agent exactly what it needs for the 'ladder' manifest: rung numbers (1..n by SeqNum),
    // comments, element type names (the same as in 'expect.type') and the operands on the pins.
    private static List<LadderSubroutineInfo> BuildLadder(InspectionSnapshot snapshot, string? subroutine, List<ToolIssue> issues)
    {
        var constants = snapshot.Operands
            .Where(o => o.TypeCode == ConstantOperandType)
            .GroupBy(o => o.Address)
            .ToDictionary(g => g.Key, g => CleanText(g.First().PowerUp));
        var functionNames = snapshot.LadderFunctions.ToDictionary(f => f.Id, f => CleanText(f.Name) ?? string.Empty);

        // [ALGORITHM AND MATH]
        // The fingerprint uses normalized constant values and function names, the same as the planner (see RungFingerprint).
        // [ERROR HANDLING AND EDGE CASES]
        // The planner reads OprndPowerUp = NULL as 0 (ProjectSnapshotReader.ToDecimal), so an empty constant value also gives 0 here;
        // otherwise the fingerprint from inspect would differ from the planner fingerprint and rungExpect would report a false PRJ043.
        var fingerprintConstants = new Dictionary<int, string?>();
        foreach (var operand in snapshot.Operands.Where(o => o.TypeCode == ConstantOperandType))
        {
            fingerprintConstants.TryAdd(
                operand.Address,
                RungFingerprint.NormalizeConstant(CleanText(operand.PowerUp)) ?? RungFingerprint.NormalizeConstant(0m));
        }

        var fingerprintNames = new Dictionary<int, string?>();
        foreach (var function in snapshot.LadderFunctions)
        {
            fingerprintNames.TryAdd(function.Id, RungFingerprint.NormalizeName(function.Name));
        }

        var elementsByStrip = snapshot.LadderElements.ToLookup(e => e.StripId);
        var bindingsByElement = snapshot.LadderBindings.ToLookup(b => b.ElementId);
        var stripsByFunction = snapshot.LadderStrips.ToLookup(s => s.FuncId);

        var functions = snapshot.LadderFunctions.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(subroutine))
        {
            var wanted = subroutine.Trim();
            functions = functions.Where(f => string.Equals(CleanText(f.Name), wanted, StringComparison.OrdinalIgnoreCase));
            if (!functions.Any())
            {
                issues.Add(new ToolIssue(
                    ToolIssueSeverity.Warning,
                    InspectionIssueCodes.ReadError,
                    Msg.Format(CoreText.Inspection_NoSuchFunction, wanted)));
            }
        }

        var result = new List<LadderSubroutineInfo>();
        foreach (var function in functions)
        {
            var rungs = new List<LadderRungInfo>();
            var number = 0;
            foreach (var strip in stripsByFunction[function.Id].OrderBy(s => s.SeqNum).ThenBy(s => s.StripId))
            {
                number++;
                var elements = elementsByStrip[strip.StripId]
                    .OrderBy(e => e.Ys)
                    .ThenBy(e => e.Xs)
                    .ThenBy(e => e.ElementId)
                    .Select(e => new LadderElementInfo(
                        e.Xs,
                        e.Ys,
                        VlxElementNames.NameOf(e.Type),
                        e.Dx == 0 ? null : e.Dx,
                        e.Dy == 0 ? null : e.Dy,
                        e.Flow == 0 ? null : e.Flow,
                        bindingsByElement[e.ElementId]
                            .OrderBy(b => b.OutIdx)
                            .ThenBy(b => b.InIdx)
                            .Select(b => new LadderOperandInfo(PinName(b), OperandText(b, constants, functionNames)))
                            .ToList()))
                    .ToList();
                var fingerprint = RungFingerprint.Compute(elementsByStrip[strip.StripId].Select(e => new FingerprintElement(
                    e.Type,
                    e.Xs,
                    e.Ys,
                    e.Dx,
                    e.Dy,
                    e.Flow,
                    bindingsByElement[e.ElementId]
                        .Select(b => new FingerprintPin(
                            b.InIdx,
                            b.OutIdx,
                            RungFingerprint.OperandText(
                                b.TypeCode,
                                b.Address,
                                address => fingerprintConstants.GetValueOrDefault(address),
                                address => fingerprintNames.GetValueOrDefault(address))))
                        .ToList())));
                rungs.Add(new LadderRungInfo(number, CleanText(strip.Comment), CleanText(strip.Label), strip.IsReturnStrip, strip.Height, elements)
                {
                    StripId = strip.StripId,
                    Fingerprint = fingerprint,
                });
            }

            result.Add(new LadderSubroutineInfo(CleanText(function.Name) ?? string.Empty, function.Id, function.FunctionType, rungs));
        }

        return result;
    }

    private const int ConstantOperandType = 37;

    internal static string PinName(LadderBindingRow binding) =>
        binding.OutIdx > 0
            ? string.Create(CultureInfo.InvariantCulture, $"out{binding.OutIdx}")
            : string.Create(CultureInfo.InvariantCulture, $"in{binding.InIdx}");

    private static string OperandText(LadderBindingRow binding, Dictionary<int, string?> constants, Dictionary<int, string> functionNames)
    {
        if (binding.TypeCode == OperandTypeCodes.SubroutineCall)
        {
            return "call:" + (functionNames.TryGetValue(binding.Address, out var name) && name.Length > 0
                ? name
                : binding.Address.ToString(CultureInfo.InvariantCulture));
        }

        if (binding.TypeCode == ConstantOperandType)
        {
            return constants.TryGetValue(binding.Address, out var value) && value is not null
                ? "#" + value
                : string.Create(CultureInfo.InvariantCulture, $"const[{binding.Address}]");
        }

        var typeName = OperandTypeCodes.NameOf(binding.TypeCode)
            ?? string.Create(CultureInfo.InvariantCulture, $"type{binding.TypeCode}");
        return string.Create(CultureInfo.InvariantCulture, $"{typeName} {binding.Address}");
    }

    private sealed class OperandAccumulator
    {
        public string? Description { get; set; }

        public string? PowerUp { get; set; }

        public int LadderRefs { get; set; }

        public int HmiRefs { get; set; }

        public bool HardwareIo { get; set; }
    }

    private static List<OperandTypeInfo> BuildOperands(InspectionSnapshot snapshot, List<ToolIssue> issues)
    {
        var map = new Dictionary<(int Type, int Address), OperandAccumulator>();
        var unknown = new SortedSet<int>();

        OperandAccumulator? Resolve(int code, int address)
        {
            if (OperandTypeCodes.IsIgnored(code))
            {
                return null;
            }

            if (OperandTypeCodes.NameOf(code) is null)
            {
                unknown.Add(code);
                return null;
            }

            if (!map.TryGetValue((code, address), out var accumulator))
            {
                accumulator = new OperandAccumulator();
                map[(code, address)] = accumulator;
            }

            return accumulator;
        }

        foreach (var row in snapshot.Operands)
        {
            var accumulator = Resolve(row.TypeCode, row.Address);
            if (accumulator is null)
            {
                continue;
            }

            accumulator.Description ??= CleanText(row.Description);
            if (row.PowerUpEnabled)
            {
                accumulator.PowerUp ??= CleanText(row.PowerUp);
            }
        }

        foreach (var row in snapshot.ElementOperands)
        {
            var accumulator = Resolve(row.TypeCode, row.Address);
            if (accumulator is not null)
            {
                accumulator.LadderRefs++;
            }
        }

        foreach (var row in snapshot.HmiOperands)
        {
            var accumulator = Resolve(row.TypeCode, row.Address);
            if (accumulator is not null)
            {
                accumulator.HmiRefs++;
            }
        }

        foreach (var row in snapshot.HwOperands)
        {
            var accumulator = Resolve(row.TypeCode, row.Address);
            if (accumulator is not null)
            {
                accumulator.HardwareIo = true;
            }
        }

        if (unknown.Count > 0)
        {
            var codes = string.Join(", ", unknown.Select(c => c.ToString(CultureInfo.InvariantCulture)));
            issues.Add(new ToolIssue(
                ToolIssueSeverity.Warning,
                InspectionIssueCodes.UnknownOperandTypes,
                Msg.Format(CoreText.Inspection_UnknownOperandTypeCodes, codes)));
        }

        return map
            .GroupBy(kv => OperandTypeCodes.NameOf(kv.Key.Type)!)
            .OrderBy(g => OperandTypeCodes.OrderOf(g.Key))
            .Select(g =>
            {
                var items = g
                    .OrderBy(kv => kv.Key.Address)
                    .Select(kv => new OperandInfo(
                        kv.Key.Address,
                        kv.Value.Description,
                        kv.Value.PowerUp,
                        kv.Value.LadderRefs,
                        kv.Value.HmiRefs,
                        kv.Value.HardwareIo))
                    .ToList();
                return new OperandTypeInfo(g.Key, items.Count, FormatRanges(items.Select(i => i.Address)), items);
            })
            .ToList();
    }

    // [INTENT AND RATIONALE]
    // Without --display the section stays a summary (Id, name, counts, page GUID). With --display only the indicated screens are
    // returned with element details; a screen given as a number is recognized by Id, and when there is no such Id, by name.
    private static List<DisplayInfo> BuildDisplays(InspectionSnapshot snapshot, IReadOnlyList<string>? displays, List<ToolIssue> issues)
    {
        var elements = snapshot.HmiElements.GroupBy(e => e.DisplayId).ToDictionary(g => g.Key, g => g.Count());
        var jumps = snapshot.HmiJumps.GroupBy(j => j.PageNum).ToDictionary(g => g.Key, g => g.Count());
        var pages = displays is { Count: > 0 } ? SelectPages(snapshot, displays) : snapshot.Pages;
        var detailed = displays is { Count: > 0 };
        return pages
            .Select(p => new DisplayInfo(p.Id, CleanText(p.Description), elements.GetValueOrDefault(p.Id), jumps.GetValueOrDefault(p.Id))
            {
                Guid = p.Guid,
                Details = detailed ? DisplayDetailsBuilder.Build(snapshot, p.Id, issues) : null,
            })
            .ToList();
    }

    private static List<PageRow> SelectPages(InspectionSnapshot snapshot, IReadOnlyList<string> displays)
    {
        var selected = new List<PageRow>();
        foreach (var token in displays)
        {
            var wanted = token.Trim();
            var matches = int.TryParse(wanted, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                ? snapshot.Pages.Where(p => p.Id == id).ToList()
                : [];
            if (matches.Count == 0)
            {
                matches = snapshot.Pages
                    .Where(p => string.Equals(CleanText(p.Description), wanted, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            if (matches.Count == 0)
            {
                var known = string.Join(", ", snapshot.Pages.OrderBy(p => p.Id).Select(p => $"{p.Id.ToString(CultureInfo.InvariantCulture)} {CleanText(p.Description)}".TrimEnd()));
                throw new DisplayNotFoundException(
                    Msg.Format(
                        CoreText.Inspection_UnknownDisplay,
                        InspectionIssueCodes.UnknownDisplay,
                        wanted,
                        known.Length == 0 ? CoreText.Inspection_None : known));
            }

            foreach (var page in matches)
            {
                if (selected.All(s => s.Id != page.Id))
                {
                    selected.Add(page);
                }
            }
        }

        return selected;
    }

    // Trend curves: CurveID = (TrendID - 1) * 8 + n, n = 1..8.
    private static List<TrendInfo> BuildTrends(InspectionSnapshot snapshot) =>
        snapshot.Trends
            .Select(t =>
            {
                var first = (t.Id - 1) * 8 + 1;
                var last = t.Id * 8;
                var curves = snapshot.Curves.Count(c => c.Id >= first && c.Id <= last);
                return new TrendInfo(t.Id, CleanText(t.Name), t.SamplingInterval, t.HistoryPoints, curves);
            })
            .ToList();
}
