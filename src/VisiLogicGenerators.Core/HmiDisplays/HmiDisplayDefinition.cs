using System.ComponentModel;
using System.Text.Json.Serialization;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <summary>Screen element in the JSON file; the meaning of the fields depends on <c>type</c>.</summary>
[Description("HMI screen element; the meaning of the fields depends on 'type'. Monochrome panels (V120-V530, project command) support only label, line, rectangle, numeric, binarytext and button (touch panels) and reject colors. A color is a name (Red, Green, Blue, Yellow, Magenta, Cyan, White, Black, Gray, SteelBlue, ButtonRed, ButtonGreen, Navy, Olive, Silver, LightGray, DarkGray, LightSteelBlue, ButtonBlue, Transparent) or a palette index -1..255.")]
public sealed class HmiElementDefinition
{
    /// <summary>rectangle, line, label, button, numeric, bargraph, tank, gauge, trend, binarytext.</summary>
    [Description("Element type: rectangle, line, label, button, numeric, bargraph, tank, gauge, trend, binarytext.")]
    public string? Type { get; set; }

    [Description("X coordinate of the top left corner in pixels (required); the element must fit on the screen ('screen' field, default 320x240).")]
    public int? X { get; set; }

    [Description("Y coordinate of the top left corner in pixels (required); the element must fit on the screen ('screen' field, default 320x240).")]
    public int? Y { get; set; }

    [Description("Width in pixels (default 0); min. 1, for line min. 0. Text requires the number of characters x font character width + 2 px (button + 4 px).")]
    public int? Width { get; set; }

    [Description("Height in pixels (default 0); min. 1, for line min. 0. Elements with text require a height >= font cell + 1 px.")]
    public int? Height { get; set; }

    [Description("Element text (label, button; caption for numeric, bargraph, tank, gauge, trend); max. 255 characters.")]
    public string? Text { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Text or line color. Default: label Black, button White, numeric White, line Black; not used by binarytext (colors in colorOff/colorOn).")]
    public string? Color { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Background color. Default: label LightSteelBlue, button ButtonBlue, numeric Black; not used by binarytext (colors in backgroundOff/backgroundOn).")]
    public string? Background { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("rectangle: frame color; default Black.")]
    public string? Border { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("rectangle: fill color; default Transparent (no fill).")]
    public string? Fill { get; set; }

    [Description("Operand address 0..8191. Required for button (MB bit), numeric, bargraph, tank, gauge, trend and binarytext.")]
    public int? Operand { get; set; }

    [Description("Operand type: MB (default), SB, MI, SI, ML, SL, MF, SF, I, O, T, C, MDW; case insensitive. On monochrome panels: numeric MI (default), SI, ML, SL, MDW; binarytext MB (default), SB, I, O, T; button MB only.")]
    public string? OperandType { get; set; }

    [Description("numeric: whether the operator can enter the value on the on-screen keypad (on monochrome panels without touch: with the panel keys); default false.")]
    public bool Keypad { get; set; }

    [Description("label: the Flat3D parameter of the label (integer passed to the element); default 0.")]
    public int? Flat3D { get; set; }

    /// <summary>Font name (Small, Medium, MediumBold, Large, XLarge, ArialSmall, ArialLarge) or its number from tblFonts.</summary>
    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Font (label, button, numeric, binarytext): Small (default; cell 13 px, 6 px per character), Medium (16/7), MediumBold (16/8), Large (20/9), XLarge (24/11), ArialSmall (14/6), ArialLarge (22/11) or a number from the template tblFonts. On monochrome panels only a number existing in the project font table is accepted.")]
    public string? Font { get; set; }

    /// <summary>Numeric variable format in VisiLogic notation, e.g. <c>9999</c> or <c>999.9</c>.</summary>
    [Description("numeric: number format; only digits '9' with an optional single dot, max. 10 characters, e.g. 9999 (default) or 999.9.")]
    public string? Format { get; set; }

    /// <summary>Text after the numeric variable value, e.g. a unit.</summary>
    [Description("numeric: text after the value, e.g. the unit ' %'; default empty.")]
    public string? Postfix { get; set; }

    [Description("binarytext: text shown for value 0; default empty.")]
    public string? TextOff { get; set; }

    [Description("binarytext: text shown for value 1; default empty.")]
    public string? TextOn { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("binarytext: text color for value 0 (also the element color in the editor); default Navy (98).")]
    public string? ColorOff { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("binarytext: background color for value 0 (also the element color in the editor); default LightSteelBlue (103).")]
    public string? BackgroundOff { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("binarytext: text color for value 1; default Navy (98).")]
    public string? ColorOn { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("binarytext: background color for value 1; default LightSteelBlue (103).")]
    public string? BackgroundOn { get; set; }

    /// <summary>Trend name from the manifest <c>trends</c> section; read only by <c>vlgen project</c>.</summary>
    [Description("Trend name from the manifest trends section (vlgen project only, type trend).")]
    public string? Trend { get; set; }
}

/// <summary>Jump between screens triggered by an MB bit.</summary>
[Description("Jump to another screen. On color panels it requires a button with the same MB bit on the same screen; on monochrome panels (V120-V530) no button is needed and the bit may be MB or SB.")]
public sealed class HmiJumpDefinition
{
    /// <summary>Address of the MB bit whose setting triggers the jump.</summary>
    [Description("Address of the bit whose setting triggers the jump (required): MB 0..8191, or SB 0..511 on monochrome panels.")]
    public int? Touch { get; set; }

    /// <summary>MB (default) or, on monochrome panels, SB.</summary>
    [Description("Operand type of the touch bit: MB (default) or SB (monochrome panels only); case insensitive.")]
    public string? OperandType { get; set; }

    /// <summary>Target screen number (1 = first screen in the file).</summary>
    [Description("Target screen number, 1 = first screen in the file (required).")]
    public int? Target { get; set; }
}

/// <summary>HMI screen: name, elements and jumps.</summary>
[Description("HMI screen: name, startup screen flag, elements and jumps.")]
public sealed class HmiScreenDefinition
{
    [Description("Screen name (required, unique regardless of letter case, max. 255 characters).")]
    public string? Name { get; set; }

    [Description("Whether this is the startup screen; only one screen in the file may have true. Default false. In the project --template command it takes over the empty startup screen of the template (template with elements on the startup screen: error PRJ034); in --base it is not allowed (PRJ032).")]
    public bool Startup { get; set; }

    [Description("Screen elements (optional).")]
    public List<HmiElementDefinition>? Elements { get; set; }

    [Description("Jumps to other screens; max. 4 per screen (V350), max. 10 on monochrome panels.")]
    public List<HmiJumpDefinition>? Jumps { get; set; }
}

/// <summary>JSON input file of the screen generator: <c>{"screen":"320x240","displays":[{"name":"1_Przeglad","startup":true,"elements":[...],"jumps":[...]}]}</c>.</summary>
[Description("Input file of the HMI screen generator (.vld); resolution in the 'screen' field (default 320x240).")]
public sealed class HmiDisplayDefinition
{
    [Description("Panel resolution 'WIDTHxHEIGHT' (optional, default 320x240): 320x240 (V350, V560, V570, SM35, V-Color), 480x272 (V430, SM43), 800x480 (V700, SM70), 800x600 (V1040, V1210). Elements must fit on this screen; in the project command the resolution must match the controller model. For projects of monochrome panels (project command only) the resolution is 128x64 (V120, V130, V230), 240x64 (V260) or 320x240 (V280, V290, V530) and defaults to the panel.")]
    public string? Screen { get; set; }

    /// <summary>Whether the file specifies a resolution (non-empty <c>screen</c> field).</summary>
    [JsonIgnore]
    public bool HasScreen => !string.IsNullOrWhiteSpace(Screen);

    // [ERROR HANDLING AND EDGE CASES]
    // A missing or invalid resolution yields 320x240; an unknown value is reported only by Resolve.
    /// <summary>Resolution used for validation: from the <c>screen</c> field or the default.</summary>
    [JsonIgnore]
    public HmiScreen EffectiveScreen => HmiScreen.TryParse(Screen, out var parsed) ? parsed : HmiScreen.Default;

    [Description("Non-empty list of screens; screen numbers (for jumps) are counted from 1 in list order.")]
    public List<HmiScreenDefinition>? Displays { get; set; }

    public static HmiDisplayDefinition Load(string path) => DefinitionJson.Load<HmiDisplayDefinition>(path);

    public static HmiDisplayDefinition Parse(string json) => DefinitionJson.Parse<HmiDisplayDefinition>(json, "display");

    // [ERROR HANDLING AND EDGE CASES]
    // All errors (type, color, address, geometry, jumps) are collected and reported together with the screen and element number.
    public IReadOnlyList<HmiDisplaySpec> Resolve(string source = "display")
    {
        var errors = new DefinitionErrors();
        var specs = new List<HmiDisplaySpec>();

        if (HasScreen && !HmiScreen.TryParse(Screen, out _))
        {
            errors.Add("screen", Msg.Format(CoreText.HmiDisplays_UnknownResolution, Screen, HmiScreen.KnownText));
        }

        if (Displays is null || Displays.Count == 0)
        {
            errors.Add("displays", CoreText.HmiDisplays_NoScreensInFile);
        }
        else
        {
            for (var d = 0; d < Displays.Count; d++)
            {
                specs.Add(ResolveScreen(Displays[d], Msg.Format(CoreText.HmiDisplays_ScreenPlace, d + 1), errors));
            }

            HmiPlanner.Validate(specs, errors, EffectiveScreen);
        }

        errors.ThrowIfAny(source);
        return specs;
    }

    private static HmiDisplaySpec ResolveScreen(HmiScreenDefinition? screen, string place, DefinitionErrors errors)
    {
        if (screen is null)
        {
            errors.Add(place, CoreText.HmiDisplays_EmptyScreen);
            return new HmiDisplaySpec(string.Empty, false, [], []);
        }

        var elements = new List<HmiElementSpec>();
        for (var e = 0; e < (screen.Elements?.Count ?? 0); e++)
        {
            var element = ResolveElement(screen.Elements![e], Msg.Format(CoreText.HmiDisplays_ElementPlace, place, e + 1), errors);
            if (element is not null)
            {
                elements.Add(element);
            }
        }

        var jumps = new List<HmiJumpSpec>();
        for (var j = 0; j < (screen.Jumps?.Count ?? 0); j++)
        {
            var jump = screen.Jumps![j];
            if (jump?.Touch is null || jump.Target is null)
            {
                errors.Add(Msg.Format(CoreText.HmiDisplays_JumpPlace, place, j + 1), CoreText.HmiDisplays_JumpFieldsRequired);
                continue;
            }

            var jumpType = jump.OperandType?.Trim();
            if (!string.IsNullOrEmpty(jumpType) && !string.Equals(jumpType, "MB", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(Msg.Format(CoreText.HmiDisplays_JumpPlace, place, j + 1), Msg.Format(CoreText.HmiDisplays_JumpOperandTypeColor, jumpType));
                continue;
            }

            jumps.Add(new HmiJumpSpec(jump.Touch.Value, jump.Target.Value));
        }

        return new HmiDisplaySpec(screen.Name?.Trim() ?? string.Empty, screen.Startup, elements, jumps);
    }

    private static HmiElementSpec? ResolveElement(HmiElementDefinition? definition, string place, DefinitionErrors errors)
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

        // [INTENT AND RATIONALE]
        // The default colors match elements created in VisiLogic and give contrast on the V350 LCD: black text on a
        // light background (labels), white on blue (buttons), white on black (numeric variables).
        switch (type)
        {
            case "rectangle":
            {
                var colors = Colors(definition.Border, HmiColors.Black, definition.Fill, HmiColors.Transparent, place, errors);
                return colors is { } c ? HmiElements.Rectangle(x, y, w, h, c.Fore, c.Back) : null;
            }

            case "line":
            {
                var colors = Colors(definition.Color, HmiColors.Black, null, HmiColors.Transparent, place, errors);
                return colors is { } c ? HmiElements.Line(x, y, w, h, c.Fore) : null;
            }

            case "label":
            {
                var colors = Colors(definition.Color, HmiColors.Black, definition.Background, HmiColors.LightSteelBlue, place, errors);
                var font = Font(definition, place, errors);
                return colors is { } c && font is { } f ? HmiElements.Label(x, y, w, h, text, c.Fore, c.Back, definition.Flat3D ?? 0, f) : null;
            }

            case "button":
            {
                var touch = Operand(definition, place, errors, required: true);
                var colors = Colors(definition.Color, HmiColors.White, definition.Background, HmiColors.ButtonBlue, place, errors);
                var font = Font(definition, place, errors);
                return touch is { } t && colors is { } c && font is { } f ? HmiElements.Button(x, y, w, h, text, t.Address, c.Fore, c.Back, f) : null;
            }

            case "numeric":
            {
                var variable = Operand(definition, place, errors, required: true);
                var colors = Colors(definition.Color, HmiColors.White, definition.Background, HmiColors.Black, place, errors);
                var font = Font(definition, place, errors);
                var format = NumericFormat(definition.Format, place, errors);
                return variable is { } v && colors is { } c && font is { } f && format is not null
                    ? HmiElements.Numeric(x, y, w, h, v.Address, definition.Keypad, definition.Text, c.Fore, c.Back, f, format, definition.Postfix ?? string.Empty)
                    : null;
            }

            case "bargraph":
            case "tank":
            case "gauge":
            case "trend":
            {
                var variable = Operand(definition, place, errors, required: true);
                if (variable is not { } v)
                {
                    return null;
                }

                return type switch
                {
                    "bargraph" => HmiElements.Bargraph(x, y, w, h, v.Address, text),
                    "tank" => HmiElements.Tank(x, y, w, h, v.Address, text),
                    "gauge" => HmiElements.Gauge(x, y, w, h, v.Address, text),
                    _ => HmiElements.Trend(x, y, w, h, v.Address, definition.Text),
                };
            }

            case "binarytext":
                return ResolveBinaryText(definition, x, y, w, h, place, errors);
            default:
                errors.Add(place, Msg.Format(CoreText.HmiDisplays_UnknownElementType, definition.Type));
                return null;
        }
    }

    // [ARCHITECTURE AND ADR]
    // The default colors of both states are the neutral 98/103 (navy text on the panel background; user decision 19.12.2026).
    // State highlighting (e.g. 7/97 for "active") is given explicitly in colorOn/backgroundOn or colorOff/backgroundOff.
    // The element column colors are the state 0 colors, so the color/background fields have no meaning here and are rejected.
    private static HmiElementSpec? ResolveBinaryText(HmiElementDefinition d, int x, int y, int w, int h, string place, DefinitionErrors errors)
    {
        var operand = Operand(d, place, errors, required: true);
        var off = Colors(d.ColorOff, HmiColors.Navy, d.BackgroundOff, HmiColors.LightSteelBlue, place, errors);
        var on = Colors(d.ColorOn, HmiColors.Navy, d.BackgroundOn, HmiColors.LightSteelBlue, place, errors);
        var font = Font(d, place, errors);
        if (d.Color is not null || d.Background is not null)
        {
            errors.Add(place, CoreText.HmiDisplays_BinaryTextColorsUnused);
            return null;
        }

        if (operand is null || off is null || on is null || font is null)
        {
            return null;
        }

        var textOff = d.TextOff ?? string.Empty;
        var textOn = d.TextOn ?? string.Empty;
        var bag = HmiPropertyBag.BuildBinaryText(textOff, off.Value.Fore, off.Value.Back, textOn, on.Value.Fore, on.Value.Back, font.Value);
        return HmiElements.BinaryText(x, y, w, h, operand.Value.Type, operand.Value.Address, bag, off.Value.Fore, off.Value.Back, font.Value, [textOff, textOn]);
    }

    private static int? Font(HmiElementDefinition d, string place, DefinitionErrors errors)
    {
        if (d.Font is null)
        {
            return HmiCodes.DefaultFont;
        }

        if (HmiFonts.TryParse(d.Font, out var number))
        {
            return number;
        }

        errors.Add(place, Msg.Format(CoreText.HmiDisplays_UnknownFont, d.Font, string.Join(", ", HmiFonts.KnownNames)));
        return null;
    }

    // [ERROR HANDLING AND EDGE CASES]
    // The format consists of digits '9' with an optional single decimal dot; the digit count limits the displayed value
    // (format "99" shows at most two digits, so a temperature of 120 would be truncated).
    internal static string? NumericFormat(string? format, string place, DefinitionErrors errors)
    {
        if (format is null)
        {
            return HmiCodes.DefaultNumericFormat;
        }

        var trimmed = format.Trim();
        var parts = trimmed.Split('.');
        if (trimmed.Length is 0 or > 10 || parts.Length > 2 || parts.Any(p => p.Length == 0 || p.Any(ch => ch != '9')))
        {
            errors.Add(place, Msg.Format(CoreText.HmiDisplays_BadFormat, format));
            return null;
        }

        return trimmed;
    }

    internal static (int Type, int Address)? Operand(
        HmiElementDefinition d, string place, DefinitionErrors errors, bool required, string defaultType = "MB")
    {
        if (d.Operand is null)
        {
            if (required)
            {
                errors.Add(place, CoreText.HmiDisplays_OperandRequired);
                return null;
            }

            return (HmiCodes.OperandMb, -1);
        }

        var typeName = d.OperandType ?? defaultType;
        if (!HmiCodes.TryGetOperandType(typeName, out var code))
        {
            errors.Add(place, Msg.Format(CoreText.HmiDisplays_UnknownOperandType, typeName, string.Join(", ", HmiCodes.OperandTypeNames)));
            return null;
        }

        return (code, d.Operand.Value);
    }

    private static (int Fore, int Back)? Colors(string? fore, int defaultFore, string? back, int defaultBack, string place, DefinitionErrors errors)
    {
        var ok = true;
        var foreColor = defaultFore;
        var backColor = defaultBack;
        if (fore is not null && !HmiColors.TryParse(fore, out foreColor))
        {
            errors.Add(place, Msg.Format(CoreText.HmiDisplays_UnknownColor, fore, string.Join(", ", HmiColors.KnownNames)));
            ok = false;
        }

        if (back is not null && !HmiColors.TryParse(back, out backColor))
        {
            errors.Add(place, Msg.Format(CoreText.HmiDisplays_UnknownColor, back, string.Join(", ", HmiColors.KnownNames)));
            ok = false;
        }

        return ok ? (foreColor, backColor) : null;
    }
}
