using System.Globalization;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <summary>Resolves a screen definition against a monochrome panel (Compact and legacy projects).</summary>
/// <remarks>
/// [ARCHITECTURE AND ADR]
/// The color panel path stays in <see cref="HmiDisplayDefinition.Resolve"/>; monochrome panels have other element types,
/// no colors and fonts from the project, so they are resolved separately and share the number format, operand parsing
/// and the validation of <see cref="HmiPlanner"/>.
/// </remarks>
public static class HmiPanelResolver
{
    private static readonly string[] NumericTypes = ["MI", "SI", "ML", "SL", "MDW"];
    private static readonly string[] BinaryTypes = ["MB", "SB", "I", "O", "T"];
    private static readonly string[] ButtonTypes = ["MB"];
    private static readonly string[] JumpTypes = ["MB", "SB"];

    /// <summary>Screen specifications for the panel; throws <see cref="DefinitionException"/> with all errors.</summary>
    public static IReadOnlyList<HmiDisplaySpec> Resolve(HmiDisplayDefinition definition, HmiPanel panel, string source)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(panel);
        ArgumentNullException.ThrowIfNull(source);

        var errors = new DefinitionErrors();
        var specs = new List<HmiDisplaySpec>();
        var screen = panel.Screen;
        if (definition.HasScreen)
        {
            if (HmiScreen.TryParseMono(definition.Screen, out var parsed))
            {
                screen = parsed;
            }
            else
            {
                errors.Add("screen", Msg.Format(CoreText.HmiDisplays_UnknownResolution, definition.Screen, HmiScreen.KnownMonoText));
            }
        }

        if (definition.Displays is null || definition.Displays.Count == 0)
        {
            errors.Add("displays", CoreText.HmiDisplays_NoScreensInFile);
        }
        else
        {
            for (var d = 0; d < definition.Displays.Count; d++)
            {
                specs.Add(ResolveScreen(definition.Displays[d], panel, Msg.Format(CoreText.HmiDisplays_ScreenPlace, d + 1), errors));
            }

            HmiPlanner.Validate(specs, errors, screen, panel);
        }

        errors.ThrowIfAny(source);
        return specs;
    }

    private static HmiDisplaySpec ResolveScreen(HmiScreenDefinition? screen, HmiPanel panel, string place, DefinitionErrors errors)
    {
        if (screen is null)
        {
            errors.Add(place, CoreText.HmiDisplays_EmptyScreen);
            return new HmiDisplaySpec(string.Empty, false, [], []);
        }

        var elements = new List<HmiElementSpec>();
        for (var e = 0; e < (screen.Elements?.Count ?? 0); e++)
        {
            var element = ResolveElement(screen.Elements![e], panel, Msg.Format(CoreText.HmiDisplays_ElementPlace, place, e + 1), errors);
            if (element is not null)
            {
                elements.Add(element);
            }
        }

        var jumps = new List<HmiJumpSpec>();
        for (var j = 0; j < (screen.Jumps?.Count ?? 0); j++)
        {
            var jump = screen.Jumps![j];
            var jumpPlace = Msg.Format(CoreText.HmiDisplays_JumpPlace, place, j + 1);
            if (jump?.Touch is null || jump.Target is null)
            {
                errors.Add(jumpPlace, CoreText.HmiDisplays_JumpFieldsRequired);
                continue;
            }

            var typeName = string.IsNullOrWhiteSpace(jump.OperandType) ? "MB" : jump.OperandType.Trim();
            if (!JumpTypes.Contains(typeName, StringComparer.OrdinalIgnoreCase)
                || !HmiCodes.TryGetOperandType(typeName, out var operandType))
            {
                errors.Add(jumpPlace, Msg.Format(CoreText.HmiDisplays_MonoJumpOperandType, typeName));
                continue;
            }

            jumps.Add(new HmiJumpSpec(jump.Touch.Value, jump.Target.Value, operandType));
        }

        return new HmiDisplaySpec(screen.Name?.Trim() ?? string.Empty, screen.Startup, elements, jumps);
    }

    private static HmiElementSpec? ResolveElement(HmiElementDefinition? definition, HmiPanel panel, string place, DefinitionErrors errors)
    {
        if (definition is null)
        {
            errors.Add(place, CoreText.HmiDisplays_EmptyElement);
            return null;
        }

        var type = definition.Type?.Trim().ToLowerInvariant();
        if (definition.X is null || definition.Y is null)
        {
            errors.Add(place, CoreText.HmiDisplays_XyRequired);
            return null;
        }

        int x = definition.X.Value, y = definition.Y.Value;
        var w = definition.Width ?? 0;
        var h = definition.Height ?? 0;
        var text = definition.Text ?? string.Empty;

        switch (type)
        {
            case "label":
            case "line":
            case "rectangle":
            case "numeric":
            case "binarytext":
            case "button":
                break;
            case "bargraph":
            case "tank":
            case "gauge":
            case "trend":
                errors.Add(place, Msg.Format(CoreText.HmiDisplays_MonoUnsupportedType, definition.Type));
                return null;
            default:
                errors.Add(place, Msg.Format(CoreText.HmiDisplays_UnknownElementType, definition.Type));
                return null;
        }

        if (!CheckUnusedFields(definition, place, errors))
        {
            return null;
        }

        switch (type)
        {
            case "line":
                return HmiMonoElements.Line(panel, x, y, w, h);

            case "rectangle":
                return HmiMonoElements.Rectangle(panel, x, y, w, h);

            case "label":
                return Font(definition, panel, place, errors) is { } labelFont
                    ? HmiMonoElements.Label(panel, x, y, w, h, text, labelFont)
                    : null;

            case "button":
            {
                if (!panel.HasTouch)
                {
                    errors.Add(place, CoreText.HmiDisplays_MonoButtonNeedsTouch);
                    return null;
                }

                var touch = OperandOf(definition, place, errors, "MB", ButtonTypes);
                var font = Font(definition, panel, place, errors);
                return touch is { } t && font is { } f ? HmiMonoElements.Button(panel, x, y, w, h, text, t.Address, f) : null;
            }

            case "numeric":
            {
                var variable = OperandOf(definition, place, errors, "MI", NumericTypes);
                var font = Font(definition, panel, place, errors);
                var format = HmiDisplayDefinition.NumericFormat(definition.Format, place, errors);
                if (variable is not { } v || font is not { } f || format is null)
                {
                    return null;
                }

                var typeName = (definition.OperandType ?? "MI").Trim().ToUpperInvariant();
                var caption = definition.Text ?? HmiMonoElements.NumericCaption(typeName, v.Address);
                return HmiMonoElements.Numeric(
                    panel, x, y, w, h, v.Type, v.Address, definition.Keypad, caption, f, format, definition.Postfix ?? string.Empty);
            }

            default:
            {
                var variable = OperandOf(definition, place, errors, "MB", BinaryTypes);
                var font = Font(definition, panel, place, errors);
                if (variable is not { } v || font is not { } f)
                {
                    return null;
                }

                var caption = definition.Text ?? HmiMonoElements.BinaryCaption(v.Address);
                return HmiMonoElements.BinaryText(
                    panel, x, y, w, h, v.Type, v.Address, caption, f, definition.TextOff ?? string.Empty, definition.TextOn ?? string.Empty);
            }
        }
    }

    // [ERROR HANDLING AND EDGE CASES]
    // One message per element lists every field that has no meaning on a monochrome panel.
    private static bool CheckUnusedFields(HmiElementDefinition d, string place, DefinitionErrors errors)
    {
        var fields = new List<string>();
        AddIfPresent(fields, d.Color, "color");
        AddIfPresent(fields, d.Background, "background");
        AddIfPresent(fields, d.Border, "border");
        AddIfPresent(fields, d.Fill, "fill");
        AddIfPresent(fields, d.ColorOff, "colorOff");
        AddIfPresent(fields, d.ColorOn, "colorOn");
        AddIfPresent(fields, d.BackgroundOff, "backgroundOff");
        AddIfPresent(fields, d.BackgroundOn, "backgroundOn");
        if (d.Flat3D is { } flat && flat != 0)
        {
            fields.Add("flat3D");
        }

        if (fields.Count == 0)
        {
            return true;
        }

        errors.Add(place, Msg.Format(CoreText.HmiDisplays_MonoRemoveFields, string.Join(", ", fields)));
        return false;
    }

    private static void AddIfPresent(List<string> fields, string? value, string name)
    {
        if (value is not null)
        {
            fields.Add(name);
        }
    }

    private static (int Type, int Address)? OperandOf(
        HmiElementDefinition d, string place, DefinitionErrors errors, string defaultType, string[] allowed)
    {
        var typeName = d.OperandType ?? defaultType;
        if (d.Operand is not null && HmiCodes.TryGetOperandType(typeName, out _)
            && !allowed.Contains(typeName.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            errors.Add(place, Msg.Format(CoreText.HmiDisplays_MonoOperandType, d.Type, typeName, string.Join(", ", allowed)));
            return null;
        }

        return HmiDisplayDefinition.Operand(d, place, errors, required: true, defaultType);
    }

    // [ERROR HANDLING AND EDGE CASES]
    // Monochrome fonts have no names; only a number present in the font table of the project is accepted.
    private static int? Font(HmiElementDefinition d, HmiPanel panel, string place, DefinitionErrors errors)
    {
        if (d.Font is null)
        {
            return panel.DefaultFont;
        }

        if (int.TryParse(d.Font.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            && panel.Fonts.ContainsKey(number))
        {
            return number;
        }

        var available = string.Join(", ", panel.Fonts.Keys.Order().Select(k => k.ToString(CultureInfo.InvariantCulture)));
        errors.Add(place, Msg.Format(CoreText.HmiDisplays_MonoUnknownFont, d.Font, available));
        return null;
    }
}
