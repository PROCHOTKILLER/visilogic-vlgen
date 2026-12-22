using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Serialization;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Expected state of an HMI element or screen, checked before an edit operation.</summary>
[Description("Expected state of the element (or of the screen for rename-display) in the project, checked before the operation. At least one field is required; the values come from the command inspect --section displays --display. A mismatch aborts the whole plan with code PRJ072, also with --dry-run, and no file is created.")]
public sealed class HmiExpectDefinition
{
    [Description("Expected element type: a name from inspect (rectangle, line, label, button, variable) or a variable kind (binary-text, numeric, gauge, trend, bargraph, tank).")]
    public string? Type { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Expected screen of the element: Id (number) or screen name.")]
    public string? Display { get; set; }

    [Description("Expected text: for label and button the Text column; for a two-state text the common part without the ':0' and ':1' suffixes (or txt_1); for a numeric variable the format together with the postfix.")]
    public string? Text { get; set; }

    [Description("Expected two texts of a two-state text exactly as in the property bag: [txt_1, txt_2].")]
    public List<string>? Texts { get; set; }

    [Description("Expected operand of the element variable, e.g. 'MB 42' or 'MI 7'.")]
    public string? Operand { get; set; }

    [Description("Expected column x (Xs) of the element.")]
    public int? X { get; set; }

    [Description("Expected line y (Ys) of the element.")]
    public int? Y { get; set; }

    [Description("Expected width (Dx) of the element.")]
    public int? W { get; set; }

    [Description("Expected height (Dy) of the element.")]
    public int? H { get; set; }

    [Description("Expected current screen name (rename-display only).")]
    public string? Name { get; set; }
}

/// <summary>A single operation on an existing HMI screen.</summary>
[Description("Edit operation on an existing HMI screen. Field 'op': relabel (element + text or texts), rebind (element + operand, optionally purpose and name), move (element + x and y), resize (element + w and h), style (element + at least one of font, flat3D, color, background), remove (element), clone (element + x and y, optionally display, alias, touchOperand), rename-display (display + name). 'element' is HMI_Elements.ID (number) or '@alias' of a clone created earlier in this manifest. Operations run one after another on the cumulative state; 'expect' is compared with the project state before the manifest and is required for elements and screens that exist in the project.")]
public sealed class HmiOperationDefinition
{
    [Description("Operation kind: relabel, rebind, move, resize, style, remove, clone or rename-display.")]
    public string? Op { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Target element: HMI_Elements.ID (number) or '@alias' of a clone from this manifest.")]
    public string? Element { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Screen: Id (number) or name (Pages.Description). Required in rename-display; optional in clone (defaults to the source screen).")]
    public string? Display { get; set; }

    [Description("Expected state of the element or screen (required for targets that exist in the project, optional for '@alias').")]
    public HmiExpectDefinition? Expect { get; set; }

    [Description("New text (relabel): for label and button the Text column; for a two-state text the base text saved as '<text>:0' and '<text>:1' (only when the current texts follow this pattern, otherwise use 'texts').")]
    public string? Text { get; set; }

    [Description("Two new texts of a two-state text (relabel): [state 0, state 1], saved exactly.")]
    public List<string>? Texts { get; set; }

    [Description("Target of the operand change (rebind): variable (default; element variable), touch (only an element with an MB touch operand) or visible (visibility; MB).")]
    public string? Purpose { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("New operand (rebind), e.g. 'MB 42' or 'MI 7'. For purpose visible the value 'none' removes the visibility operand.")]
    public string? Operand { get; set; }

    [Description("New name: for rename-display the new screen name (max. 50 characters, unique); for rebind optionally the new Text column of the element.")]
    public string? Name { get; set; }

    [Description("New column x (move, clone), integer >= 0.")]
    public int? X { get; set; }

    [Description("New line y (move, clone), integer >= 0.")]
    public int? Y { get; set; }

    [Description("New width (resize), integer >= 1.")]
    public int? W { get; set; }

    [Description("New height (resize), integer >= 1.")]
    public int? H { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Font (style): a name from the template (Small, Medium, MediumBold, Large, XLarge, ArialSmall, ArialLarge) or a FontCRC number that exists in the template.")]
    public string? Font { get; set; }

    [Description("3D frame style (style): value of the Flat3D column 0..3 (0 flat).")]
    public int? Flat3D { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Text color (style, label and button only): palette color name or index -1..255.")]
    public string? Color { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Background color (style, label and button only): palette color name or index -1..255.")]
    public string? Background { get; set; }

    [Description("Clone alias (clone), unique in the manifest; 'element' can then point to it as '@alias'. Letters, digits, '_' and '-'.")]
    public string? Alias { get; set; }

    [Description("Touch operand of the clone (clone), e.g. 'MB 120'. Required when the source element has a touch operand (otherwise two elements would share the same touch).")]
    public string? TouchOperand { get; set; }
}

/// <summary>Kind of HMI screen edit operation.</summary>
public enum HmiOp
{
    Relabel,
    Rebind,
    Move,
    Resize,
    Style,
    Remove,
    Clone,
    RenameDisplay,
}

/// <summary>Target of an element operand change (<c>HMI_Operands.OprndPurpose</c> 1, 2 or 5).</summary>
public enum HmiRebindPurpose
{
    Variable,
    Touch,
    Visible,
}

/// <summary>HMI operand: type code (<c>OprndType</c>) and address.</summary>
public sealed record HmiOperandValue(int Type, int Address);

/// <summary>Validated expectations for an element or screen; a null field means no check.</summary>
public sealed record ResolvedHmiExpect(
    string? Type,
    string? Display,
    string? Text,
    IReadOnlyList<string>? Texts,
    HmiOperandValue? Operand,
    int? X,
    int? Y,
    int? W,
    int? H,
    string? Name);

/// <summary>Validated HMI screen edit operation; which fields are used depends on <see cref="Op"/>.</summary>
/// <param name="Index">Operation number (from 1) used to locate messages.</param>
/// <param name="ElementId">HMI_Elements.ID of the target (null for an alias or rename-display).</param>
/// <param name="ElementAlias">Clone alias given as the element (without '@').</param>
/// <param name="ClearOperand">rebind visible with the value 'none': removal of the visibility operand.</param>
/// <param name="Alias">clone: alias of the new element.</param>
public sealed record ResolvedHmiOperation(
    int Index,
    HmiOp Op,
    int? ElementId,
    string? ElementAlias,
    string? Display,
    ResolvedHmiExpect? Expect,
    string? Text,
    IReadOnlyList<string>? Texts,
    HmiRebindPurpose Purpose,
    HmiOperandValue? Operand,
    bool ClearOperand,
    string? Name,
    int? X,
    int? Y,
    int? W,
    int? H,
    int? Font,
    int? Flat3D,
    int? Color,
    int? Background,
    string? Alias,
    HmiOperandValue? TouchOperand);

/// <summary>Syntax validation of screen edit operations (<c>displays.operations</c>); the planner evaluates the project state.</summary>
internal static class HmiEditManifestResolver
{
    public const int MaxDisplayNameLength = 50;
    public const int MaxFlat3D = 3;

    private static readonly string[] Operations =
        ["relabel", "rebind", "move", "resize", "style", "remove", "clone", "rename-display"];

    private static readonly HashSet<string> ExpectTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "rectangle", "line", "label", "variable", "button", "binary-text", "numeric", "gauge", "trend", "bargraph", "tank",
    };

    public static List<ResolvedHmiOperation> Resolve(IReadOnlyList<HmiOperationDefinition?>? entries, DefinitionErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var result = new List<ResolvedHmiOperation>();
        if (entries is null)
        {
            return result;
        }

        if (entries.Count == 0)
        {
            errors.Add("displays", ManifestText.OperationsEmptyList);
            return result;
        }

        var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < entries.Count; i++)
        {
            var location = Msg.Format(ManifestText.OperationLocation, "displays", i + 1);
            if (entries[i] is null)
            {
                errors.Add(location, CoreText.Operands_EntryEmpty);
                continue;
            }

            var operation = ResolveOne(entries[i]!, i + 1, location, aliases, errors);
            if (operation is not null)
            {
                result.Add(operation);
            }
        }

        return result;
    }

    private static ResolvedHmiOperation? ResolveOne(HmiOperationDefinition entry, int index, string location, HashSet<string> aliases, DefinitionErrors errors)
    {
        var before = errors.Count;
        var name = entry.Op?.Trim().ToLowerInvariant();
        var op = name switch
        {
            "relabel" => HmiOp.Relabel,
            "rebind" => HmiOp.Rebind,
            "move" => HmiOp.Move,
            "resize" => HmiOp.Resize,
            "style" => HmiOp.Style,
            "remove" => HmiOp.Remove,
            "clone" => HmiOp.Clone,
            "rename-display" => HmiOp.RenameDisplay,
            _ => (HmiOp?)null,
        };
        if (op is null)
        {
            errors.Add(location, Msg.Format(ManifestText.UnknownOperation, entry.Op, string.Join(", ", Operations)));
            return null;
        }

        int? elementId = null;
        string? elementAlias = null;
        if (op != HmiOp.RenameDisplay)
        {
            (elementId, elementAlias) = ReadElement(entry.Element, location, errors);
        }

        var display = string.IsNullOrWhiteSpace(entry.Display) ? null : entry.Display.Trim();
        var expect = ReadExpect(entry.Expect, location, errors);
        var needsExpect = op == HmiOp.RenameDisplay || elementId is not null;
        if (needsExpect && entry.Expect is null)
        {
            errors.Add(location, ManifestText.ExpectRequiredForExisting);
        }

        var purpose = ReadPurpose(entry.Purpose, op.Value, location, errors);
        HmiOperandValue? operand = null;
        var clear = false;
        if (!string.IsNullOrWhiteSpace(entry.Operand))
        {
            if (purpose == HmiRebindPurpose.Visible && string.Equals(entry.Operand.Trim(), "none", StringComparison.OrdinalIgnoreCase))
            {
                clear = true;
            }
            else
            {
                operand = ParseOperand(entry.Operand, "operand", location, errors);
            }
        }

        var touch = string.IsNullOrWhiteSpace(entry.TouchOperand) ? null : ParseOperand(entry.TouchOperand, "touchOperand", location, errors);
        var font = ReadFont(entry.Font, location, errors);
        var color = ReadColor(entry.Color, "color", location, errors);
        var background = ReadColor(entry.Background, "background", location, errors);
        var text = entry.Text;
        var texts = entry.Texts?.ToList();
        var newName = entry.Name?.Trim();

        switch (op.Value)
        {
            case HmiOp.Relabel:
                if ((text is null) == (texts is null))
                {
                    errors.Add(location, ManifestText.RelabelTextOrTexts);
                }

                if (texts is not null && texts.Count != 2)
                {
                    errors.Add(location, ManifestText.TextsTwoStates);
                }

                break;
            case HmiOp.Rebind:
                if (operand is null && !clear)
                {
                    errors.Add(location, ManifestText.RebindOperandRequired);
                }

                break;
            case HmiOp.Move:
                RequireNonNegative(entry.X, "x", location, errors);
                RequireNonNegative(entry.Y, "y", location, errors);
                break;
            case HmiOp.Resize:
                RequirePositive(entry.W, "w", location, errors);
                RequirePositive(entry.H, "h", location, errors);
                break;
            case HmiOp.Style:
                if (font is null && entry.Flat3D is null && color is null && background is null)
                {
                    errors.Add(location, ManifestText.StyleFieldRequired);
                }

                if (entry.Flat3D is { } flat && (flat < 0 || flat > MaxFlat3D))
                {
                    errors.Add(location, Msg.Format(ManifestText.Flat3DRange, MaxFlat3D));
                }

                break;
            case HmiOp.Clone:
                RequireNonNegative(entry.X, "x", location, errors);
                RequireNonNegative(entry.Y, "y", location, errors);
                ReadAlias(entry.Alias, aliases, location, errors);
                break;
            case HmiOp.RenameDisplay:
                if (display is null)
                {
                    errors.Add(location, ManifestText.RenameDisplayNeedsDisplay);
                }

                if (string.IsNullOrEmpty(newName))
                {
                    errors.Add(location, ManifestText.RenameDisplayNeedsName);
                }

                break;
            case HmiOp.Remove:
                break;
        }

        if (errors.Count != before)
        {
            return null;
        }

        return new ResolvedHmiOperation(
            index,
            op.Value,
            elementId,
            elementAlias,
            display,
            expect,
            text,
            texts,
            purpose,
            operand,
            clear,
            newName,
            entry.X,
            entry.Y,
            entry.W,
            entry.H,
            font,
            entry.Flat3D,
            color,
            background,
            op == HmiOp.Clone && !string.IsNullOrWhiteSpace(entry.Alias) ? entry.Alias.Trim() : null,
            touch);
    }

    private static (int? Id, string? Alias) ReadElement(string? value, string location, DefinitionErrors errors)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            errors.Add(location, ManifestText.ElementMissing);
            return (null, null);
        }

        if (text[0] == '@')
        {
            var alias = text[1..];
            if (!IsAlias(alias))
            {
                errors.Add(location, Msg.Format(ManifestText.AliasInvalid, text));
                return (null, null);
            }

            return (null, alias);
        }

        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id >= 1)
        {
            return (id, null);
        }

        errors.Add(location, Msg.Format(ManifestText.ElementReferenceInvalid, text));
        return (null, null);
    }

    private static bool IsAlias(string alias) =>
        alias.Length > 0 && alias.Length <= 32 && alias.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    private static void ReadAlias(string? alias, HashSet<string> aliases, string location, DefinitionErrors errors)
    {
        if (string.IsNullOrWhiteSpace(alias))
        {
            return;
        }

        var trimmed = alias.Trim();
        if (!IsAlias(trimmed))
        {
            errors.Add(location, Msg.Format(ManifestText.AliasInvalidWithLength, trimmed));
        }
        else if (!aliases.Add(trimmed))
        {
            errors.Add(location, Msg.Format(ManifestText.AliasRepeated, trimmed));
        }
    }

    private static ResolvedHmiExpect? ReadExpect(HmiExpectDefinition? expect, string location, DefinitionErrors errors)
    {
        if (expect is null)
        {
            return null;
        }

        var type = expect.Type?.Trim().ToLowerInvariant();
        if (type is not null && !ExpectTypes.Contains(type))
        {
            errors.Add(location, Msg.Format(ManifestText.ExpectTypeUnknown, expect.Type, string.Join(", ", ExpectTypes.Order(StringComparer.Ordinal))));
        }

        if (expect.Texts is not null && expect.Texts.Count != 2)
        {
            errors.Add(location, ManifestText.ExpectTextsTwo);
        }

        var operand = string.IsNullOrWhiteSpace(expect.Operand) ? null : ParseOperand(expect.Operand, "expect.operand", location, errors);
        var display = string.IsNullOrWhiteSpace(expect.Display) ? null : expect.Display.Trim();
        var result = new ResolvedHmiExpect(type, display, expect.Text, expect.Texts?.ToList(), operand, expect.X, expect.Y, expect.W, expect.H, expect.Name);
        if (type is null && display is null && expect.Text is null && expect.Texts is null && operand is null
            && expect.X is null && expect.Y is null && expect.W is null && expect.H is null && expect.Name is null)
        {
            errors.Add(location, ManifestText.ExpectEmpty);
        }

        return result;
    }

    private static HmiRebindPurpose ReadPurpose(string? purpose, HmiOp op, string location, DefinitionErrors errors)
    {
        if (string.IsNullOrWhiteSpace(purpose))
        {
            return HmiRebindPurpose.Variable;
        }

        if (op != HmiOp.Rebind)
        {
            errors.Add(location, ManifestText.PurposeOnlyRebind);
            return HmiRebindPurpose.Variable;
        }

        switch (purpose.Trim().ToLowerInvariant())
        {
            case "variable":
                return HmiRebindPurpose.Variable;
            case "touch":
                return HmiRebindPurpose.Touch;
            case "visible":
                return HmiRebindPurpose.Visible;
            default:
                errors.Add(location, Msg.Format(ManifestText.PurposeUnknown, purpose));
                return HmiRebindPurpose.Variable;
        }
    }

    private static HmiOperandValue? ParseOperand(string text, string field, string location, DefinitionErrors errors)
    {
        var parts = text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2
            || !HmiCodes.TryGetOperandType(parts[0], out var type)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var address)
            || address > HmiCodes.MaxOperandAddress)
        {
            errors.Add(location, Msg.Format(ManifestText.HmiOperandInvalid, field, text, string.Join(", ", HmiCodes.OperandTypeNames), HmiCodes.MaxOperandAddress));
            return null;
        }

        return new HmiOperandValue(type, address);
    }

    private static int? ReadFont(string? font, string location, DefinitionErrors errors)
    {
        if (string.IsNullOrWhiteSpace(font))
        {
            return null;
        }

        if (HmiFonts.TryParse(font, out var number))
        {
            return number;
        }

        errors.Add(location, Msg.Format(ManifestText.FontUnknown, font, string.Join(", ", HmiFonts.KnownNames)));
        return null;
    }

    private static int? ReadColor(string? color, string field, string location, DefinitionErrors errors)
    {
        if (string.IsNullOrWhiteSpace(color))
        {
            return null;
        }

        if (HmiColors.TryParse(color, out var index))
        {
            return index;
        }

        errors.Add(location, Msg.Format(ManifestText.ColorUnknown, field, color, string.Join(", ", HmiColors.KnownNames)));
        return null;
    }

    private static void RequireNonNegative(int? value, string field, string location, DefinitionErrors errors)
    {
        if (value is null or < 0)
        {
            errors.Add(location, Msg.Format(ManifestText.FieldRequiredNonNegative, field));
        }
    }

    private static void RequirePositive(int? value, string field, string location, DefinitionErrors errors)
    {
        if (value is null or < 1)
        {
            errors.Add(location, Msg.Format(ManifestText.FieldRequiredPositive, field));
        }
    }
}
