using System.ComponentModel;
using System.Text.Json.Serialization;
using VisiLogicGenerators.Core.Common;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <summary>Element ekranu w pliku JSON; znaczenie pól zależy od <c>type</c>.</summary>
[Description("Element ekranu HMI; znaczenie pól zależy od 'type'. Kolor to nazwa (Red, Green, Blue, Yellow, Magenta, Cyan, White, Black, Gray, SteelBlue, ButtonRed, ButtonGreen, Navy, Olive, Silver, LightGray, DarkGray, LightSteelBlue, ButtonBlue, Transparent) albo indeks palety -1..255.")]
public sealed class HmiElementDefinition
{
    /// <summary>rectangle, line, label, button, numeric, bargraph, tank, gauge, trend, binarytext.</summary>
    [Description("Typ elementu: rectangle, line, label, button, numeric, bargraph, tank, gauge, trend, binarytext.")]
    public string? Type { get; set; }

    [Description("Współrzędna X lewego górnego rogu w pikselach (wymagana); element musi mieścić się w ekranie (pole 'screen', domyślnie 320x240).")]
    public int? X { get; set; }

    [Description("Współrzędna Y lewego górnego rogu w pikselach (wymagana); element musi mieścić się w ekranie (pole 'screen', domyślnie 320x240).")]
    public int? Y { get; set; }

    [Description("Szerokość w pikselach (domyślnie 0); min. 1, dla line min. 0. Tekst wymaga liczby znaków x szerokość znaku czcionki + 2 px (przycisk + 4 px).")]
    public int? Width { get; set; }

    [Description("Wysokość w pikselach (domyślnie 0); min. 1, dla line min. 0. Elementy z tekstem wymagają wysokości >= komórka czcionki + 1 px.")]
    public int? Height { get; set; }

    [Description("Tekst elementu (label, button; opis dla numeric, bargraph, tank, gauge, trend); maks. 255 znaków.")]
    public string? Text { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Kolor tekstu lub linii. Domyślnie: label Black, button White, numeric White, line Black; binarytext nie używa (kolory w colorOff/colorOn).")]
    public string? Color { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Kolor tła. Domyślnie: label LightSteelBlue, button ButtonBlue, numeric Black; binarytext nie używa (kolory w backgroundOff/backgroundOn).")]
    public string? Background { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("rectangle: kolor ramki; domyślnie Black.")]
    public string? Border { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("rectangle: kolor wypełnienia; domyślnie Transparent (bez wypełnienia).")]
    public string? Fill { get; set; }

    [Description("Adres operandu 0..8191. Wymagane dla button (bit MB), numeric, bargraph, tank, gauge, trend i binarytext.")]
    public int? Operand { get; set; }

    [Description("Typ operandu: MB (domyślnie), SB, MI, SI, ML, SL, MF, SF, I, O, T, C, MDW; bez względu na wielkość liter.")]
    public string? OperandType { get; set; }

    [Description("numeric: czy operator może wpisać wartość z klawiatury ekranowej; domyślnie false.")]
    public bool Keypad { get; set; }

    [Description("label: parametr Flat3D etykiety (liczba całkowita przekazywana do elementu); domyślnie 0.")]
    public int? Flat3D { get; set; }

    /// <summary>Nazwa czcionki (Small, Medium, MediumBold, Large, XLarge, ArialSmall, ArialLarge) albo jej numer z tblFonts.</summary>
    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Czcionka (label, button, numeric, binarytext): Small (domyślnie; komórka 13 px, 6 px na znak), Medium (16/7), MediumBold (16/8), Large (20/9), XLarge (24/11), ArialSmall (14/6), ArialLarge (22/11) albo numer z tblFonts szablonu.")]
    public string? Font { get; set; }

    /// <summary>Format zmiennej liczbowej w notacji VisiLogic, np. <c>9999</c> albo <c>999.9</c>.</summary>
    [Description("numeric: format liczby; same cyfry '9' z opcjonalną jedną kropką, maks. 10 znaków, np. 9999 (domyślnie) lub 999.9.")]
    public string? Format { get; set; }

    /// <summary>Tekst za wartością zmiennej liczbowej, np. jednostka.</summary>
    [Description("numeric: tekst za wartością, np. jednostka ' %'; domyślnie pusty.")]
    public string? Postfix { get; set; }

    [Description("binarytext: tekst wyświetlany przy wartości 0; domyślnie pusty.")]
    public string? TextOff { get; set; }

    [Description("binarytext: tekst wyświetlany przy wartości 1; domyślnie pusty.")]
    public string? TextOn { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("binarytext: kolor tekstu przy wartości 0 (także kolor elementu w edytorze); domyślnie Navy (98).")]
    public string? ColorOff { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("binarytext: kolor tła przy wartości 0 (także kolor elementu w edytorze); domyślnie LightSteelBlue (103).")]
    public string? BackgroundOff { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("binarytext: kolor tekstu przy wartości 1; domyślnie Navy (98).")]
    public string? ColorOn { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("binarytext: kolor tła przy wartości 1; domyślnie LightSteelBlue (103).")]
    public string? BackgroundOn { get; set; }

    /// <summary>Nazwa trendu z sekcji <c>trends</c> manifestu; czytana tylko przez <c>vlgen project</c>.</summary>
    [Description("Nazwa trendu z sekcji trends manifestu (tylko vlgen project, typ trend).")]
    public string? Trend { get; set; }
}

/// <summary>Skok między ekranami wywoływany bitem MB.</summary>
[Description("Skok do innego ekranu; wymaga na tym samym ekranie przycisku z tym samym bitem MB.")]
public sealed class HmiJumpDefinition
{
    /// <summary>Adres bitu MB, którego ustawienie wywołuje skok.</summary>
    [Description("Adres bitu MB 0..8191, którego ustawienie wywołuje skok (wymagany).")]
    public int? Touch { get; set; }

    /// <summary>Numer ekranu docelowego (1 = pierwszy ekran w pliku).</summary>
    [Description("Numer ekranu docelowego, 1 = pierwszy ekran w pliku (wymagany).")]
    public int? Target { get; set; }
}

/// <summary>Ekran HMI: nazwa, elementy i skoki.</summary>
[Description("Ekran HMI: nazwa, znacznik ekranu startowego, elementy i skoki.")]
public sealed class HmiScreenDefinition
{
    [Description("Nazwa ekranu (wymagana, unikalna bez względu na wielkość liter, maks. 255 znaków).")]
    public string? Name { get; set; }

    [Description("Czy to ekran startowy; tylko jeden ekran w pliku może mieć true. Domyślnie false. W poleceniu project --template przejmuje pusty ekran startowy szablonu (szablon z elementami na ekranie startowym: błąd PRJ034); w --base jest niedozwolony (PRJ032).")]
    public bool Startup { get; set; }

    [Description("Elementy ekranu (opcjonalne).")]
    public List<HmiElementDefinition>? Elements { get; set; }

    [Description("Skoki do innych ekranów; maks. 4 na ekran (V350).")]
    public List<HmiJumpDefinition>? Jumps { get; set; }
}

/// <summary>Plik wejściowy JSON generatora ekranów: <c>{"screen":"320x240","displays":[{"name":"1_Przeglad","startup":true,"elements":[...],"jumps":[...]}]}</c>.</summary>
[Description("Plik wejściowy generatora ekranów HMI (.vld); rozdzielczość w polu 'screen' (domyślnie 320x240).")]
public sealed class HmiDisplayDefinition
{
    [Description("Rozdzielczość panelu 'SZERxWYS' (opcjonalna, domyślnie 320x240): 320x240 (V350, V560, V570, SM35, V-Color), 480x272 (V430, SM43), 800x480 (V700, SM70), 800x600 (V1040, V1210). Elementy muszą mieścić się w tym ekranie; w poleceniu project rozdzielczość musi odpowiadać modelowi sterownika.")]
    public string? Screen { get; set; }

    /// <summary>Czy plik podaje rozdzielczość (pole <c>screen</c> niepuste).</summary>
    [JsonIgnore]
    public bool HasScreen => !string.IsNullOrWhiteSpace(Screen);

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Brak lub niepoprawna rozdzielczość daje 320x240; błąd nieznanej wartości zgłasza dopiero Resolve.
    /// <summary>Rozdzielczość używana do walidacji: z pola <c>screen</c> albo domyślna.</summary>
    [JsonIgnore]
    public HmiScreen EffectiveScreen => HmiScreen.TryParse(Screen, out var parsed) ? parsed : HmiScreen.Default;

    [Description("Niepusta lista ekranów; numery ekranów (dla skoków) liczone od 1 w kolejności listy.")]
    public List<HmiScreenDefinition>? Displays { get; set; }

    public static HmiDisplayDefinition Load(string path) => DefinitionJson.Load<HmiDisplayDefinition>(path);

    public static HmiDisplayDefinition Parse(string json) => DefinitionJson.Parse<HmiDisplayDefinition>(json, "display");

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Wszystkie błędy (typ, kolor, adres, geometria, skoki) są zbierane i zgłaszane razem z numerem ekranu i elementu.
    public IReadOnlyList<HmiDisplaySpec> Resolve(string source = "display")
    {
        var errors = new DefinitionErrors();
        var specs = new List<HmiDisplaySpec>();

        if (HasScreen && !HmiScreen.TryParse(Screen, out _))
        {
            errors.Add("screen", $"nieznana rozdzielczość '{Screen}' ({HmiScreen.KnownText})");
        }

        if (Displays is null || Displays.Count == 0)
        {
            errors.Add("displays", "brak ekranów (oczekiwano niepustej tablicy 'displays')");
        }
        else
        {
            for (var d = 0; d < Displays.Count; d++)
            {
                specs.Add(ResolveScreen(Displays[d], $"ekran {d + 1}", errors));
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
            errors.Add(place, "pusty ekran");
            return new HmiDisplaySpec(string.Empty, false, [], []);
        }

        var elements = new List<HmiElementSpec>();
        for (var e = 0; e < (screen.Elements?.Count ?? 0); e++)
        {
            var element = ResolveElement(screen.Elements![e], $"{place}, element {e + 1}", errors);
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
                errors.Add($"{place}, skok {j + 1}", "wymagane pola 'touch' i 'target'");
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
            errors.Add(place, "pusty element");
            return null;
        }

        var type = definition.Type?.Trim().ToLowerInvariant();
        if (definition.X is null || definition.Y is null)
        {
            errors.Add(place, "wymagane pola 'x' i 'y'");
            return null;
        }

        int x = definition.X.Value, y = definition.Y.Value;
        var w = definition.Width ?? 0;
        var h = definition.Height ?? 0;
        var text = definition.Text ?? string.Empty;

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Domyślne kolory odpowiadają elementom tworzonym w VisiLogic i dają kontrast na LCD V350: czarny tekst na
        // jasnym tle (etykiety), biały na niebieskim (przyciski), biały na czarnym (zmienne liczbowe).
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
                errors.Add(place, $"nieznany typ elementu '{definition.Type}' (rectangle, line, label, button, numeric, bargraph, tank, gauge, trend, binarytext)");
                return null;
        }
    }

    // [ARCHITEKTURA I ADR]
    // Domyślne kolory obu stanów to neutralne 98/103 (granatowy tekst na tle panelu; decyzja użytkownika 19.12.2026).
    // Wyróżnienie stanu (np. 7/97 dla „aktywne”) podaje się jawnie w colorOn/backgroundOn albo colorOff/backgroundOff.
    // Kolory kolumn elementu są kolorami stanu 0, więc pola color/background nie mają tu znaczenia i są odrzucane.
    private static HmiElementSpec? ResolveBinaryText(HmiElementDefinition d, int x, int y, int w, int h, string place, DefinitionErrors errors)
    {
        var operand = Operand(d, place, errors, required: true);
        var off = Colors(d.ColorOff, HmiColors.Navy, d.BackgroundOff, HmiColors.LightSteelBlue, place, errors);
        var on = Colors(d.ColorOn, HmiColors.Navy, d.BackgroundOn, HmiColors.LightSteelBlue, place, errors);
        var font = Font(d, place, errors);
        if (d.Color is not null || d.Background is not null)
        {
            errors.Add(place, "binarytext: pola 'color' i 'background' nie są używane (kolory elementu = stan 0); użyj colorOff/backgroundOff i colorOn/backgroundOn");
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

        errors.Add(place, $"nieznana czcionka '{d.Font}' ({string.Join(", ", HmiFonts.KnownNames)} lub numer z tblFonts szablonu)");
        return null;
    }

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Format to cyfry '9' z opcjonalną jedną kropką dziesiętną; liczba cyfr ogranicza wyświetlaną wartość
    // (format "99" pokazuje najwyżej dwie cyfry, więc temperatura 120 byłaby obcięta).
    private static string? NumericFormat(string? format, string place, DefinitionErrors errors)
    {
        if (format is null)
        {
            return HmiCodes.DefaultNumericFormat;
        }

        var trimmed = format.Trim();
        var parts = trimmed.Split('.');
        if (trimmed.Length is 0 or > 10 || parts.Length > 2 || parts.Any(p => p.Length == 0 || p.Any(ch => ch != '9')))
        {
            errors.Add(place, $"niepoprawny format '{format}' (cyfry 9 i opcjonalnie jedna kropka, np. 9999 lub 999.9, maks. 10 znaków)");
            return null;
        }

        return trimmed;
    }

    private static (int Type, int Address)? Operand(HmiElementDefinition d, string place, DefinitionErrors errors, bool required)
    {
        if (d.Operand is null)
        {
            if (required)
            {
                errors.Add(place, "wymagane pole 'operand'");
                return null;
            }

            return (HmiCodes.OperandMb, -1);
        }

        var typeName = d.OperandType ?? "MB";
        if (!HmiCodes.TryGetOperandType(typeName, out var code))
        {
            errors.Add(place, $"nieznany typ operandu '{typeName}' ({string.Join(", ", HmiCodes.OperandTypeNames)})");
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
            errors.Add(place, $"nieznany kolor '{fore}' ({string.Join(", ", HmiColors.KnownNames)} lub -1..255)");
            ok = false;
        }

        if (back is not null && !HmiColors.TryParse(back, out backColor))
        {
            errors.Add(place, $"nieznany kolor '{back}' ({string.Join(", ", HmiColors.KnownNames)} lub -1..255)");
            ok = false;
        }

        return ok ? (foreColor, backColor) : null;
    }
}
