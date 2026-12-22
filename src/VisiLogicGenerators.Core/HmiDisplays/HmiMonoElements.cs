using System.Globalization;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <summary>Factory of elements of monochrome panels (Compact and legacy projects).</summary>
/// <remarks>
/// [ARCHITECTURE AND ADR]
/// Monochrome rows differ from color panel rows in types, colors and fonts, so they are built separately from
/// <see cref="HmiElements"/>. Columns a project family does not have are skipped by the writer.
/// </remarks>
internal static class HmiMonoElements
{
    private const int ButtonBackColor = 16777215;
    private const int NoFillColor = -1;
    private const int TouchKeypad = -2;
    private const int NumericVarType = 8;
    private const int BinaryVarType = 2;
    private const int PurposeDisplay = 1;
    private const int PurposeTouch = 2;

    public static HmiElementSpec Label(HmiPanel panel, int x, int y, int w, int h, string text, int font) =>
        Base(panel, HmiCodes.Label, x, y, w, h) with
        {
            ColorBack = panel.LabelBackColor,
            FontNumber = font,
            Text = text,
            FitTexts = [text],
            FitFont = font,
        };

    public static HmiElementSpec Button(HmiPanel panel, int x, int y, int w, int h, string text, int address, int font) =>
        Base(panel, HmiCodes.Label, x, y, w, h) with
        {
            ColorBack = ButtonBackColor,
            FontNumber = font,
            Text = text,
            TouchOprndAddr = address,
            FitTexts = [text],
            FitFont = font,
            Operands = [new HmiOperandLink(HmiCodes.OperandMb, address, PurposeTouch)],
        };

    public static HmiElementSpec Line(HmiPanel panel, int x, int y, int w, int h) => Frame(panel, HmiCodes.Line, x, y, w, h);

    public static HmiElementSpec Rectangle(HmiPanel panel, int x, int y, int w, int h) => Frame(panel, HmiCodes.Rectangle, x, y, w, h);

    public static HmiElementSpec Numeric(
        HmiPanel panel, int x, int y, int w, int h, int operandType, int address, bool keypad, string caption, int font,
        string format, string postfix)
    {
        var isUnsigned = HmiCodes.TryGetOperandType("MDW", out var mdw) && operandType == mdw;
        var displayText = (isUnsigned ? string.Empty : "-") + format + (postfix.Length == 0 ? string.Empty : " " + postfix);
        var bag = HmiPropertyBag.BuildMonoNumeric(panel.Flavor, font, format, postfix, isUnsigned, displayText);
        var keypadTouch = keypad && panel.HasTouch ? TouchKeypad : -1;
        return Variable(panel, x, y, w, h, operandType, address, font) with
        {
            Text = caption,
            TouchOprndAddr = keypadTouch,
            VarType = NumericVarType,
            VarKeyPadEntry = keypad ? -1 : 0,
            DefaultDisplay = 1,
            Binary = bag,
            FitTexts = [displayText],
        };
    }

    public static HmiElementSpec BinaryText(
        HmiPanel panel, int x, int y, int w, int h, int operandType, int address, string caption, int font,
        string textOff, string textOn) =>
        Variable(panel, x, y, w, h, operandType, address, font) with
        {
            Text = caption,
            VarType = BinaryVarType,
            DefaultDisplay = 2,
            Binary = HmiPropertyBag.BuildMonoBinaryText(panel.Flavor, font, textOff, textOn),
            FitTexts = [textOff, textOn],
        };

    /// <summary>Default caption of a numeric variable, e.g. "MI 5".</summary>
    public static string NumericCaption(string operandTypeName, int address) =>
        string.Create(CultureInfo.InvariantCulture, $"{operandTypeName} {address}");

    /// <summary>Default caption of a two-state text, e.g. "Var 5".</summary>
    public static string BinaryCaption(int address) => string.Create(CultureInfo.InvariantCulture, $"Var {address}");

    private static HmiElementSpec Base(HmiPanel panel, int type, int x, int y, int w, int h) => new()
    {
        Type = type,
        Xs = x,
        Ys = y,
        Dx = w,
        Dy = h,
        ColorFore = 0,
        ColorHatch = 0,
        Flat3D = 0,
        FontNumber = 0,
        DescriptionFontNumber = 0,
        VarOprndAddr = panel.Flavor == HmiFlavor.Compact ? -1 : 0,
        KeypadActiveOprndAddr = 0,
    };

    private static HmiElementSpec Frame(HmiPanel panel, int type, int x, int y, int w, int h) =>
        Base(panel, type, x, y, w, h) with
        {
            ColorBack = NoFillColor,
            PenWidth = 1,
            HatchStyle = HmiCodes.HatchNone,
        };

    private static HmiElementSpec Variable(
        HmiPanel panel, int x, int y, int w, int h, int operandType, int address, int font) =>
        Base(panel, HmiCodes.Variable, x, y, w, h) with
        {
            ColorBack = 0,
            HatchStyle = HmiCodes.VariableHatch,
            FontNumber = panel.Flavor == HmiFlavor.Compact ? font : 0,
            DescriptionFontNumber = font,
            VarOprndType = operandType,
            VarOprndAddr = address,
            KeypadActiveOprndAddr = -1,
            FitFont = font,
            Operands = [new HmiOperandLink(operandType, address, PurposeDisplay)],
        };
}
