using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Verification;

public sealed record VlxFunctionRow(int? FuncId, string? FuncName);

public sealed record VlxStripRow(int? StripId, int? SeqNum, int? IsReturnStrip);

public sealed record VlxElementRow(int? ElementId, int? StripId, int? ElementType, int? Xs, int? Ys, int? Dx, int? Dy);

public sealed record VlxBindingRow(int? ElementId, int? TypeCode, int? Address);

public sealed record VlxOperandRow(int? TypeCode, int? Address);

/// <summary>Content of a .vlx file needed for verification; NULL values from the database are carried as null.</summary>
public sealed record VlxSnapshot(
    IReadOnlyList<VlxFunctionRow> Functions,
    IReadOnlyList<VlxStripRow> Strips,
    IReadOnlyList<VlxElementRow> Elements,
    IReadOnlyList<VlxBindingRow> Bindings,
    IReadOnlyList<VlxOperandRow> Operands);

/// <summary>Verification of a .vlx subroutine: pure rule logic on <see cref="VlxSnapshot"/> and a thin Jet database reader.</summary>
public static class VlxVerifier
{
    /// <summary>Coil column in the layout before beta.11; accepted with warning VLX038.</summary>
    private const int LegacyCoilColumn = 74;

    public static VerificationReport VerifyFile(VisiLogicDatabaseOptions database, string path)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            var missing = new VerificationReport(path);
            missing.Error("VLX001", CoreText.Common_FileNotFound);
            return missing;
        }

        return Verify(ReadSnapshot(database, path), path);
    }

    public static VerificationReport Verify(VlxSnapshot snapshot, string target = "vlx")
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var report = new VerificationReport(target);

        CheckFunction(snapshot, report);
        CheckStrips(snapshot, report);
        CheckElements(snapshot, report);
        CheckBindings(snapshot, report);

        if (report.IsValid)
        {
            report.Info(
                "VLX000",
                Msg.Format(CoreText.Verification_VlxSummary, snapshot.Strips.Count, snapshot.Elements.Count, snapshot.Bindings.Count, snapshot.Operands.Count));
        }

        return report;
    }

    private static void CheckFunction(VlxSnapshot snapshot, VerificationReport report)
    {
        if (snapshot.Functions.Count == 0)
        {
            report.Error("VLX010", CoreText.Verification_VlxNoFunctionRecord);
            return;
        }

        if (snapshot.Functions.Count > 1)
        {
            report.Warning("VLX011", Msg.Format(CoreText.Verification_VlxSeveralFunctionRecords, snapshot.Functions.Count));
        }

        var function = snapshot.Functions[0];
        if (function.FuncId is null)
        {
            report.Error("VLX012", CoreText.Verification_VlxFuncIdNull);
        }

        if (string.IsNullOrWhiteSpace(function.FuncName))
        {
            report.Error("VLX013", CoreText.Verification_VlxFuncNameEmpty);
        }
    }

    private static void CheckStrips(VlxSnapshot snapshot, VerificationReport report)
    {
        if (snapshot.Strips.Any(s => s.StripId is null || s.SeqNum is null))
        {
            report.Error("VLX020", CoreText.Verification_VlxStripNull);
        }

        var duplicated = snapshot.Strips.Where(s => s.StripId is not null).GroupBy(s => s.StripId).Where(g => g.Count() > 1).Select(g => g.Key);
        foreach (var id in duplicated)
        {
            report.Error("VLX021", Msg.Format(CoreText.Verification_VlxDuplicateStripId, id));
        }

        var returns = snapshot.Strips.Where(s => s.IsReturnStrip is not null and not 0).ToList();
        if (returns.Count != 1)
        {
            report.Error("VLX022", Msg.Format(CoreText.Verification_VlxReturnStripCount, returns.Count));
            return;
        }

        var lastSequence = snapshot.Strips.Where(s => s.SeqNum is not null).Max(s => s.SeqNum);
        if (returns[0].SeqNum != lastSequence)
        {
            report.Error("VLX023", CoreText.Verification_VlxReturnStripNotLast);
        }
    }

    private static void CheckElements(VlxSnapshot snapshot, VerificationReport report)
    {
        var stripsById = snapshot.Strips.Where(s => s.StripId is not null).GroupBy(s => s.StripId!.Value).ToDictionary(g => g.Key, g => g.First());

        foreach (var duplicate in snapshot.Elements.Where(e => e.ElementId is not null).GroupBy(e => e.ElementId).Where(g => g.Count() > 1))
        {
            report.Error("VLX030", Msg.Format(CoreText.Verification_VlxDuplicateElementId, duplicate.Key));
        }

        // [INTENT AND RATIONALE]
        // A rung with segments 101 has branches or parallel outputs in lower rows (RungRow + sum of element heights),
        // so Ys > RungRow is valid in it; in rungs without vertical lines the row must still equal RungRow.
        var stripsWithBranches = snapshot.Elements
            .Where(e => e.StripId is not null && e.ElementType == (int)VlxOpcode.WireVertical)
            .Select(e => e.StripId!.Value)
            .ToHashSet();

        foreach (var element in snapshot.Elements)
        {
            var place = Msg.Format(CoreText.Verification_ElementPlace, element.ElementId?.ToString(CultureInfo.InvariantCulture) ?? "NULL");
            if (element.ElementId is null || element.StripId is null || element.ElementType is null
                || element.Xs is null || element.Ys is null || element.Dx is null || element.Dy is null)
            {
                report.Error("VLX031", CoreText.Verification_VlxElementNull, place);
                continue;
            }

            if (!stripsById.TryGetValue(element.StripId.Value, out var strip))
            {
                report.Error("VLX032", Msg.Format(CoreText.Verification_VlxElementUnknownStrip, element.StripId), place);
                continue;
            }

            if (!VlxGeometry.IsKnownOpcode(element.ElementType.Value))
            {
                report.Warning("VLX033", Msg.Format(CoreText.Verification_VlxUnknownElementCode, element.ElementType), place);
            }

            var isReturn = strip.IsReturnStrip is not null and not 0;
            var expectedRow = isReturn ? VlxGeometry.ReturnRow : VlxGeometry.RungRow;
            var rowAllowed = element.Ys == expectedRow
                || (!isReturn && element.Ys > expectedRow && stripsWithBranches.Contains(element.StripId.Value));
            if (!rowAllowed)
            {
                report.Warning("VLX034", Msg.Format(CoreText.Verification_VlxUnexpectedRow, element.Ys, expectedRow), place);
            }

            if (IsCoil(element.ElementType.Value) && element.Xs != VlxGeometry.CoilColumn)
            {
                // [ERROR HANDLING AND EDGE CASES]
                // A coil in column 74 is a valid but former layout (before beta.11): warning VLX038 instead of error VLX035.
                if (element.Xs == LegacyCoilColumn)
                {
                    report.Warning("VLX038", Msg.Format(CoreText.Verification_VlxLegacyCoilLayout, LegacyCoilColumn), place);
                }
                else
                {
                    report.Error("VLX035", Msg.Format(CoreText.Verification_VlxCoilColumn, VlxGeometry.CoilColumn, element.Xs), place);
                }
            }
        }

        CheckOverlaps(snapshot, report);
        CheckJunctions(snapshot, report);
    }

    // [INTENT AND RATIONALE]
    // VLX037 (warning): a segment 101 not touching the end of a line 100 or an element edge, or a line 100 passing through a junction point
    // without being split; VisiLogic may then draw the branch as not connected. The rule is shared with PRJ125 (LadderJunctionChecker).
    private static void CheckJunctions(VlxSnapshot snapshot, VerificationReport report)
    {
        var complete = snapshot.Elements
            .Where(e => e is { ElementId: not null, StripId: not null, ElementType: not null, Xs: not null, Ys: not null, Dx: not null, Dy: not null })
            .GroupBy(e => e.StripId!.Value);
        foreach (var strip in complete)
        {
            var geometry = strip
                .Select(e => new LadderGeometryElement(e.ElementId!.Value, e.ElementType!.Value, e.Xs!.Value, e.Ys!.Value, e.Dx!.Value, e.Dy!.Value))
                .ToList();
            foreach (var issue in LadderJunctionChecker.Check(geometry))
            {
                report.Warning("VLX037", Msg.Format(CoreText.Verification_VlxStripIssue, strip.Key, issue.Message), Msg.Format(CoreText.Verification_ElementPlace, issue.ElementId));
            }
        }
    }

    private static void CheckOverlaps(VlxSnapshot snapshot, VerificationReport report)
    {
        // [ERROR HANDLING AND EDGE CASES]
        // Vertical lines (101) have Dx = 0 and start in the column where a horizontal line ends or starts, so they are not part of the overlap check.
        var complete = snapshot.Elements.Where(
            e => e is { ElementId: not null, StripId: not null, Xs: not null, Ys: not null, Dx: not null }
                && e.ElementType != (int)VlxOpcode.WireVertical);
        foreach (var group in complete.GroupBy(e => (e.StripId, e.Ys)))
        {
            var ordered = group.OrderBy(e => e.Xs).ToList();
            for (var i = 1; i < ordered.Count; i++)
            {
                // [ALGORITHM AND MATH]
                // The end of a horizontal line 100 is Xs + Dx; the end of other elements is Xs + width from the geometry (their Dx is not the width).
                // Touching elements (Xs of the next == end of the previous) are not an overlap.
                var previous = ordered[i - 1];
                var previousEnd = previous.Xs!.Value + (previous.ElementType == (int)VlxOpcode.WireHorizontal
                    ? previous.Dx!.Value
                    : VlxGeometry.WidthOf(previous.ElementType ?? 0) ?? 0);
                if (ordered[i].Xs < previousEnd)
                {
                    report.Error(
                        "VLX036",
                        Msg.Format(CoreText.Verification_VlxElementsOverlap, ordered[i - 1].ElementId, ordered[i].ElementId, group.Key.StripId));
                }
            }
        }
    }

    private static void CheckBindings(VlxSnapshot snapshot, VerificationReport report)
    {
        var elementIds = snapshot.Elements.Where(e => e.ElementId is not null).Select(e => e.ElementId!.Value).ToHashSet();
        var registry = snapshot.Operands.Where(o => o.TypeCode is not null && o.Address is not null).Select(o => (o.TypeCode!.Value, o.Address!.Value)).ToHashSet();

        if (snapshot.Operands.Any(o => o.TypeCode is null || o.Address is null))
        {
            report.Error("VLX040", CoreText.Verification_VlxOperandNull);
        }

        if (snapshot.Bindings.Count > 0 && snapshot.Operands.Count == 0)
        {
            report.Warning("VLX041", CoreText.Verification_VlxEmptyRegistry);
        }

        foreach (var binding in snapshot.Bindings)
        {
            if (binding.ElementId is null || binding.TypeCode is null || binding.Address is null)
            {
                report.Error("VLX042", CoreText.Verification_VlxBindingNull);
                continue;
            }

            var place = Msg.Format(CoreText.Verification_ElementPlace, binding.ElementId);
            if (!elementIds.Contains(binding.ElementId.Value))
            {
                report.Error("VLX043", CoreText.Verification_VlxBindingUnknownElement, place);
            }

            var type = binding.TypeCode.Value;
            var isSpecial = type is VlxOperandTypes.SubroutineCall or VlxOperandTypes.Constant;
            if (!VlxOperandTypes.IsKnownCode(type))
            {
                report.Warning("VLX044", Msg.Format(CoreText.Verification_VlxUnknownOperandType, type), place);
            }
            else if (!isSpecial && binding.Address is < 0 or > 8191)
            {
                report.Error("VLX045", Msg.Format(CoreText.Verification_VlxAddressOutOfRange, binding.Address), place);
            }

            if (!isSpecial && !registry.Contains((type, binding.Address.Value)))
            {
                report.Warning("VLX046", Msg.Format(CoreText.Verification_VlxOperandNotRegistered, type, binding.Address), place);
            }
        }
    }

    private static bool IsCoil(int opcode) => opcode is (int)VlxOpcode.CoilDirect or (int)VlxOpcode.CoilInverted or (int)VlxOpcode.CoilSet
        or (int)VlxOpcode.CoilReset or (int)VlxOpcode.CoilToggle;

    public static VlxSnapshot ReadSnapshot(VisiLogicDatabaseOptions database, string path)
    {
        using var connection = database.OpenConnection(path, readOnly: true);
        return new VlxSnapshot(
            Query(connection, "SELECT FuncID, FuncName FROM expimp_LdrFunctions", r => new VlxFunctionRow(Int(r, 0), Str(r, 1))),
            Query(connection, "SELECT StripID, SeqNum, IsReturnStrip FROM expimp_LdrStrips", r => new VlxStripRow(Int(r, 0), Int(r, 1), Int(r, 2))),
            Query(
                connection,
                "SELECT ElmntID, StripID, ElmntType, Xs, Ys, Dx, Dy FROM expimp_LdrElements",
                r => new VlxElementRow(Int(r, 0), Int(r, 1), Int(r, 2), Int(r, 3), Int(r, 4), Int(r, 5), Int(r, 6))),
            Query(
                connection,
                "SELECT ElmntID, Elmnt_Oprnd_Type, Elmnt_Oprnd_Adrs FROM expimp_LdrElmsOprs",
                r => new VlxBindingRow(Int(r, 0), Int(r, 1), Int(r, 2))),
            Query(connection, "SELECT OprndType, OprndAddress FROM expimp_LdrOperands", r => new VlxOperandRow(Int(r, 0), Int(r, 1))));
    }

    private static List<T> Query<T>(OleDbConnection connection, string sql, Func<OleDbDataReader, T> map)
    {
        // [WARNINGS AND CONSEQUENCES]
        // The queries are constant literals without user data.
        using var command = new OleDbCommand(sql, connection);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    private static int? Int(OleDbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private static string? Str(OleDbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
}
