using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Serialization;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.HmiDisplays;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Oczekiwany stan elementu albo ekranu HMI sprawdzany przed operacją edycji.</summary>
[Description("Oczekiwany stan elementu (albo ekranu przy rename-display) w projekcie, sprawdzany przed operacją. Wymagane co najmniej jedno pole; wartości pochodzą z polecenia inspect --section displays --display. Niezgodność przerywa cały plan kodem PRJ072, także przy --dry-run, i plik nie powstaje.")]
public sealed class HmiExpectDefinition
{
    [Description("Oczekiwany typ elementu: nazwa z inspect (rectangle, line, label, button, variable) albo rodzaj zmiennej (binary-text, numeric, gauge, trend, bargraph, tank).")]
    public string? Type { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Oczekiwany ekran elementu: Id (liczba) albo nazwa ekranu.")]
    public string? Display { get; set; }

    [Description("Oczekiwany tekst: label i button kolumna Text; tekst dwustanowy część wspólna bez końcówki ':0' i ':1' (albo txt_1); zmienna numeryczna format razem z postfiksem.")]
    public string? Text { get; set; }

    [Description("Oczekiwane dwa teksty tekstu dwustanowego dokładnie jak w property bag: [txt_1, txt_2].")]
    public List<string>? Texts { get; set; }

    [Description("Oczekiwany operand zmiennej elementu, np. 'MB 42' albo 'MI 7'.")]
    public string? Operand { get; set; }

    [Description("Oczekiwana kolumna x (Xs) elementu.")]
    public int? X { get; set; }

    [Description("Oczekiwana linia y (Ys) elementu.")]
    public int? Y { get; set; }

    [Description("Oczekiwana szerokość (Dx) elementu.")]
    public int? W { get; set; }

    [Description("Oczekiwana wysokość (Dy) elementu.")]
    public int? H { get; set; }

    [Description("Oczekiwana dotychczasowa nazwa ekranu (tylko rename-display).")]
    public string? Name { get; set; }
}

/// <summary>Pojedyncza operacja na istniejącym ekranie HMI.</summary>
[Description("Operacja edycji istniejącego ekranu HMI. Pole 'op': relabel (element + text albo texts), rebind (element + operand, opcjonalnie purpose i name), move (element + x i y), resize (element + w i h), style (element + co najmniej jedno z font, flat3D, color, background), remove (element), clone (element + x i y, opcjonalnie display, alias, touchOperand), rename-display (display + name). 'element' to HMI_Elements.ID (liczba) albo '@alias' klona utworzonego wcześniej w tym manifeście. Operacje wykonują się po kolei na stanie rosnącym; 'expect' porównuje się ze stanem projektu przed manifestem i jest wymagane dla elementów i ekranów istniejących w projekcie.")]
public sealed class HmiOperationDefinition
{
    [Description("Rodzaj operacji: relabel, rebind, move, resize, style, remove, clone albo rename-display.")]
    public string? Op { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Element docelowy: HMI_Elements.ID (liczba) albo '@alias' klona z tego manifestu.")]
    public string? Element { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Ekran: Id (liczba) albo nazwa (Pages.Description). Wymagany w rename-display; w clone opcjonalny (domyślnie ekran źródła).")]
    public string? Display { get; set; }

    [Description("Oczekiwany stan elementu albo ekranu (wymagany dla celów istniejących w projekcie, opcjonalny dla '@alias').")]
    public HmiExpectDefinition? Expect { get; set; }

    [Description("Nowy tekst (relabel): label i button kolumna Text; tekst dwustanowy tekst bazowy zapisywany jako '<tekst>:0' i '<tekst>:1' (tylko gdy obecne teksty mają taki wzorzec, w przeciwnym razie użyj 'texts').")]
    public string? Text { get; set; }

    [Description("Dwa nowe teksty tekstu dwustanowego (relabel): [stan 0, stan 1], zapisywane dokładnie.")]
    public List<string>? Texts { get; set; }

    [Description("Cel zmiany operandu (rebind): variable (domyślnie; zmienna elementu), touch (dotyk; tylko element z operandem dotyku MB) albo visible (widoczność; MB).")]
    public string? Purpose { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Nowy operand (rebind), np. 'MB 42' albo 'MI 7'. Dla purpose visible wartość 'none' usuwa operand widoczności.")]
    public string? Operand { get; set; }

    [Description("Nowa nazwa: rename-display nowa nazwa ekranu (maks. 50 znaków, unikalna); rebind opcjonalnie nowa kolumna Text elementu.")]
    public string? Name { get; set; }

    [Description("Nowa kolumna x (move, clone), liczba całkowita >= 0.")]
    public int? X { get; set; }

    [Description("Nowa linia y (move, clone), liczba całkowita >= 0.")]
    public int? Y { get; set; }

    [Description("Nowa szerokość (resize), liczba całkowita >= 1.")]
    public int? W { get; set; }

    [Description("Nowa wysokość (resize), liczba całkowita >= 1.")]
    public int? H { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Czcionka (style): nazwa z szablonu (Small, Medium, MediumBold, Large, XLarge, ArialSmall, ArialLarge) albo numer FontCRC istniejący w szablonie.")]
    public string? Font { get; set; }

    [Description("Styl ramki 3D (style): wartość kolumny Flat3D 0..3 (0 płasko).")]
    public int? Flat3D { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Kolor tekstu (style, tylko label i button): nazwa koloru z palety albo indeks -1..255.")]
    public string? Color { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Kolor tła (style, tylko label i button): nazwa koloru z palety albo indeks -1..255.")]
    public string? Background { get; set; }

    [Description("Alias klona (clone), unikalny w manifeście; potem 'element' może go wskazywać jako '@alias'. Litery, cyfry, '_' i '-'.")]
    public string? Alias { get; set; }

    [Description("Operand dotyku klona (clone), np. 'MB 120'. Wymagany, gdy element źródłowy ma operand dotyku (inaczej dwa elementy miałyby ten sam dotyk).")]
    public string? TouchOperand { get; set; }
}

/// <summary>Rodzaj operacji edycji ekranu HMI.</summary>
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

/// <summary>Cel zmiany operandu elementu (<c>HMI_Operands.OprndPurpose</c> 1, 2 albo 5).</summary>
public enum HmiRebindPurpose
{
    Variable,
    Touch,
    Visible,
}

/// <summary>Operand HMI: kod typu (<c>OprndType</c>) i adres.</summary>
public sealed record HmiOperandValue(int Type, int Address);

/// <summary>Zwalidowane oczekiwania wobec elementu albo ekranu; pole null = bez kontroli.</summary>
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

/// <summary>Zwalidowana operacja edycji ekranu HMI; użyte pola zależą od <see cref="Op"/>.</summary>
/// <param name="Index">Numer operacji (od 1) do lokalizacji komunikatów.</param>
/// <param name="ElementId">HMI_Elements.ID celu (null przy alias albo rename-display).</param>
/// <param name="ElementAlias">Alias klona wskazany jako element (bez '@').</param>
/// <param name="ClearOperand">rebind visible z wartością 'none': usunięcie operandu widoczności.</param>
/// <param name="Alias">clone: alias nowego elementu.</param>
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

/// <summary>Walidacja składniowa operacji edycji ekranów (<c>displays.operations</c>); stan projektu ocenia planer.</summary>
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
            errors.Add("displays", "'operations' nie może być pustą listą");
            return result;
        }

        var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < entries.Count; i++)
        {
            var location = $"displays, operacja {i + 1}";
            if (entries[i] is null)
            {
                errors.Add(location, "pusta pozycja");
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
            errors.Add(location, $"nieznana operacja 'op' '{entry.Op}' (dozwolone: {string.Join(", ", Operations)})");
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
            errors.Add(location, "pole 'expect' jest wymagane dla elementu albo ekranu istniejącego w projekcie");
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
                    errors.Add(location, "relabel wymaga dokładnie jednego z pól 'text' albo 'texts'");
                }

                if (texts is not null && texts.Count != 2)
                {
                    errors.Add(location, "pole 'texts' musi mieć dokładnie dwa teksty: stan 0 i stan 1");
                }

                break;
            case HmiOp.Rebind:
                if (operand is null && !clear)
                {
                    errors.Add(location, "rebind wymaga pola 'operand' (np. 'MB 42'; dla purpose visible także 'none')");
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
                    errors.Add(location, "style wymaga co najmniej jednego z pól 'font', 'flat3D', 'color', 'background'");
                }

                if (entry.Flat3D is { } flat && (flat < 0 || flat > MaxFlat3D))
                {
                    errors.Add(location, $"'flat3D' musi być w zakresie 0..{MaxFlat3D}");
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
                    errors.Add(location, "rename-display wymaga pola 'display'");
                }

                if (string.IsNullOrEmpty(newName))
                {
                    errors.Add(location, "rename-display wymaga niepustego pola 'name'");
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
            errors.Add(location, "brak pola 'element' (HMI_Elements.ID albo '@alias')");
            return (null, null);
        }

        if (text[0] == '@')
        {
            var alias = text[1..];
            if (!IsAlias(alias))
            {
                errors.Add(location, $"alias '{text}' jest niepoprawny (litery, cyfry, '_' i '-')");
                return (null, null);
            }

            return (null, alias);
        }

        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id >= 1)
        {
            return (id, null);
        }

        errors.Add(location, $"'element' '{text}' musi być liczbą >= 1 (HMI_Elements.ID) albo '@alias'");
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
            errors.Add(location, $"alias '{trimmed}' jest niepoprawny (litery, cyfry, '_' i '-', maks. 32 znaki)");
        }
        else if (!aliases.Add(trimmed))
        {
            errors.Add(location, $"alias '{trimmed}' powtarza się w manifeście");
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
            errors.Add(location, $"expect.type '{expect.Type}' jest nieznany (dozwolone: {string.Join(", ", ExpectTypes.Order(StringComparer.Ordinal))})");
        }

        if (expect.Texts is not null && expect.Texts.Count != 2)
        {
            errors.Add(location, "expect.texts musi mieć dokładnie dwa teksty: txt_1 i txt_2");
        }

        var operand = string.IsNullOrWhiteSpace(expect.Operand) ? null : ParseOperand(expect.Operand, "expect.operand", location, errors);
        var display = string.IsNullOrWhiteSpace(expect.Display) ? null : expect.Display.Trim();
        var result = new ResolvedHmiExpect(type, display, expect.Text, expect.Texts?.ToList(), operand, expect.X, expect.Y, expect.W, expect.H, expect.Name);
        if (type is null && display is null && expect.Text is null && expect.Texts is null && operand is null
            && expect.X is null && expect.Y is null && expect.W is null && expect.H is null && expect.Name is null)
        {
            errors.Add(location, "pole 'expect' musi zawierać co najmniej jedną wartość");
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
            errors.Add(location, "pole 'purpose' dotyczy tylko operacji rebind");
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
                errors.Add(location, $"'purpose' '{purpose}' jest nieznany (dozwolone: variable, touch, visible)");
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
            errors.Add(location, $"'{field}' '{text}' jest niepoprawny (oczekiwano np. 'MB 42', typ: {string.Join(", ", HmiCodes.OperandTypeNames)}, adres 0..{HmiCodes.MaxOperandAddress})");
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

        errors.Add(location, $"'font' '{font}' jest nieznany (dozwolone: {string.Join(", ", HmiFonts.KnownNames)} albo numer czcionki z szablonu)");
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

        errors.Add(location, $"'{field}' '{color}' jest nieznany (nazwa koloru: {string.Join(", ", HmiColors.KnownNames)} albo indeks -1..255)");
        return null;
    }

    private static void RequireNonNegative(int? value, string field, string location, DefinitionErrors errors)
    {
        if (value is null or < 0)
        {
            errors.Add(location, $"pole '{field}' jest wymagane i musi być liczbą >= 0");
        }
    }

    private static void RequirePositive(int? value, string field, string location, DefinitionErrors errors)
    {
        if (value is null or < 1)
        {
            errors.Add(location, $"pole '{field}' jest wymagane i musi być liczbą >= 1");
        }
    }
}
