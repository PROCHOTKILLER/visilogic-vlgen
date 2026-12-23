using System.Globalization;
using VisiLogicGenerators.Core.Inspection;

namespace VisiLogicGenerators.Core.Diff;

public static partial class ProjectDiffBuilder
{
    // ---------------------------------------------------------------- screens

    // An element together with the screen it belongs to (DisplayElementInfo does not carry the screen number).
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
        var left = ElementValues(before.Screen, before.Element);
        var right = ElementValues(after.Screen, after.Element);
        var fields = new List<DiffFieldChange>();
        for (var i = 0; i < left.Length; i++)
        {
            Compare(fields, left[i].Field, left[i].Value, right[i].Value);
        }

        return fields;
    }

    /// <summary>The compared fields of an element, always in the same order; shared by the comparison and <c>textconv</c>.</summary>
    internal static (string Field, string? Value)[] ElementValues(int screen, DisplayElementInfo element) =>
    [
        ("type", Text(element.Type)),
        ("varType", Text(element.VarType)),
        ("screen", Text(screen)),
        ("x", Text(element.X)),
        ("y", Text(element.Y)),
        ("w", Text(element.W)),
        ("h", Text(element.H)),
        ("orderIndex", Text(element.OrderIndex)),
        ("flat3D", Text(element.Flat3D)),
        ("fontNumber", Text(element.FontNumber)),
        ("colorFore", Text(element.ColorFore)),
        ("colorBack", Text(element.ColorBack)),
        ("colorForeTouch", Text(element.ColorForeTouch)),
        ("colorBackTouch", Text(element.ColorBackTouch)),
        ("text", element.Text),
        ("txt1", element.Txt1),
        ("txt2", element.Txt2),
        ("drawingText", element.DrawingText),
        ("format", element.Format),
        ("postfix", element.Postfix),
        ("bagFontNumber", Text(element.BagFontNumber)),
        ("variable", element.Variable),
        ("touch", element.Touch),
        ("visible", element.Visible),
        ("keypad", Text(element.Keypad)),
        ("operands", OperandsText(element)),
    ];

    // Element operands as one ordinally sorted text (the order of HMI_Operands rows is not significant).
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

    // ---------------------------------------------------------------- hardware

    internal sealed record KeyedElement(string Key, HardwareElementInfo Element);

    internal sealed record KeyedAssignment(string Key, HardwareMemoryLinkedInfo Linked);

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

    // [ERROR HANDLING AND EDGE CASES]
    // The element key is type/rail/position; elements with the same key (e.g. several remote adapters) get the suffix #2, #3
    // in report order, so the comparison stays deterministic.
    internal static Dictionary<string, KeyedElement> KeyElements(HardwareInfo? hardware)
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

    internal static Dictionary<string, KeyedAssignment> KeyAssignments(Dictionary<string, KeyedElement> elements)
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

    internal static string? BindingsText(HardwareMemoryLinkedInfo linked) =>
        linked.Operands.Count == 0
            ? null
            : string.Join(", ", linked.Operands.Select(o => string.Create(CultureInfo.InvariantCulture, $"{o.Type} {o.Address}")));

    internal static string? RangesText(IReadOnlyList<HardwareAddressRange>? ranges) =>
        ranges is not { Count: > 0 }
            ? null
            : string.Join(
                ',',
                ranges.Select(r => r.From == r.To
                    ? r.From.ToString(CultureInfo.InvariantCulture)
                    : string.Create(CultureInfo.InvariantCulture, $"{r.From}-{r.To}")));
}
