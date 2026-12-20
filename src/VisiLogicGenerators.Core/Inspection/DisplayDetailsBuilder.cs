using System.Globalization;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Core.Inspection;

/// <summary>
/// Budowa szczegółów elementów jednego ekranu (<c>inspect --section displays --display</c>) z migawki bazy, bez OleDb.
/// </summary>
/// <remarks>
/// [ARCHITEKTURA I ADR]
/// Pola kolumn, których schemat nie ma, są null i znikają z JSON. Pola z property bag (txt_1, txt_2, drawingtext_txt, format, postfix, fontnumber)
/// czytane są przez <see cref="HmiPropertyBag.Parse"/>; uszkodzony bag daje INS005 i element bez tych pól, a nie błąd całego polecenia.
/// [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
/// Kolumny lustrzane (VarOprnd*, TouchOprndAddr, VisibleOpAddr) i wiersze <c>HMI_Operands</c> (cele 1, 2, 5) powinny wskazywać to samo;
/// rozbieżność jest tylko informacją INS006, bo to znak ręcznej edycji bazy, a nie błąd generatora.
/// </remarks>
internal static class DisplayDetailsBuilder
{
    private const int PurposeVariable = 1;
    private const int PurposeTouch = 2;
    private const int PurposeVisibility = 5;

    public static List<DisplayElementInfo> Build(InspectionSnapshot snapshot, int displayId, List<ToolIssue> issues)
    {
        var operandsByElement = snapshot.HmiOperands.ToLookup(o => o.ElementId);
        return snapshot.HmiElements
            .Where(e => e.DisplayId == displayId)
            .OrderBy(e => e.OrderIndex ?? 0)
            .ThenBy(e => e.Id)
            .Select(e => BuildElement(e, displayId, operandsByElement[e.Id].ToList(), issues))
            .ToList();
    }

    private static DisplayElementInfo BuildElement(HmiElementRow row, int displayId, List<HmiOperandRow> operands, List<ToolIssue> issues)
    {
        var type = row.Type ?? 0;
        var bag = ReadBag(row, displayId, issues);
        CompareMirrors(row, displayId, operands, issues);

        return new DisplayElementInfo(row.Id, type, HmiElementTypeNames.TypeName(type))
        {
            Guid = row.Guid,
            VarType = row.VarType,
            VarTypeName = row.VarType is { } varType ? HmiElementTypeNames.VarTypeName(varType) : null,
            X = row.Xs,
            Y = row.Ys,
            W = row.Dx,
            H = row.Dy,
            OrderIndex = row.OrderIndex,
            Flat3D = row.Flat3D,
            FontNumber = row.FontNumber,
            ColorFore = row.ColorFore,
            ColorBack = row.ColorBack,
            ColorForeTouch = row.ColorForeTouch,
            ColorBackTouch = row.ColorBackTouch,
            Text = InspectionBuilder.CleanText(row.Text),
            Txt1 = bag.GetValueOrDefault("txt_1"),
            Txt2 = bag.GetValueOrDefault("txt_2"),
            DrawingText = bag.GetValueOrDefault("drawingtext_txt"),
            Format = bag.GetValueOrDefault("format"),
            Postfix = bag.GetValueOrDefault("postfix"),
            BagFontNumber = bag.TryGetValue("fontnumber", out var font) && int.TryParse(font, NumberStyles.Integer, CultureInfo.InvariantCulture, out var fontNumber)
                ? fontNumber
                : null,
            Variable = ColumnOperand(row.VarOprndType, row.VarOprndAddr),
            Touch = ColumnOperand(row.TouchOprndAddr is null ? null : OperandTypeCodes.Mb, row.TouchOprndAddr),
            Visible = ColumnOperand(row.VisibleOpAddr is null ? null : OperandTypeCodes.Mb, row.VisibleOpAddr),
            Keypad = row.VarKeyPadEntry is { } keypad ? keypad != 0 : null,
            Operands = operands.Count == 0
                ? null
                : operands
                    .OrderBy(o => o.Purpose)
                    .ThenBy(o => o.TypeCode)
                    .ThenBy(o => o.Address)
                    .Select(o => new DisplayElementOperandInfo(HmiElementTypeNames.PurposeName(o.Purpose), OperandFormat.Format(o.TypeCode, o.Address)))
                    .ToList(),
        };
    }

    private static string? ColumnOperand(int? type, int? address) =>
        type is { } t && address is { } a && !OperandFormat.IsNone(t, a) ? OperandFormat.Format(t, a) : null;

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Bag jest opcjonalny: elementy statyczne mogą go nie mieć. Błąd struktury to ostrzeżenie INS005 dla elementu.
    private static Dictionary<string, string> ReadBag(HmiElementRow row, int displayId, List<ToolIssue> issues)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (row.Binary is not { Length: > 0 } binary)
        {
            return result;
        }

        IReadOnlyList<HmiPropertyBag.BagEntry> entries;
        try
        {
            entries = HmiPropertyBag.Parse(binary);
        }
        catch (InvalidDataException ex)
        {
            issues.Add(new ToolIssue(
                ToolIssueSeverity.Warning,
                InspectionIssueCodes.CorruptPropertyBag,
                $"Uszkodzony property bag elementu {row.Id.ToString(CultureInfo.InvariantCulture)} ekranu {displayId.ToString(CultureInfo.InvariantCulture)}: {ex.Message}"));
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

    private static void CompareMirrors(HmiElementRow row, int displayId, List<HmiOperandRow> operands, List<ToolIssue> issues)
    {
        var differences = new List<string>();
        if (row.VarOprndType is { } varType && row.VarOprndAddr is { } varAddress)
        {
            Compare("zmienna", Normalize(varType, varAddress), Operand(operands, PurposeVariable), differences);
        }

        if (row.TouchOprndAddr is { } touch)
        {
            Compare("dotyk", Normalize(OperandTypeCodes.Mb, touch), Operand(operands, PurposeTouch), differences);
        }

        if (row.VisibleOpAddr is { } visible)
        {
            Compare("widoczność", Normalize(OperandTypeCodes.Mb, visible), Operand(operands, PurposeVisibility), differences);
        }

        if (differences.Count == 0)
        {
            return;
        }

        issues.Add(new ToolIssue(
            ToolIssueSeverity.Info,
            InspectionIssueCodes.MirrorColumnMismatch,
            $"Element {row.Id.ToString(CultureInfo.InvariantCulture)} ekranu {displayId.ToString(CultureInfo.InvariantCulture)}: kolumny i HMI_Operands różnią się ({string.Join("; ", differences)})."));
    }

    private static (int Type, int Address)? Normalize(int type, int address) =>
        OperandFormat.IsNone(type, address) ? null : (type, address);

    private static (int Type, int Address)? Operand(List<HmiOperandRow> operands, int purpose)
    {
        var row = operands.FirstOrDefault(o => o.Purpose == purpose);
        return row is null ? null : Normalize(row.TypeCode, row.Address);
    }

    private static void Compare(string name, (int Type, int Address)? column, (int Type, int Address)? operand, List<string> differences)
    {
        if (column == operand)
        {
            return;
        }

        var left = column is { } c ? OperandFormat.Format(c.Type, c.Address) : "brak";
        var right = operand is { } o ? OperandFormat.Format(o.Type, o.Address) : "brak";
        differences.Add($"{name}: kolumna {left}, HMI_Operands {right}");
    }
}
