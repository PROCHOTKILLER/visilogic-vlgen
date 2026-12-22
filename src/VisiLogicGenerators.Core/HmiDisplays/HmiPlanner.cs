using System.Globalization;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <param name="ReplacesExisting">The screen takes over an existing empty page (Id and Guid of the template page): the writer updates the rows instead of inserting them.</param>
public sealed record PlannedDisplay(int Id, string Name, bool IsStartUp, int ModuleId, int ColorBack, int Guid, bool ReplacesExisting = false);

public sealed record PlannedHmiElement(int Id, int DisplayId, int Guid, int OrderIndex, HmiElementSpec Spec);

public sealed record PlannedHmiOperand(int ElementId, int Type, int Address, int Purpose);

public sealed record PlannedJump(int PageNum, int JumpType, int JumpOpType, int JumpOpAddress, int DispOpType, int DispOpAddress);

public sealed record HmiPlan(
    IReadOnlyList<PlannedDisplay> Displays,
    IReadOnlyList<PlannedHmiElement> Elements,
    IReadOnlyList<PlannedHmiOperand> Operands,
    IReadOnlyList<PlannedJump> Jumps);

/// <summary>Pure screen planning: numbering, GUIDs, jumps and validation; no access to the Jet database.</summary>
public static class HmiPlanner
{
    public const int MaxTextLength = 255;

    // [INTENT AND RATIONALE]
    // Screen ID = index + 1, screen GUID = 10 * ID, element GUID = 100 * screen ID + number within the screen,
    // element IDs are global and increasing. The startup screen has ModuleID 1, the others 2.
    public static HmiPlan Plan(IReadOnlyList<HmiDisplaySpec> displays, HmiScreen? screen = null)
    {
        ArgumentNullException.ThrowIfNull(displays);
        var errors = new DefinitionErrors();
        Validate(displays, errors, screen);
        errors.ThrowIfAny(CoreText.HmiDisplays_Context);

        var startIndex = 0;
        for (var i = 0; i < displays.Count; i++)
        {
            if (displays[i].IsStartUp)
            {
                startIndex = i;
                break;
            }
        }

        var plannedDisplays = new List<PlannedDisplay>();
        var elements = new List<PlannedHmiElement>();
        var operands = new List<PlannedHmiOperand>();
        var jumps = new List<PlannedJump>();
        var nextElementId = 1;

        for (var d = 0; d < displays.Count; d++)
        {
            var id = d + 1;
            plannedDisplays.Add(new PlannedDisplay(id, displays[d].Name, d == startIndex, d == startIndex ? 1 : 2, HmiColors.DefaultPageBackground, 10 * id));

            for (var e = 0; e < displays[d].Elements.Count; e++)
            {
                var spec = displays[d].Elements[e];
                var element = new PlannedHmiElement(nextElementId++, id, (100 * id) + e + 1, e + 1, spec);
                elements.Add(element);
                operands.AddRange(spec.Operands.Select(o => new PlannedHmiOperand(element.Id, o.Type, o.Address, o.Purpose)));
            }

            for (var j = 0; j < displays[d].Jumps.Count; j++)
            {
                var jump = displays[d].Jumps[j];
                jumps.Add(new PlannedJump(id, j + 1, jump.OperandType, jump.TouchAddress, HmiCodes.JumpDisplayType, jump.TargetDisplayId));
            }
        }

        return new HmiPlan(plannedDisplays, elements, operands, jumps);
    }

    // [ARCHITECTURE AND ADR]
    // With a monochrome panel the rules differ: more jumps, no button required for a jump, operand ranges by type and
    // text metrics taken from the project fonts. Without a panel the color panel rules apply unchanged.
    public static void Validate(
        IReadOnlyList<HmiDisplaySpec> displays, DefinitionErrors errors, HmiScreen? screen = null, HmiPanel? panel = null)
    {
        ArgumentNullException.ThrowIfNull(displays);
        ArgumentNullException.ThrowIfNull(errors);
        var effectiveScreen = screen ?? HmiScreen.Default;

        if (displays.Count == 0)
        {
            errors.Add("displays", CoreText.HmiDisplays_NoScreens);
            return;
        }

        if (displays.Count(d => d.IsStartUp) > 1)
        {
            errors.Add("displays", CoreText.HmiDisplays_OnlyOneStartup);
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var d = 0; d < displays.Count; d++)
        {
            var display = displays[d];
            var place = Msg.Format(CoreText.HmiDisplays_ScreenPlace, d + 1);
            if (string.IsNullOrWhiteSpace(display.Name) || display.Name.Length > MaxTextLength)
            {
                errors.Add(place, CoreText.HmiDisplays_ScreenNameMissingOrTooLong);
            }
            else if (!names.Add(display.Name))
            {
                errors.Add(place, Msg.Format(CoreText.HmiDisplays_DuplicateName, display.Name));
            }

            var jumpLimit = panel is null ? HmiCodes.MaxJumpsPerDisplay : HmiCodes.MaxMonoJumpsPerDisplay;
            if (display.Jumps.Count > jumpLimit)
            {
                var tooMany = panel is null ? CoreText.HmiDisplays_TooManyJumps : CoreText.HmiDisplays_MonoTooManyJumps;
                errors.Add(place, Msg.Format(tooMany, display.Jumps.Count, jumpLimit));
            }

            // [INTENT AND RATIONALE]
            // A jump reacts to an MB bit; without a button with this bit on the same screen the operator cannot trigger it.
            var buttonBits = display.Elements.Where(e => e.Type == HmiCodes.Button && e.TouchOprndAddr >= 0).Select(e => e.TouchOprndAddr).ToHashSet();
            foreach (var jump in display.Jumps)
            {
                var maxAddress = jump.OperandType == HmiCodes.OperandSb ? HmiCodes.MaxSystemBitAddress : HmiCodes.MaxOperandAddress;
                if (jump.TouchAddress < 0 || jump.TouchAddress > maxAddress)
                {
                    errors.Add(place, Msg.Format(CoreText.HmiDisplays_JumpAddressOutOfRange, jump.TouchAddress, maxAddress));
                }
                else if (panel is null && !buttonBits.Contains(jump.TouchAddress))
                {
                    errors.Add(place, Msg.Format(CoreText.HmiDisplays_JumpWithoutButton, jump.TouchAddress));
                }

                if (jump.TargetDisplayId < 1 || jump.TargetDisplayId > displays.Count)
                {
                    errors.Add(place, Msg.Format(CoreText.HmiDisplays_JumpUnknownScreen, jump.TargetDisplayId, displays.Count));
                }
            }

            for (var e = 0; e < display.Elements.Count; e++)
            {
                ValidateElement(display.Elements[e], Msg.Format(CoreText.HmiDisplays_ElementPlace, place, e + 1), errors, effectiveScreen, panel);
            }
        }
    }

    private static void ValidateElement(HmiElementSpec element, string place, DefinitionErrors errors, HmiScreen screen, HmiPanel? panel)
    {
        var minSize = element.Type == HmiCodes.Line ? 0 : 1;
        if (element.Dx < minSize || element.Dy < minSize)
        {
            errors.Add(place, Msg.Format(CoreText.HmiDisplays_BadSize, element.Dx, element.Dy));
        }

        if (!screen.Contains(element.Xs, element.Ys, element.Dx, element.Dy))
        {
            errors.Add(place, Msg.Format(CoreText.HmiDisplays_ElementOffScreen, screen, element.Xs, element.Ys, element.Dx, element.Dy));
        }

        if (element.Text.Length > MaxTextLength)
        {
            errors.Add(place, CoreText.HmiDisplays_TextTooLong);
        }

        foreach (var operand in element.Operands)
        {
            var maxAddress = panel is not null && IsSystemType(operand.Type) ? HmiCodes.MaxSystemBitAddress : HmiCodes.MaxOperandAddress;
            if (operand.Address < 0 || operand.Address > maxAddress)
            {
                errors.Add(place, Msg.Format(CoreText.HmiDisplays_OperandAddressOutOfRange, operand.Address, maxAddress));
            }
        }

        if (panel is not null)
        {
            ValidateMonoTextFit(element, place, errors, panel);
            return;
        }

        if (element.Type == HmiCodes.Button && element.TouchOprndAddr < 0)
        {
            errors.Add(place, Msg.Format(CoreText.HmiDisplays_ButtonWithoutTouch, element.Text));
        }

        if (element.Type == HmiCodes.Label && element.ColorBack != HmiColors.Transparent && element.ColorFore == element.ColorBack)
        {
            errors.Add(place, Msg.Format(CoreText.HmiDisplays_TextSameAsBackground, element.Text, element.ColorFore));
        }

        ValidateTextFit(element, place, errors);
    }

    private static bool IsSystemType(int operandType) =>
        operandType == HmiCodes.OperandSb || (HmiCodes.TryGetOperandType("SI", out var si) && operandType == si);

    // [ERROR HANDLING AND EDGE CASES]
    // Monochrome panels draw text without a margin; the font number was already checked against the project fonts.
    private static void ValidateMonoTextFit(HmiElementSpec element, string place, DefinitionErrors errors, HmiPanel panel)
    {
        var texts = element.FitTexts.Where(t => t.Length > 0).ToArray();
        if (texts.Length == 0 || !panel.Fonts.TryGetValue(element.FitFont, out var font))
        {
            return;
        }

        var name = element.FitFont.ToString(CultureInfo.InvariantCulture);
        if (element.Dy < font.Height)
        {
            errors.Add(place, Msg.Format(CoreText.HmiDisplays_HeightTooSmall, element.Dy, name, font.Height));
        }

        foreach (var text in texts)
        {
            var needed = font.Measure(text);
            if (needed > element.Dx)
            {
                errors.Add(place, Msg.Format(CoreText.HmiDisplays_TextTooWide, text, needed, name, element.Dx));
            }
        }
    }

    // [ERROR HANDLING AND EDGE CASES]
    // VisiLogic does not compile an element whose text does not fit in its box (it draws it hatched), so the element
    // does not reach the controller despite a correct import. Margin: 2 px for labels and variables, 4 px for the 3D frame of a button.
    private static void ValidateTextFit(HmiElementSpec element, string place, DefinitionErrors errors)
    {
        if (element.FitTexts.Count == 0)
        {
            return;
        }

        if (!HmiFonts.TryGet(element.FitFont, out var font))
        {
            errors.Add(place, Msg.Format(CoreText.HmiDisplays_FontNotInTemplate, element.FitFont, string.Join(", ", HmiFonts.KnownNames)));
            return;
        }

        if (element.Dy < font.MinElementHeight)
        {
            errors.Add(place, Msg.Format(CoreText.HmiDisplays_HeightTooSmall, element.Dy, font.Name, font.MinElementHeight));
        }

        var margin = element.Type == HmiCodes.Button ? 4 : 2;
        foreach (var text in element.FitTexts.Where(t => t.Length > 0))
        {
            var needed = font.TextWidth(text) + margin;
            if (needed > element.Dx)
            {
                errors.Add(place, Msg.Format(CoreText.HmiDisplays_TextTooWide, text, needed, font.Name, element.Dx));
            }
        }
    }
}
