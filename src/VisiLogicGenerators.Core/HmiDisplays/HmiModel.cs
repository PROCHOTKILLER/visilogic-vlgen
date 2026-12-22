using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <summary>VisiLogic color palette (indexes of the HMI_Palettes table) used in HMI screens.</summary>
public static class HmiColors
{
    // [INTENT AND RATIONALE]
    // Indexes read from HMI_Palettes of VisiLogic projects (4 B entry: BGR color + index number) and confirmed
    // by editor rendering: 0 = red, 5 = cyan, 6 = white, 7 = black. A wrong index gives red
    // or cyan text on a blue background, which is unreadable on the physical V350 LCD.
    public const int Transparent = -1;
    public const int Red = 0;
    public const int Green = 1;
    public const int Blue = 2;
    public const int Yellow = 3;
    public const int Magenta = 4;
    public const int Cyan = 5;
    public const int White = 6;
    public const int Black = 7;
    public const int Gray = 68;
    public const int SteelBlue = 74;
    public const int ButtonRed = 96;
    public const int ButtonGreen = 97;

    /// <summary>Navy (RGB 0,0,207 in HMI_Palettes); native binarytext text color and ColorForeTouch.</summary>
    public const int Navy = 98;
    public const int Olive = 99;
    public const int Silver = 100;
    public const int DarkGray = 102;
    public const int LightSteelBlue = 103;
    public const int ButtonBlue = 104;

    /// <summary>Default background of a new VisiLogic screen (#5A74A8).</summary>
    public const int DefaultPageBackground = SteelBlue;

    private static readonly Dictionary<string, int> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Transparent"] = Transparent,
        ["Red"] = Red,
        ["Green"] = Green,
        ["Blue"] = Blue,
        ["Yellow"] = Yellow,
        ["Magenta"] = Magenta,
        ["Cyan"] = Cyan,
        ["White"] = White,
        ["Black"] = Black,
        ["Gray"] = Gray,
        ["SteelBlue"] = SteelBlue,
        ["ButtonRed"] = ButtonRed,
        ["ButtonGreen"] = ButtonGreen,
        ["Navy"] = Navy,
        ["Olive"] = Olive,
        ["Silver"] = Silver,
        ["LightGray"] = Silver,
        ["DarkGray"] = DarkGray,
        ["LightSteelBlue"] = LightSteelBlue,
        ["ButtonBlue"] = ButtonBlue,
    };

    public static IReadOnlyCollection<string> KnownNames => Names.Keys;

    /// <summary>Accepts a color name or a palette index -1..255.</summary>
    public static bool TryParse(string? text, out int color)
    {
        color = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        if (Names.TryGetValue(trimmed, out color))
        {
            return true;
        }

        if (int.TryParse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out color) && color is >= -1 and <= 255)
        {
            return true;
        }

        color = 0;
        return false;
    }
}

/// <summary>Font from the tblFonts table of the screen template: number (FontCRC), cell height and character width in pixels.</summary>
public sealed record HmiFont(int Number, string Name, int CellHeight, int CharWidth)
{
    /// <summary>Minimum element height at which VisiLogic compiles text in this font.</summary>
    public int MinElementHeight => CellHeight + 1;

    public int TextWidth(string text) => text.Length * CharWidth;
}

/// <summary>Fonts available in the <c>template_hmi_buffer.udb</c> template (tblFonts).</summary>
public static class HmiFonts
{
    public const int Small = 282392660;
    public const int Medium = -622071778;
    public const int MediumBold = 89352336;
    public const int Large = -76429103;
    public const int XLarge = 246995310;
    public const int ArialSmall = -1518859013;
    public const int ArialLarge = -1621546802;

    // [ALGORITHM AND MATH]
    // Cell height and character width come from the FontHeader header ("FT", height, width) in tblFonts.
    // An element lower than the cell + 1 px or narrower than the character count * character width is drawn
    // hatched by VisiLogic and skipped at compilation (IsCompiled = 0), so it does not reach the controller.
    private static readonly HmiFont[] Fonts =
    [
        new(Small, "Small", 13, 6),
        new(Medium, "Medium", 16, 7),
        new(MediumBold, "MediumBold", 16, 8),
        new(Large, "Large", 20, 9),
        new(XLarge, "XLarge", 24, 11),
        new(ArialSmall, "ArialSmall", 14, 6),
        new(ArialLarge, "ArialLarge", 22, 11),
    ];

    public static IReadOnlyCollection<string> KnownNames => Fonts.Select(f => f.Name).ToArray();

    public static bool TryGet(int number, [NotNullWhen(true)] out HmiFont? font)
    {
        font = Fonts.FirstOrDefault(f => f.Number == number);
        return font is not null;
    }

    /// <summary>Accepts a font name or a number (FontCRC) existing in the template.</summary>
    public static bool TryParse(string? text, out int number)
    {
        number = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        var named = Fonts.FirstOrDefault(f => string.Equals(f.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        if (named is not null)
        {
            number = named.Number;
            return true;
        }

        return int.TryParse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number) && TryGet(number, out _);
    }
}

/// <summary>Element type codes (<c>Type</c> column) and variable type codes (<c>VarType</c> column) of the HMI_Elements table.</summary>
public static class HmiCodes
{
    public const int Rectangle = 1;
    public const int Line = 2;
    public const int Label = 4;
    public const int Variable = 5;
    public const int Button = 11;

    public const int VarNone = 0;
    public const int VarBinaryText = 2;
    public const int VarNumeric = 8;
    public const int VarGauge = 21;
    public const int VarTrend = 23;
    public const int VarBargraph = 24;
    public const int VarTank = 25;

    public const int OperandMb = 1;
    public const int OperandMi = 3;
    public const int OperandSb = 2;
    public const int JumpDisplayType = 30;
    public const int MaxSystemBitAddress = 511;
    public const int MaxMonoJumpsPerDisplay = 10;

    public const int ScreenWidth = 320;
    public const int ScreenHeight = 240;
    public const int MaxJumpsPerDisplay = 4;
    public const int MaxOperandAddress = 8191;
    public const int DefaultFont = HmiFonts.Small;
    public const int StorageFont = HmiFonts.MediumBold;

    /// <summary>Frame fill style without hatching (HatchStyle 0 is GDI horizontal hatching).</summary>
    public const int HatchNone = 99;
    public const int FrameHatchColor = HmiColors.ButtonRed;
    public const int VariableHatch = 4;
    public const string DefaultNumericFormat = "9999";

    private static readonly Dictionary<string, int> OperandTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MB"] = 1,
        ["SB"] = 2,
        ["MI"] = 3,
        ["SI"] = 4,
        ["ML"] = 5,
        ["SL"] = 6,
        ["MF"] = 7,
        ["SF"] = 8,
        ["I"] = 9,
        ["O"] = 10,
        ["T"] = 11,
        ["C"] = 12,
        ["MDW"] = 16,
    };

    public static bool TryGetOperandType(string? name, out int code)
    {
        code = 0;
        return !string.IsNullOrWhiteSpace(name) && OperandTypes.TryGetValue(name.Trim(), out code);
    }

    public static IReadOnlyCollection<string> OperandTypeNames => OperandTypes.Keys;
}

/// <summary>Kind of the template property bag (.bin file) attached to a variable element.</summary>
public enum HmiBagKind
{
    None,
    Numeric,
    Bargraph,
    Tank,
    Gauge,
    Trend,
}

/// <summary>Link of an element to an operand (HMI_Operands table); role 1 = variable, 2 = touch.</summary>
public sealed record HmiOperandLink(int Type, int Address, int Purpose);

/// <summary>Flat description of a screen element: the default values correspond to HMI_Elements columns.</summary>
public sealed record HmiElementSpec
{
    public int Type { get; init; } = HmiCodes.Label;

    public int Xs { get; init; }

    public int Ys { get; init; }

    public int Dx { get; init; } = 100;

    public int Dy { get; init; } = 30;

    public int ColorBack { get; init; } = HmiColors.LightSteelBlue;

    public int ColorFore { get; init; } = HmiColors.Black;

    public int ColorHatch { get; init; }

    public int Flat3D { get; init; } = 3;

    public int PenWidth { get; init; }

    public int HatchStyle { get; init; }

    public int FontNumber { get; init; } = HmiCodes.DefaultFont;

    public int DescriptionFontNumber { get; init; }

    public string Text { get; init; } = string.Empty;

    public int TouchOprndAddr { get; init; } = -1;

    public int VarType { get; init; }

    public int VarKeyPadEntry { get; init; }

    public int VarOprndType { get; init; }

    public int VarOprndAddr { get; init; } = -1;

    public int DefaultDisplay { get; init; }

    public int ColorBackTouch { get; init; } = HmiColors.LightSteelBlue;

    // [INTENT AND RATIONALE]
    // 0 is the value VisiLogic writes in elements without touch; the color matters only for buttons.
    public int ColorForeTouch { get; init; }

    public int StrStorageOprndAddr { get; init; }

    public int StrStorageFont { get; init; }

    /// <summary>Column <c>KeypadActiveOpAddr</c>; written only to Compact projects.</summary>
    public int KeypadActiveOprndAddr { get; init; } = -1;

    public HmiBagKind Bag { get; init; }

    /// <summary>Ready property bag (BinaryText); when null and <see cref="Bag"/> != None, the bag comes from a .bin template.</summary>
    public byte[]? Binary { get; init; }

    /// <summary>Numeric values overwritten in the template property bag (key name → value).</summary>
    public IReadOnlyDictionary<string, int> BagInts { get; init; } = new Dictionary<string, int>();

    /// <summary>Text values overwritten in the template property bag (key name → text).</summary>
    public IReadOnlyDictionary<string, string> BagTexts { get; init; } = new Dictionary<string, string>();

    /// <summary>Texts shown on the controller that must fit in the element in the <see cref="FitFont"/> font.</summary>
    public IReadOnlyList<string> FitTexts { get; init; } = [];

    public int FitFont { get; init; } = HmiCodes.DefaultFont;

    public IReadOnlyList<HmiOperandLink> Operands { get; init; } = [];
}

/// <summary>
/// Screen jump: when the MB bit (or, on monochrome panels, the SB bit) is set, the screen with the given number (1-based) is shown.
/// </summary>
public sealed record HmiJumpSpec(int TouchAddress, int TargetDisplayId, int OperandType = HmiCodes.OperandMb);

public sealed record HmiDisplaySpec(string Name, bool IsStartUp, IReadOnlyList<HmiElementSpec> Elements, IReadOnlyList<HmiJumpSpec> Jumps);

/// <summary>Element factory: sets the default values specific to each control.</summary>
public static class HmiElements
{
    // [INTENT AND RATIONALE]
    // Frame in VisiLogic format: 1 px pen, HatchStyle 99 (no hatching), ColorHatch 96. A frame with HatchStyle 0
    // and PenWidth 0 is drawn as a hatched blot without an outline. The fill is transparent (-1) by default.
    public static HmiElementSpec Rectangle(int x, int y, int w, int h, int border, int fill) => new()
    {
        Type = HmiCodes.Rectangle,
        Xs = x,
        Ys = y,
        Dx = w,
        Dy = h,
        ColorFore = border,
        ColorBack = fill,
        ColorHatch = HmiCodes.FrameHatchColor,
        Flat3D = 0,
        PenWidth = 1,
        HatchStyle = HmiCodes.HatchNone,
        ColorBackTouch = HmiColors.Transparent,
    };

    public static HmiElementSpec Line(int x, int y, int w, int h, int color) => new()
    {
        Type = HmiCodes.Line,
        Xs = x,
        Ys = y,
        Dx = w,
        Dy = h,
        ColorFore = color,
        ColorBack = HmiColors.Transparent,
        Flat3D = 0,
        PenWidth = 1,
        ColorBackTouch = HmiColors.Transparent,
    };

    public static HmiElementSpec Label(int x, int y, int w, int h, string text, int fore, int back, int flat3D, int font = HmiCodes.DefaultFont) => new()
    {
        Type = HmiCodes.Label,
        Xs = x,
        Ys = y,
        Dx = w,
        Dy = h,
        Text = text,
        ColorFore = fore,
        ColorBack = back,
        Flat3D = flat3D,
        FontNumber = font,
        ColorForeTouch = fore,
        FitTexts = [text],
        FitFont = font,
    };

    public static HmiElementSpec Button(int x, int y, int w, int h, string text, int touchAddress, int fore, int back, int font = HmiCodes.DefaultFont) => new()
    {
        Type = HmiCodes.Button,
        Xs = x,
        Ys = y,
        Dx = w,
        Dy = h,
        Text = text,
        TouchOprndAddr = touchAddress,
        ColorFore = fore,
        ColorBack = back,
        Flat3D = 1,
        FontNumber = font,
        ColorBackTouch = back == HmiColors.ButtonBlue ? HmiColors.LightSteelBlue : HmiColors.ButtonBlue,
        ColorForeTouch = fore,
        FitTexts = [text],
        FitFont = font,
        Operands = touchAddress >= 0 ? [new HmiOperandLink(HmiCodes.OperandMb, touchAddress, 2)] : [],
    };

    // [INTENT AND RATIONALE]
    // The variable font, color and format are stored in the property bag (fontnumber, colorfore, format); the .bin template
    // receives these values when written. storagefont must point to a font existing in the project tblFonts.
    public static HmiElementSpec Numeric(
        int x, int y, int w, int h, int address, bool keypad, string? text, int fore, int back,
        int font = HmiCodes.DefaultFont, string format = HmiCodes.DefaultNumericFormat, string postfix = "") =>
        Variable(x, y, w, h, address, HmiCodes.VarNumeric, HmiBagKind.Numeric, text ?? $"MI {address}", fore, back, 0, keypad ? 1 : 0) with
        {
            FontNumber = font,
            DescriptionFontNumber = HmiCodes.DefaultFont,
            DefaultDisplay = 1,
            StrStorageFont = HmiCodes.StorageFont,
            BagInts = new Dictionary<string, int>
            {
                ["drawingtext_fontnumber"] = font,
                ["drawingtext_colorfore"] = fore,
                ["fontnumber"] = font,
                ["colorfore"] = fore,
                ["storagefont"] = HmiCodes.StorageFont,
            },
            BagTexts = new Dictionary<string, string>
            {
                ["drawingtext_txt"] = format,
                ["format"] = format,
                ["postfix"] = postfix,
            },
            FitTexts = [format + postfix],
            FitFont = font,
        };

    public static HmiElementSpec Bargraph(int x, int y, int w, int h, int address, string text) =>
        Variable(x, y, w, h, address, HmiCodes.VarBargraph, HmiBagKind.Bargraph, text, HmiColors.Black, HmiColors.LightSteelBlue, 3, 0);

    public static HmiElementSpec Tank(int x, int y, int w, int h, int address, string text) =>
        Variable(x, y, w, h, address, HmiCodes.VarTank, HmiBagKind.Tank, text, HmiColors.Black, HmiColors.LightSteelBlue, 3, 0);

    public static HmiElementSpec Gauge(int x, int y, int w, int h, int address, string text) =>
        Variable(x, y, w, h, address, HmiCodes.VarGauge, HmiBagKind.Gauge, text, HmiColors.Black, HmiColors.LightSteelBlue, 0, 0);

    public static HmiElementSpec Trend(int x, int y, int w, int h, int address, string? text) =>
        Variable(x, y, w, h, address, HmiCodes.VarTrend, HmiBagKind.Trend, text ?? "Trend Status", HmiColors.Black, HmiColors.ButtonBlue, 1, 0);

    // [WARNINGS AND CONSEQUENCES]
    // Values of the native VisiLogic element: FontNumber = font CRC (0 = no font, the caption is invisible on the panel),
    // Flat3D 0, column colors = state 0, ColorForeTouch 98 / ColorBackTouch 103. Up to 2.0.0-beta.12
    // FontNumber 0 and Flat3D 3 were written, which passed Build All but did not display the text.
    /// <summary>Two-state text; <paramref name="foreOff"/> and <paramref name="backOff"/> are the state 0 colors (element columns).</summary>
    public static HmiElementSpec BinaryText(
        int x, int y, int w, int h, int operandType, int address, byte[] bag, int foreOff, int backOff, int font, IReadOnlyList<string> texts) => new()
    {
        Type = HmiCodes.Variable,
        VarType = HmiCodes.VarBinaryText,
        Xs = x,
        Ys = y,
        Dx = w,
        Dy = h,
        Text = $"Var {address}",
        ColorFore = foreOff,
        ColorBack = backOff,
        ColorForeTouch = HmiColors.Navy,
        ColorBackTouch = HmiColors.LightSteelBlue,
        Flat3D = 0,
        HatchStyle = HmiCodes.VariableHatch,
        FontNumber = font,
        DescriptionFontNumber = HmiCodes.DefaultFont,
        DefaultDisplay = 2,
        StrStorageOprndAddr = -1,
        StrStorageFont = HmiCodes.StorageFont,
        VarOprndType = operandType,
        VarOprndAddr = address,
        Binary = bag,
        FitTexts = texts,
        FitFont = font,
        Operands = [new HmiOperandLink(operandType, address, 1)],
    };

    private static HmiElementSpec Variable(int x, int y, int w, int h, int address, int varType, HmiBagKind bag, string text, int fore, int back, int flat3D, int keypad)
    {
        // [INTENT AND RATIONALE]
        // Numeric types (bargraph, tank, gauge, trend, numeric) always bind an MI operand; VisiLogic writes
        // HatchStyle 4 for all variables.
        return new HmiElementSpec
        {
            Type = HmiCodes.Variable,
            VarType = varType,
            Xs = x,
            Ys = y,
            Dx = w,
            Dy = h,
            Text = text,
            ColorFore = fore,
            ColorBack = back,
            Flat3D = flat3D,
            HatchStyle = HmiCodes.VariableHatch,
            VarKeyPadEntry = keypad,
            VarOprndType = HmiCodes.OperandMi,
            VarOprndAddr = address,
            Bag = bag,
            Operands = [new HmiOperandLink(HmiCodes.OperandMi, address, 1)],
        };
    }
}
