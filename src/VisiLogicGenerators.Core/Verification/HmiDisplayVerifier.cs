using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Verification;

/// <summary>Screen verifier settings; the jump limit by default follows the V350 rule (4 jumps per screen).</summary>
public sealed record HmiVerifyOptions(int MaxJumpsPerDisplay = HmiCodes.MaxJumpsPerDisplay, HmiScreen? Screen = null);

public sealed record HmiElementRow(
    int? Id,
    int? DisplayId,
    int? Type,
    int? Xs,
    int? Ys,
    int? Dx,
    int? Dy,
    bool HasBinary,
    int? FontNumber = null,
    string? Text = null,
    int? HatchStyle = null,
    int? PenWidth = null);

public sealed record HmiJumpRow(int? PageNum, int? DispOpAddress);

public sealed record HmiOperandRow(int? ElementId);

/// <summary>Content of the screen database needed for verification.</summary>
public sealed record HmiSnapshot(
    IReadOnlyList<int> PageIds,
    int PagesAllCount,
    int NotesCount,
    IReadOnlyList<HmiElementRow> Elements,
    IReadOnlyList<HmiJumpRow> Jumps,
    IReadOnlyList<HmiOperandRow> Operands);

/// <summary>Verification of a .vld archive: ZIP container, consistency of page tables, geometry, bindings and jump limit.</summary>
public static class HmiDisplayVerifier
{
    public static VerificationReport VerifyFile(VisiLogicDatabaseOptions database, string vldPath, HmiVerifyOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(vldPath);
        var report = new VerificationReport(vldPath);
        if (!File.Exists(vldPath))
        {
            report.Error("VLD001", CoreText.Common_FileNotFound);
            return report;
        }

        var work = HmiVldArchive.CreateWorkDirectory("vld_verify");
        try
        {
            var udb = Path.Combine(work, HmiVldArchive.DatabaseEntryName);
            try
            {
                if (!HmiVldArchive.TryExtractDatabase(vldPath, udb))
                {
                    report.Error("VLD002", Msg.Format(CoreText.Verification_VldMissingEntry, HmiVldArchive.DatabaseEntryName));
                    return report;
                }
            }
            catch (InvalidDataException ex)
            {
                report.Error("VLD003", Msg.Format(CoreText.Verification_VldInvalidZip, ex.Message));
                return report;
            }

            try
            {
                return Verify(ReadSnapshot(database, udb), vldPath, options);
            }
            catch (OleDbException ex)
            {
                // [ERROR HANDLING AND EDGE CASES]
                // The database schema depends on the VisiLogic version; a missing table or column should not end with an exception.
                // [WARNINGS AND CONSEQUENCES]
                // This is an error, not a warning: no screen check was run, so a report without errors
                // (exit code 0) would falsely confirm the correctness of a file that could not be read.
                report.Error("VLD004", Msg.Format(CoreText.Verification_VldDatabaseReadFailed, ex.Message));
                return report;
            }
        }
        finally
        {
            HmiVldArchive.TryDeleteDirectory(work);
        }
    }

    public static VerificationReport Verify(HmiSnapshot snapshot, string target = "vld", HmiVerifyOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var settings = options ?? new HmiVerifyOptions();
        var report = new VerificationReport(target);

        if (snapshot.PageIds.Count == 0)
        {
            report.Error("VLD010", CoreText.Verification_VldPagesEmpty);
        }
        else if (snapshot.PageIds.Count != snapshot.PagesAllCount || snapshot.PageIds.Count != snapshot.NotesCount)
        {
            report.Error("VLD011", Msg.Format(CoreText.Verification_VldTableMismatch, snapshot.PageIds.Count, snapshot.PagesAllCount, snapshot.NotesCount));
        }

        CheckJumps(snapshot, settings, report);
        CheckElements(snapshot, settings.Screen ?? HmiScreen.Default, report);

        if (report.IsValid)
        {
            report.Info("VLD000", Msg.Format(CoreText.Verification_VldSummary, snapshot.PageIds.Count, snapshot.Elements.Count, snapshot.Jumps.Count));
        }

        return report;
    }

    private static void CheckJumps(HmiSnapshot snapshot, HmiVerifyOptions options, VerificationReport report)
    {
        if (options.MaxJumpsPerDisplay > HmiCodes.MaxJumpsPerDisplay)
        {
            report.Warning(
                "VLD020",
                Msg.Format(CoreText.Verification_VldJumpLimitAboveRule, options.MaxJumpsPerDisplay, HmiCodes.MaxJumpsPerDisplay));
        }

        var pageIds = snapshot.PageIds.ToHashSet();
        foreach (var group in snapshot.Jumps.Where(j => j.PageNum is not null).GroupBy(j => j.PageNum!.Value))
        {
            var count = group.Count();
            if (count > options.MaxJumpsPerDisplay)
            {
                report.Error("VLD021", Msg.Format(CoreText.Verification_VldJumpLimitExceeded, group.Key, count, options.MaxJumpsPerDisplay));
            }
            else if (count > HmiCodes.MaxJumpsPerDisplay)
            {
                report.Warning("VLD022", Msg.Format(CoreText.Verification_VldJumpRuleExceeded, group.Key, count, HmiCodes.MaxJumpsPerDisplay));
            }

            if (pageIds.Count > 0 && !pageIds.Contains(group.Key))
            {
                report.Error("VLD023", Msg.Format(CoreText.Verification_VldJumpsOnMissingScreen, group.Key));
            }
        }

        foreach (var jump in snapshot.Jumps.Where(j => j.DispOpAddress is not null && pageIds.Count > 0 && !pageIds.Contains(j.DispOpAddress.Value)))
        {
            report.Error("VLD024", Msg.Format(CoreText.Verification_VldJumpToMissingScreen, jump.PageNum, jump.DispOpAddress));
        }
    }

    private static void CheckElements(HmiSnapshot snapshot, HmiScreen screen, VerificationReport report)
    {
        var pageIds = snapshot.PageIds.ToHashSet();
        var elementIds = new HashSet<int>();

        foreach (var element in snapshot.Elements)
        {
            var place = Msg.Format(CoreText.Verification_ElementPlace, element.Id?.ToString(CultureInfo.InvariantCulture) ?? "NULL");
            if (element.Id is null || element.DisplayId is null || element.Type is null
                || element.Xs is null || element.Ys is null || element.Dx is null || element.Dy is null)
            {
                report.Error("VLD030", CoreText.Verification_VldElementNull, place);
                continue;
            }

            if (!elementIds.Add(element.Id.Value))
            {
                report.Error("VLD031", CoreText.Verification_VldDuplicateElementId, place);
            }

            if (pageIds.Count > 0 && !pageIds.Contains(element.DisplayId.Value))
            {
                report.Error("VLD032", Msg.Format(CoreText.Verification_VldElementMissingScreen, element.DisplayId), place);
            }

            if (!screen.Contains(element.Xs.Value, element.Ys.Value, element.Dx.Value, element.Dy.Value))
            {
                report.Error(
                    "VLD033",
                    Msg.Format(CoreText.Verification_VldElementOffScreen, screen, element.Xs, element.Ys, element.Dx, element.Dy),
                    place);
            }

            if (element.Type == HmiCodes.Variable && !element.HasBinary)
            {
                report.Error("VLD034", CoreText.Verification_VldVariableWithoutBag, place);
            }

            CheckText(element, place, report);

            if (element.Type == HmiCodes.Rectangle && element.HatchStyle is { } hatch && hatch != HmiCodes.HatchNone)
            {
                report.Warning("VLD038", Msg.Format(CoreText.Verification_VldHatchedFrame, hatch, HmiCodes.HatchNone), place);
            }
            else if (element.Type == HmiCodes.Rectangle && element.PenWidth == 0)
            {
                report.Warning("VLD038", CoreText.Verification_VldFrameWithoutOutline, place);
            }
        }

        foreach (var operand in snapshot.Operands.Where(o => o.ElementId is null || !elementIds.Contains(o.ElementId.Value)))
        {
            report.Error("VLD035", Msg.Format(CoreText.Verification_VldOperandUnknownElement, operand.ElementId?.ToString(CultureInfo.InvariantCulture) ?? "NULL"));
        }
    }

    // [ERROR HANDLING AND EDGE CASES]
    // A label or button whose text does not fit into the field is not compiled by VisiLogic and does not
    // appear on the controller. A font outside the template may exist in the target project, so it is only a warning.
    private static void CheckText(HmiElementRow element, string place, VerificationReport report)
    {
        if (element.Type is not (HmiCodes.Label or HmiCodes.Button) || element.FontNumber is not { } fontNumber)
        {
            return;
        }

        if (!HmiFonts.TryGet(fontNumber, out var font))
        {
            report.Warning("VLD037", Msg.Format(CoreText.Verification_VldFontNotInTemplate, fontNumber), place);
            return;
        }

        var text = element.Text ?? string.Empty;
        var margin = element.Type == HmiCodes.Button ? 4 : 2;
        if (element.Dy < font.MinElementHeight || font.TextWidth(text) + margin > element.Dx)
        {
            report.Error(
                "VLD036",
                Msg.Format(CoreText.Verification_VldTextDoesNotFit, text, element.Dx, element.Dy, font.Name, font.MinElementHeight, font.TextWidth(text) + margin),
                place);
        }
    }

    public static HmiSnapshot ReadSnapshot(VisiLogicDatabaseOptions database, string udbPath)
    {
        using var connection = database.OpenConnection(udbPath, readOnly: true, usePassword: false);
        return new HmiSnapshot(
            Query(connection, "SELECT Id FROM Pages", r => Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture)),
            Scalar(connection, "SELECT COUNT(*) FROM Pages_all"),
            Scalar(connection, "SELECT COUNT(*) FROM DisplayNote"),
            Query(
                connection,
                "SELECT ID, DisplayID, [Type], Xs, Ys, Dx, Dy, [Binary], FontNumber, [Text], HatchStyle, PenWidth FROM HMI_Elements",
                r => new HmiElementRow(
                    Int(r, 0),
                    Int(r, 1),
                    Int(r, 2),
                    Int(r, 3),
                    Int(r, 4),
                    Int(r, 5),
                    Int(r, 6),
                    !r.IsDBNull(7),
                    Int(r, 8),
                    r.IsDBNull(9) ? null : Convert.ToString(r.GetValue(9), CultureInfo.InvariantCulture),
                    Int(r, 10),
                    Int(r, 11))),
            Query(connection, "SELECT PageNum, DispOpAddress FROM HMIJumps", r => new HmiJumpRow(Int(r, 0), Int(r, 1))),
            Query(connection, "SELECT ElementID FROM HMI_Operands", r => new HmiOperandRow(Int(r, 0))));
    }

    private static int Scalar(OleDbConnection connection, string sql)
    {
        using var command = new OleDbCommand(sql, connection);
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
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
}
