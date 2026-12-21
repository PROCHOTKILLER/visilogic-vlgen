using System.Globalization;
using VisiLogicGenerators.Core.Inspection;

namespace VisiLogicGenerators.Core.Diff;

public static partial class ProjectDiffBuilder
{
    // ---------------------------------------------------------------- ekrany

    // Element razem z ekranem, do którego należy (DisplayElementInfo nie niesie numeru ekranu).
    private sealed record ScreenElement(int Screen, DisplayElementInfo Element);

    private static DiffDisplays BuildDisplays(InspectionReport before, InspectionReport after)
    {
        var leftPages = IndexPages(before);
        var rightPages = IndexPages(after);

        var added = rightPages
            .Where(p => !leftPages.ContainsKey(p.Key))
            .Select(p => new DiffDisplayRef(p.Key, p.Value.Name))
            .ToList();
        var removed = leftPages
            .Where(p => !rightPages.ContainsKey(p.Key))
            .Select(p => new DiffDisplayRef(p.Key, p.Value.Name))
            .ToList();
        var renamed = new List<DiffDisplayRename>();
        foreach (var (id, current) in rightPages)
        {
            if (leftPages.TryGetValue(id, out var previous) && !string.Equals(previous.Name, current.Name, StringComparison.Ordinal))
            {
                renamed.Add(new DiffDisplayRename(id, previous.Name, current.Name));
            }
        }

        var left = IndexElements(before);
        var right = IndexElements(after);
        var elementsAdded = right
            .Where(p => !left.ContainsKey(p.Key))
            .Select(p => ToElementRef(p.Value))
            .ToList();
        var elementsRemoved = left
            .Where(p => !right.ContainsKey(p.Key))
            .Select(p => ToElementRef(p.Value))
            .ToList();
        var elementsChanged = new List<DiffElementChange>();
        foreach (var (id, current) in right)
        {
            if (!left.TryGetValue(id, out var previous))
            {
                continue;
            }

            var fields = ElementFields(previous, current);
            if (fields.Count > 0)
            {
                elementsChanged.Add(new DiffElementChange(id, current.Screen, fields));
            }
        }

        return new DiffDisplays(added, removed, renamed, elementsAdded, elementsRemoved, elementsChanged);
    }

    private static Dictionary<int, DisplayInfo> IndexPages(InspectionReport report)
    {
        var map = new Dictionary<int, DisplayInfo>();
        foreach (var page in report.Displays ?? [])
        {
            map.TryAdd(page.Id, page);
        }

        return map;
    }

    private static Dictionary<int, ScreenElement> IndexElements(InspectionReport report)
    {
        var map = new Dictionary<int, ScreenElement>();
        foreach (var page in report.Displays ?? [])
        {
            foreach (var element in page.Details ?? [])
            {
                map.TryAdd(element.Id, new ScreenElement(page.Id, element));
            }
        }

        return map;
    }

    private static DiffElementRef ToElementRef(ScreenElement item) =>
        new(item.Element.Id, item.Screen, item.Element.Type, item.Element.TypeName, item.Element.Txt1 ?? item.Element.Text);

    private static List<DiffFieldChange> ElementFields(ScreenElement before, ScreenElement after)
    {
        var a = before.Element;
        var b = after.Element;
        var fields = new List<DiffFieldChange>();
        Compare(fields, "type", Text(a.Type), Text(b.Type));
        Compare(fields, "varType", Text(a.VarType), Text(b.VarType));
        Compare(fields, "screen", Text(before.Screen), Text(after.Screen));
        Compare(fields, "x", Text(a.X), Text(b.X));
        Compare(fields, "y", Text(a.Y), Text(b.Y));
        Compare(fields, "w", Text(a.W), Text(b.W));
        Compare(fields, "h", Text(a.H), Text(b.H));
        Compare(fields, "orderIndex", Text(a.OrderIndex), Text(b.OrderIndex));
        Compare(fields, "flat3D", Text(a.Flat3D), Text(b.Flat3D));
        Compare(fields, "fontNumber", Text(a.FontNumber), Text(b.FontNumber));
        Compare(fields, "colorFore", Text(a.ColorFore), Text(b.ColorFore));
        Compare(fields, "colorBack", Text(a.ColorBack), Text(b.ColorBack));
        Compare(fields, "colorForeTouch", Text(a.ColorForeTouch), Text(b.ColorForeTouch));
        Compare(fields, "colorBackTouch", Text(a.ColorBackTouch), Text(b.ColorBackTouch));
        Compare(fields, "text", a.Text, b.Text);
        Compare(fields, "txt1", a.Txt1, b.Txt1);
        Compare(fields, "txt2", a.Txt2, b.Txt2);
        Compare(fields, "drawingText", a.DrawingText, b.DrawingText);
        Compare(fields, "format", a.Format, b.Format);
        Compare(fields, "postfix", a.Postfix, b.Postfix);
        Compare(fields, "bagFontNumber", Text(a.BagFontNumber), Text(b.BagFontNumber));
        Compare(fields, "variable", a.Variable, b.Variable);
        Compare(fields, "touch", a.Touch, b.Touch);
        Compare(fields, "visible", a.Visible, b.Visible);
        Compare(fields, "keypad", Text(a.Keypad), Text(b.Keypad));
        Compare(fields, "operands", OperandsText(a), OperandsText(b));
        return fields;
    }

    // Operandy elementu jako jeden tekst posortowany porządkowo (kolejność wierszy HMI_Operands nie jest znacząca).
    private static string? OperandsText(DisplayElementInfo element)
    {
        if (element.Operands is not { Count: > 0 } operands)
        {
            return null;
        }

        var parts = operands.Select(o => o.Purpose + "=" + o.Operand).ToList();
        parts.Sort(StringComparer.Ordinal);
        return string.Join("; ", parts);
    }

    // ---------------------------------------------------------------- sprzęt

    private sealed record KeyedElement(string Key, HardwareElementInfo Element);

    private sealed record KeyedAssignment(string Key, HardwareMemoryLinkedInfo Linked);

    private static DiffHardware BuildHardware(InspectionReport before, InspectionReport after)
    {
        var left = KeyElements(before.Hardware);
        var right = KeyElements(after.Hardware);

        DiffFieldChange? plcModel = null;
        if (!string.Equals(before.Hardware?.PlcModel, after.Hardware?.PlcModel, StringComparison.Ordinal))
        {
            plcModel = new DiffFieldChange("plcModel", before.Hardware?.PlcModel, after.Hardware?.PlcModel);
        }

        var added = right
            .Where(p => !left.ContainsKey(p.Key))
            .Select(p => new DiffHardwareElementRef(p.Key, p.Value.Element.Model))
            .ToList();
        var removed = left
            .Where(p => !right.ContainsKey(p.Key))
            .Select(p => new DiffHardwareElementRef(p.Key, p.Value.Element.Model))
            .ToList();
        var changed = new List<DiffHardwareElementChange>();
        foreach (var (key, current) in right)
        {
            if (!left.TryGetValue(key, out var previous))
            {
                continue;
            }

            var a = previous.Element;
            var b = current.Element;
            var fields = new List<DiffFieldChange>();
            Compare(fields, "model", a.Model, b.Model);
            Compare(fields, "inputsPnp", a.InputsPnp, b.InputsPnp);
            Compare(fields, "outputsPnp", a.OutputsPnp, b.OutputsPnp);
            Compare(fields, "inputs", RangesText(a.Inputs), RangesText(b.Inputs));
            Compare(fields, "outputs", RangesText(a.Outputs), RangesText(b.Outputs));
            if (fields.Count > 0)
            {
                changed.Add(new DiffHardwareElementChange(key, fields));
            }
        }

        var leftAssignments = KeyAssignments(left);
        var rightAssignments = KeyAssignments(right);
        var assignmentsAdded = rightAssignments
            .Where(p => !leftAssignments.ContainsKey(p.Key))
            .Select(p => ToAssignmentRef(p.Value))
            .ToList();
        var assignmentsRemoved = leftAssignments
            .Where(p => !rightAssignments.ContainsKey(p.Key))
            .Select(p => ToAssignmentRef(p.Value))
            .ToList();
        var assignmentsChanged = new List<DiffHardwareAssignmentChange>();
        foreach (var (key, current) in rightAssignments)
        {
            if (!leftAssignments.TryGetValue(key, out var previous))
            {
                continue;
            }

            var a = previous.Linked;
            var b = current.Linked;
            var fields = new List<DiffFieldChange>();
            Compare(fields, "ioType", Text(a.IoType), Text(b.IoType));
            Compare(fields, "mode", a.Mode, b.Mode);
            Compare(fields, "filter", a.Filter, b.Filter);
            Compare(fields, "fast", Text(a.Fast), Text(b.Fast));
            Compare(fields, "operands", BindingsText(a), BindingsText(b));
            if (fields.Count > 0)
            {
                assignmentsChanged.Add(new DiffHardwareAssignmentChange(key, fields));
            }
        }

        return new DiffHardware(plcModel, added, removed, changed, assignmentsAdded, assignmentsRemoved, assignmentsChanged);
    }

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Klucz elementu to typ/szyna/pozycja; elementy o tym samym kluczu (np. kilka adapterów zdalnych) dostają przyrostek #2, #3
    // w kolejności raportu, więc porównanie pozostaje deterministyczne.
    private static Dictionary<string, KeyedElement> KeyElements(HardwareInfo? hardware)
    {
        var map = new Dictionary<string, KeyedElement>(StringComparer.Ordinal);
        foreach (var element in hardware?.Elements ?? [])
        {
            var baseKey = string.Create(CultureInfo.InvariantCulture, $"{element.GeneralType}/{element.Rail}/{element.Position}");
            var key = baseKey;
            for (var n = 2; map.ContainsKey(key); n++)
            {
                key = string.Create(CultureInfo.InvariantCulture, $"{baseKey}#{n}");
            }

            map[key] = new KeyedElement(key, element);
        }

        return map;
    }

    private static Dictionary<string, KeyedAssignment> KeyAssignments(Dictionary<string, KeyedElement> elements)
    {
        var map = new Dictionary<string, KeyedAssignment>(StringComparer.Ordinal);
        foreach (var (elementKey, item) in elements)
        {
            foreach (var linked in item.Element.MemoryLinked ?? [])
            {
                var baseKey = string.Create(
                    CultureInfo.InvariantCulture,
                    $"{elementKey}:{linked.Kind}#{linked.IoGeneralIndex}");
                var key = baseKey;
                for (var n = 2; map.ContainsKey(key); n++)
                {
                    key = string.Create(CultureInfo.InvariantCulture, $"{baseKey}~{n}");
                }

                map[key] = new KeyedAssignment(key, linked);
            }
        }

        return map;
    }

    private static DiffHardwareAssignmentRef ToAssignmentRef(KeyedAssignment item) =>
        new(item.Key, item.Linked.Mode, BindingsText(item.Linked) ?? string.Empty);

    private static string? BindingsText(HardwareMemoryLinkedInfo linked) =>
        linked.Operands.Count == 0
            ? null
            : string.Join(", ", linked.Operands.Select(o => string.Create(CultureInfo.InvariantCulture, $"{o.Type} {o.Address}")));

    private static string? RangesText(IReadOnlyList<HardwareAddressRange>? ranges) =>
        ranges is not { Count: > 0 }
            ? null
            : string.Join(
                ',',
                ranges.Select(r => r.From == r.To
                    ? r.From.ToString(CultureInfo.InvariantCulture)
                    : string.Create(CultureInfo.InvariantCulture, $"{r.From}-{r.To}")));
}
