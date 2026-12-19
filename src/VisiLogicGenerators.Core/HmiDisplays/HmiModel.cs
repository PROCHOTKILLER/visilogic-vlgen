using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <summary>Paleta kolorów VisiLogic (indeksy tabeli HMI_Palettes) używana w ekranach HMI.</summary>
public static class HmiColors
{
    // [INTENCJA I POWÓD DZIAŁANIA]
    // Indeksy odczytane z HMI_Palettes projektów VisiLogic (wpis 4 B: kolor BGR + numer indeksu) i potwierdzone
    // renderingiem edytora: 0 = czerwony, 5 = cyjan, 6 = biały, 7 = czarny. Pomyłka indeksu daje czerwony
    // lub cyjanowy tekst na niebieskim tle, który na fizycznym LCD V350 jest nieczytelny.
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

    /// <summary>Granatowy (RGB 0,0,207 w HMI_Palettes); natywny kolor tekstu binarytext i ColorForeTouch.</summary>
    public const int Navy = 98;
    public const int Olive = 99;
    public const int Silver = 100;
    public const int DarkGray = 102;
    public const int LightSteelBlue = 103;
    public const int ButtonBlue = 104;

    /// <summary>Domyślne tło nowego ekranu VisiLogic (#5A74A8).</summary>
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

    /// <summary>Akceptuje nazwę koloru albo indeks palety -1..255.</summary>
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

/// <summary>Czcionka z tabeli tblFonts szablonu ekranów: numer (FontCRC), wysokość komórki i szerokość znaku w pikselach.</summary>
public sealed record HmiFont(int Number, string Name, int CellHeight, int CharWidth)
{
    /// <summary>Minimalna wysokość elementu, przy której VisiLogic kompiluje tekst tą czcionką.</summary>
    public int MinElementHeight => CellHeight + 1;

    public int TextWidth(string text) => text.Length * CharWidth;
}

/// <summary>Czcionki dostępne w szablonie <c>template_hmi_buffer.udb</c> (tblFonts).</summary>
public static class HmiFonts
{
    public const int Small = 282392660;
    public const int Medium = -622071778;
    public const int MediumBold = 89352336;
    public const int Large = -76429103;
    public const int XLarge = 246995310;
    public const int ArialSmall = -1518859013;
    public const int ArialLarge = -1621546802;

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Wysokość komórki i szerokość znaku pochodzą z nagłówka FontHeader ("FT", wysokość, szerokość) w tblFonts.
    // Element niższy niż komórka + 1 px albo węższy niż liczba znaków * szerokość znaku VisiLogic rysuje jako
    // kreskowany i pomija przy kompilacji (IsCompiled = 0), więc nie trafia do sterownika.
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

    /// <summary>Akceptuje nazwę czcionki albo numer (FontCRC) istniejący w szablonie.</summary>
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

/// <summary>Kody typów elementów (kolumna <c>Type</c>) i typów zmiennych (kolumna <c>VarType</c>) tabeli HMI_Elements.</summary>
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
    public const int JumpDisplayType = 30;

    public const int ScreenWidth = 320;
    public const int ScreenHeight = 240;
    public const int MaxJumpsPerDisplay = 4;
    public const int MaxOperandAddress = 8191;
    public const int DefaultFont = HmiFonts.Small;
    public const int StorageFont = HmiFonts.MediumBold;

    /// <summary>Styl wypełnienia ramki bez kreskowania (HatchStyle 0 to kreskowanie poziome GDI).</summary>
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

/// <summary>Rodzaj szablonowego property bag (plik .bin) dołączanego do elementu zmiennej.</summary>
public enum HmiBagKind
{
    None,
    Numeric,
    Bargraph,
    Tank,
    Gauge,
    Trend,
}

/// <summary>Powiązanie elementu z operandem (tabela HMI_Operands); rola 1 = zmienna, 2 = dotyk.</summary>
public sealed record HmiOperandLink(int Type, int Address, int Purpose);

/// <summary>Płaski opis elementu ekranu: wartości domyślne odpowiadają kolumnom HMI_Elements.</summary>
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

    // [INTENCJA I POWÓD DZIAŁANIA]
    // 0 to wartość zapisywana przez VisiLogic w elementach bez dotyku; kolor ma znaczenie tylko dla przycisków.
    public int ColorForeTouch { get; init; }

    public int StrStorageOprndAddr { get; init; }

    public int StrStorageFont { get; init; }

    public HmiBagKind Bag { get; init; }

    /// <summary>Gotowy property bag (BinaryText); gdy null, a <see cref="Bag"/> != None, bag pochodzi z szablonu .bin.</summary>
    public byte[]? Binary { get; init; }

    /// <summary>Wartości liczbowe nadpisywane w szablonowym property bag (nazwa klucza → wartość).</summary>
    public IReadOnlyDictionary<string, int> BagInts { get; init; } = new Dictionary<string, int>();

    /// <summary>Wartości tekstowe nadpisywane w szablonowym property bag (nazwa klucza → tekst).</summary>
    public IReadOnlyDictionary<string, string> BagTexts { get; init; } = new Dictionary<string, string>();

    /// <summary>Teksty wyświetlane na sterowniku, które muszą zmieścić się w elemencie czcionką <see cref="FitFont"/>.</summary>
    public IReadOnlyList<string> FitTexts { get; init; } = [];

    public int FitFont { get; init; } = HmiCodes.DefaultFont;

    public IReadOnlyList<HmiOperandLink> Operands { get; init; } = [];
}

/// <summary>Skok ekranowy: dotknięcie bitu MB przełącza na ekran o podanym numerze (1-based).</summary>
public sealed record HmiJumpSpec(int TouchAddress, int TargetDisplayId);

public sealed record HmiDisplaySpec(string Name, bool IsStartUp, IReadOnlyList<HmiElementSpec> Elements, IReadOnlyList<HmiJumpSpec> Jumps);

/// <summary>Fabryka elementów: ustawia wartości domyślne właściwe dla poszczególnych kontrolek.</summary>
public static class HmiElements
{
    // [INTENCJA I POWÓD DZIAŁANIA]
    // Ramka w formacie VisiLogic: pióro 1 px, HatchStyle 99 (bez kreskowania), ColorHatch 96. Ramka z HatchStyle 0
    // i PenWidth 0 jest rysowana jako kreskowana plama bez obrysu. Wypełnienie domyślnie przezroczyste (-1).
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

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Czcionka, kolor i format zmiennej są zapisane w property bag (fontnumber, colorfore, format); szablon .bin
    // dostaje te wartości przy zapisie. storagefont musi wskazywać czcionkę istniejącą w tblFonts projektu.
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

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Wartości natywnego elementu VisiLogic: FontNumber = CRC czcionki (0 = brak czcionki, napis niewidoczny na panelu),
    // Flat3D 0, kolory kolumn = stan 0, ColorForeTouch 98 / ColorBackTouch 103. Do 2.0.0-beta.12 zapisywano
    // FontNumber 0 i Flat3D 3, co przechodziło Build All, ale nie wyświetlało tekstu.
    /// <summary>Tekst dwustanowy; <paramref name="foreOff"/> i <paramref name="backOff"/> to kolory stanu 0 (kolumny elementu).</summary>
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
        // [INTENCJA I POWÓD DZIAŁANIA]
        // Typy numeryczne (bargraph, tank, gauge, trend, numeric) zawsze wiążą operand MI; VisiLogic zapisuje
        // dla wszystkich zmiennych HatchStyle 4.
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
