using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Verification;

/// <summary>HMI element layout and consistency checks: text fit, overlap, mirror columns and duplicated touch (PRJ133-PRJ137).</summary>
public static partial class ProjectVerifier
{
    private const int PurposeTouch = 2;
    private const int PurposeVisibility = 5;
    private const int TouchKeypadEntry = -2;
    private const int Flat3DWidthMargin = 8;
    private const int Flat3DHeightMargin = 7;
    private const int MaxTextInMessage = 30;
    private const int MaxListedDisplays = 5;

    private static readonly HashSet<int> LayoutTypes = new() { HmiCodes.Label, HmiCodes.Variable, HmiCodes.Button };

    private static readonly string[] BinaryTextKeys = ["txt_1", "txt_2"];

    private static readonly string[] LayoutRequiredColumns = ["ID", "DisplayID", "Type", "Xs", "Ys", "Dx", "Dy"];

    private static readonly string[] LayoutOptionalColumns = ["VarType", "Flat3D", "FontNumber", "TouchOprndAddr", "VisibleOpAddr", "Binary", "Text"];

    private static string Inv(int value) => value.ToString(CultureInfo.InvariantCulture);

    // [ALGORITHM AND MATH]
    // The required element size is the text size in the element font plus the frame: Flat3D != 0 gives Dx >= w + 8 and Dy >= h + 7,
    // flat static text (type 4) Dx >= w + 2 (w + 0 on monochrome panels), other flat elements Dx >= w; a flat element requires Dy >= h.
    // The text of a binary variable (VarType 2) is measured with the wider of the states txt_1 and txt_2 in the drawingtext_fontnumber font,
    // a numeric variable (VarType 8) with the text format + postfix in the fontnumber font; other variables are skipped.
    private static void CheckHmiText(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        if (!snapshot.Scope.HmiLayout || !snapshot.Scope.HmiText || snapshot.HmiLayout.Count == 0)
        {
            return;
        }

        var fonts = new Dictionary<int, VerifyFontRow>();
        foreach (var font in snapshot.Fonts)
        {
            fonts.TryAdd(font.FontCrc, font);
        }

        var metricsCache = new Dictionary<int, HmiFontMetrics?>();
        var unknownFonts = new SortedDictionary<int, List<int>>();

        foreach (var element in snapshot.HmiLayout.Where(e => LayoutTypes.Contains(e.Type)).OrderBy(e => e.DisplayId).ThenBy(e => e.Id))
        {
            var source = ReadFitSource(element);
            if (source is null)
            {
                continue;
            }

            if (!metricsCache.TryGetValue(source.FontNumber, out var metrics))
            {
                metrics = fonts.TryGetValue(source.FontNumber, out var row) && row.Header is { } header
                    ? (row.IsLegacy ? HmiFontMetrics.ParseLegacy(header) : HmiFontMetrics.Parse(header))
                    : null;
                metricsCache[source.FontNumber] = metrics;
            }

            if (metrics is null)
            {
                if (!unknownFonts.TryGetValue(source.FontNumber, out var ids))
                {
                    ids = [];
                    unknownFonts[source.FontNumber] = ids;
                }

                ids.Add(element.Id);
                continue;
            }

            var widest = source.Texts.OrderByDescending(metrics.Measure).First();
            var width = metrics.Measure(widest);
            var requiredDx = element.Flat3D != 0 ? width + Flat3DWidthMargin : element.Type == HmiCodes.Label ? width + snapshot.Scope.FlatTextMargin : width;
            var requiredDy = element.Flat3D != 0 ? metrics.Height + Flat3DHeightMargin : metrics.Height;
            if (element.Dx >= requiredDx && element.Dy >= requiredDy)
            {
                continue;
            }

            var shown = widest.Length > MaxTextInMessage ? widest[..MaxTextInMessage] + "..." : widest;
            report.Warning(
                ProjectIssueCodes.VerifyHmiTextOverflow,
                Msg.Format(CoreText.Verification_HmiTextOverflow, element.Id, element.DisplayId, shown, element.Dx, requiredDx, element.Dy, requiredDy));
        }

        foreach (var (fontNumber, ids) in unknownFonts)
        {
            var sample = string.Join(", ", ids.Take(MaxListedIds).Select(Inv));
            var suffix = ids.Count > MaxListedIds ? Msg.Format(CoreText.Verification_MoreSuffix, ids.Count - MaxListedIds) : string.Empty;
            report.Warning(
                ProjectIssueCodes.VerifyHmiFontUnknown,
                Msg.Format(CoreText.Verification_HmiFontUnknown, fontNumber, ids.Count, sample, suffix));
        }
    }

    private sealed record FitSource(IReadOnlyList<string> Texts, int FontNumber);

    // [ERROR HANDLING AND EDGE CASES]
    // A corrupted property bag or missing text means the element is skipped (without a warning): there is nothing to measure,
    // and the validity of the bag itself is examined by a separate screen check.
    private static FitSource? ReadFitSource(VerifyHmiLayoutRow element)
    {
        if (element.Type != HmiCodes.Variable)
        {
            var text = (element.Text ?? string.Empty).TrimEnd('\0');
            return text.Length == 0 ? null : new FitSource([text], element.FontNumber);
        }

        if (element.VarType != HmiCodes.VarBinaryText && element.VarType != HmiCodes.VarNumeric)
        {
            return null;
        }

        var bag = ReadBag(element.Binary);
        if (bag.Count == 0)
        {
            return null;
        }

        if (element.VarType == HmiCodes.VarBinaryText)
        {
            var texts = new List<string>();
            foreach (var key in BinaryTextKeys)
            {
                if (bag.TryGetValue(key, out var value) && value.Length > 0)
                {
                    texts.Add(value);
                }
            }

            return texts.Count == 0 ? null : new FitSource(texts, BagFont(bag, "drawingtext_fontnumber", element.FontNumber));
        }

        var numeric = bag.GetValueOrDefault("format", string.Empty) + bag.GetValueOrDefault("postfix", string.Empty);
        return numeric.Length == 0 ? null : new FitSource([numeric], BagFont(bag, "fontnumber", element.FontNumber));
    }

    private static int BagFont(Dictionary<string, string> bag, string key, int fallback) =>
        bag.TryGetValue(key, out var text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : fallback;

    private static Dictionary<string, string> ReadBag(byte[]? binary)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (binary is not { Length: > 0 })
        {
            return result;
        }

        IReadOnlyList<HmiPropertyBag.BagEntry> entries;
        try
        {
            entries = HmiPropertyBag.Parse(binary);
        }
        catch (InvalidDataException)
        {
            return result;
        }

        foreach (var entry in entries)
        {
            var value = entry.TextValue ?? entry.IntValue?.ToString(CultureInfo.InvariantCulture);
            if (value is not null)
            {
                result.TryAdd(entry.Name, value);
            }
        }

        return result;
    }

    // [ALGORITHM AND MATH]
    // Two rectangles overlap when their intersection has a non-empty area: a.Xs < b.Xs + b.Dx and b.Xs < a.Xs + a.Dx,
    // and the same for the Y axis. Touching edges are not an overlap. A pair is counted once (a.ID < b.ID).
    // [ERROR HANDLING AND EDGE CASES]
    // Elements with different visibility operands (purpose 5) in the same place are a native VisiLogic pattern (interchangeable
    // messages and buttons shown alternately), so such a pair is not an overlap. The same visibility operand
    // or a condition on one side only still gives a warning, because both elements can be visible at the same time.
    private static void CheckHmiOverlap(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        if (!snapshot.Scope.HmiLayout || snapshot.HmiLayout.Count == 0)
        {
            return;
        }

        var visibility = new Dictionary<int, VerifyHmiPurposeRow>();
        foreach (var row in snapshot.HmiPurposes.Where(p => p.Purpose == PurposeVisibility))
        {
            visibility.TryAdd(row.ElementId, row);
        }

        foreach (var display in snapshot.HmiLayout
                     .Where(e => LayoutTypes.Contains(e.Type) && e.Dx > 0 && e.Dy > 0)
                     .GroupBy(e => e.DisplayId)
                     .OrderBy(g => g.Key))
        {
            var items = display.OrderBy(e => e.Id).ToList();
            var pairs = new List<string>();
            var count = 0;
            for (var i = 0; i < items.Count; i++)
            {
                for (var j = i + 1; j < items.Count; j++)
                {
                    var a = items[i];
                    var b = items[j];
                    if (a.Xs < b.Xs + b.Dx && b.Xs < a.Xs + a.Dx && a.Ys < b.Ys + b.Dy && b.Ys < a.Ys + a.Dy
                        && !HaveExclusiveVisibility(a, b, visibility))
                    {
                        count++;
                        if (pairs.Count < MaxListedIds)
                        {
                            pairs.Add($"{Inv(a.Id)}/{Inv(b.Id)}");
                        }
                    }
                }
            }

            if (count == 0)
            {
                continue;
            }

            var suffix = count > MaxListedIds ? Msg.Format(CoreText.Verification_MoreSuffix, count - MaxListedIds) : string.Empty;
            report.Warning(
                ProjectIssueCodes.VerifyHmiOverlap,
                Msg.Format(CoreText.Verification_HmiOverlap, display.Key, count, string.Join(", ", pairs), suffix));
        }
    }

    // [ALGORITHM AND MATH]
    // The visibility operand is taken from HMI_Operands (type and address); without a purpose 5 row, from the mirror column VisibleOpAddr
    // (address only). A pair is disjoint when both elements have a condition and the operands differ; when the type is known on one side only,
    // just the address is compared.
    private static bool HaveExclusiveVisibility(VerifyHmiLayoutRow a, VerifyHmiLayoutRow b, Dictionary<int, VerifyHmiPurposeRow> visibility)
    {
        var hasA = visibility.TryGetValue(a.Id, out var rowA);
        var hasB = visibility.TryGetValue(b.Id, out var rowB);
        var addressA = hasA ? rowA!.Address : a.VisibleOpAddr;
        var addressB = hasB ? rowB!.Address : b.VisibleOpAddr;
        if (addressA < 0 || addressB < 0)
        {
            return false;
        }

        return hasA && hasB
            ? rowA!.Type != rowB!.Type || addressA != addressB
            : addressA != addressB;
    }

    // [INTENT AND RATIONALE]
    // The mirror columns of an element (TouchOprndAddr, VisibleOpAddr) must point to the same operand as the HMI_Operands rows
    // with purpose 2 (touch) and 5 (visibility); a mismatch makes VisiLogic behave differently from what the editor shows.
    private static void CheckHmiMirrors(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        if (!snapshot.Scope.HmiLayout || !snapshot.Scope.HmiMirror || snapshot.HmiLayout.Count == 0)
        {
            return;
        }

        var touch = new Dictionary<int, int>();
        var visibility = new Dictionary<int, int>();
        foreach (var row in snapshot.HmiPurposes)
        {
            if (row.Purpose == PurposeTouch)
            {
                touch.TryAdd(row.ElementId, row.Address);
            }
            else if (row.Purpose == PurposeVisibility)
            {
                visibility.TryAdd(row.ElementId, row.Address);
            }
        }

        var touchMismatch = new List<int>();
        var visibleMismatch = new List<int>();
        foreach (var element in snapshot.HmiLayout.OrderBy(e => e.Id))
        {
            // [ERROR HANDLING AND EDGE CASES]
            // -2 means a keypad entry field: it is valid both with and without a purpose 2 row (the same rule as in the HMI edit planner).
            var touchOk = element.TouchOprndAddr == TouchKeypadEntry
                || (touch.TryGetValue(element.Id, out var touchAddress)
                    ? element.TouchOprndAddr == touchAddress
                    : element.TouchOprndAddr == -1);
            if (!touchOk)
            {
                touchMismatch.Add(element.Id);
            }

            var visibleOk = visibility.TryGetValue(element.Id, out var visibleAddress)
                ? element.VisibleOpAddr == visibleAddress
                : element.VisibleOpAddr == -1;
            if (!visibleOk)
            {
                visibleMismatch.Add(element.Id);
            }
        }

        Report(report, ProjectIssueCodes.VerifyHmiMirrorMismatch, CoreText.Verification_HmiTouchMirror, touchMismatch);
        Report(report, ProjectIssueCodes.VerifyHmiMirrorMismatch, CoreText.Verification_HmiVisibilityMirror, visibleMismatch);
    }

    // [WARNINGS AND CONSEQUENCES]
    // Two elements of the same screen with the same MB bit in the touch column are a touch operand conflict:
    // VisiLogic (Build All) rejects the project with a message about the same touch operand address.
    private static void CheckHmiDuplicateTouch(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        if (!snapshot.Scope.HmiLayout || !snapshot.Scope.HmiMirror || snapshot.HmiLayout.Count == 0)
        {
            return;
        }

        var listed = 0;
        foreach (var group in snapshot.HmiLayout
                     .Where(e => e.TouchOprndAddr >= 0)
                     .GroupBy(e => (e.DisplayId, Address: e.TouchOprndAddr))
                     .Where(g => g.Count() > 1)
                     .OrderBy(g => g.Key.DisplayId)
                     .ThenBy(g => g.Key.Address))
        {
            if (++listed > MaxListedDisplays)
            {
                continue;
            }

            var ids = group.Select(e => e.Id).Order().ToList();
            var sample = string.Join(", ", ids.Take(MaxListedIds).Select(Inv));
            var suffix = ids.Count > MaxListedIds ? Msg.Format(CoreText.Verification_MoreSuffix, ids.Count - MaxListedIds) : string.Empty;
            report.Error(
                ProjectIssueCodes.VerifyHmiDuplicateTouch,
                Msg.Format(CoreText.Verification_HmiDuplicateTouch, group.Key.DisplayId, group.Key.Address, ids.Count, sample, suffix));
        }

        if (listed > MaxListedDisplays)
        {
            report.Error(
                ProjectIssueCodes.VerifyHmiDuplicateTouch,
                Msg.Format(CoreText.Verification_HmiMoreDuplicateTouch, MaxListedDisplays, listed));
        }
    }

    // [PERFORMANCE]
    // One query for the layout of all elements (with schema-dependent columns) instead of a query per element;
    // the column names come from constant lists, not from input data.
    private static List<VerifyHmiLayoutRow> ReadHmiLayout(OleDbConnection connection, ProjectSchemaProfile profile)
    {
        if (!LayoutRequiredColumns.All(c => profile.HasColumn("HMI_Elements", c)))
        {
            return [];
        }

        var columns = new List<string>(LayoutRequiredColumns);
        columns.AddRange(LayoutOptionalColumns.Where(c => profile.HasColumn("HMI_Elements", c)));
        var sql = "SELECT " + string.Join(", ", columns.Select(c => "[" + c + "]")) + " FROM HMI_Elements";

        int IntAt(OleDbDataReader r, string name, int fallback)
        {
            var index = columns.IndexOf(name);
            return index < 0 || r.IsDBNull(index) ? fallback : ProjectDb.ToInt(r[index]);
        }

        return ProjectDb.Query(
            connection,
            sql,
            r =>
            {
                var binaryIndex = columns.IndexOf("Binary");
                var textIndex = columns.IndexOf("Text");
                return new VerifyHmiLayoutRow(
                    IntAt(r, "ID", 0),
                    IntAt(r, "DisplayID", 0),
                    IntAt(r, "Type", 0),
                    IntAt(r, "VarType", 0),
                    IntAt(r, "Xs", 0),
                    IntAt(r, "Ys", 0),
                    IntAt(r, "Dx", 0),
                    IntAt(r, "Dy", 0),
                    IntAt(r, "Flat3D", 0),
                    IntAt(r, "FontNumber", 0),
                    IntAt(r, "TouchOprndAddr", -1),
                    IntAt(r, "VisibleOpAddr", -1),
                    binaryIndex >= 0 && r[binaryIndex] as byte[] is { } binary ? binary : null,
                    textIndex >= 0 && !r.IsDBNull(textIndex) ? ProjectDb.ToText(r[textIndex]) : null);
            });
    }

    private static List<VerifyHmiPurposeRow> ReadHmiPurposes(OleDbConnection connection, ProjectSchemaProfile profile)
    {
        if (!profile.HasColumn("HMI_Operands", "ElementID") || !profile.HasColumn("HMI_Operands", "OprndPurpose"))
        {
            return [];
        }

        return ProjectDb.Query(
            connection,
            "SELECT ElementID, OprndPurpose, OprndType, OprndAddr FROM HMI_Operands",
            r => new VerifyHmiPurposeRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToInt(r[2]), ProjectDb.ToInt(r[3])));
    }

    private static List<VerifyFontRow> ReadFonts(OleDbConnection connection, ProjectSchemaProfile profile)
    {
        if (profile.HasColumn("tblFonts", "FontCRC") && profile.HasColumn("tblFonts", "FontHeader"))
        {
            return ProjectDb.Query(
                connection,
                "SELECT FontCRC, FontHeader FROM tblFonts",
                r => new VerifyFontRow(ProjectDb.ToInt(r[0]), r[1] as byte[]));
        }

        if (profile.HasColumn("Fonts", "Id") && profile.HasColumn("Fonts", "FontBitmaps"))
        {
            return ProjectDb.Query(
                connection,
                "SELECT Id, FontBitmaps FROM Fonts",
                r => new VerifyFontRow(ProjectDb.ToInt(r[0]), r[1] as byte[], IsLegacy: true));
        }

        return [];
    }
}
