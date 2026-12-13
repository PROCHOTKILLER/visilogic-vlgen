using VisiLogicGenerators.Core.Common;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <param name="ReplacesExisting">Ekran przejmuje istniejącą pustą stronę (Id i Guid strony szablonu): writer aktualizuje wiersze zamiast je wstawiać.</param>
public sealed record PlannedDisplay(int Id, string Name, bool IsStartUp, int ModuleId, int ColorBack, int Guid, bool ReplacesExisting = false);

public sealed record PlannedHmiElement(int Id, int DisplayId, int Guid, int OrderIndex, HmiElementSpec Spec);

public sealed record PlannedHmiOperand(int ElementId, int Type, int Address, int Purpose);

public sealed record PlannedJump(int PageNum, int JumpType, int JumpOpType, int JumpOpAddress, int DispOpType, int DispOpAddress);

public sealed record HmiPlan(
    IReadOnlyList<PlannedDisplay> Displays,
    IReadOnlyList<PlannedHmiElement> Elements,
    IReadOnlyList<PlannedHmiOperand> Operands,
    IReadOnlyList<PlannedJump> Jumps);

/// <summary>Czyste planowanie ekranów: numeracja, GUID-y, skoki i walidacja; bez dostępu do bazy Jet.</summary>
public static class HmiPlanner
{
    public const int MaxTextLength = 255;

    // [INTENCJA I POWÓD DZIAŁANIA]
    // ID ekranu = indeks + 1, GUID ekranu = 10 * ID, GUID elementu = 100 * ID ekranu + numer w ekranie,
    // ID elementów globalne i rosnące. Ekran startowy ma ModuleID 1, pozostałe 2.
    public static HmiPlan Plan(IReadOnlyList<HmiDisplaySpec> displays, HmiScreen? screen = null)
    {
        ArgumentNullException.ThrowIfNull(displays);
        var errors = new DefinitionErrors();
        Validate(displays, errors, screen);
        errors.ThrowIfAny("ekrany HMI");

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
                jumps.Add(new PlannedJump(id, j + 1, HmiCodes.OperandMb, jump.TouchAddress, HmiCodes.JumpDisplayType, jump.TargetDisplayId));
            }
        }

        return new HmiPlan(plannedDisplays, elements, operands, jumps);
    }

    public static void Validate(IReadOnlyList<HmiDisplaySpec> displays, DefinitionErrors errors, HmiScreen? screen = null)
    {
        ArgumentNullException.ThrowIfNull(displays);
        ArgumentNullException.ThrowIfNull(errors);
        var effectiveScreen = screen ?? HmiScreen.Default;

        if (displays.Count == 0)
        {
            errors.Add("displays", "brak ekranów");
            return;
        }

        if (displays.Count(d => d.IsStartUp) > 1)
        {
            errors.Add("displays", "tylko jeden ekran może być startowy");
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var d = 0; d < displays.Count; d++)
        {
            var display = displays[d];
            var place = $"ekran {d + 1}";
            if (string.IsNullOrWhiteSpace(display.Name) || display.Name.Length > MaxTextLength)
            {
                errors.Add(place, "brak nazwy ekranu albo nazwa dłuższa niż 255 znaków");
            }
            else if (!names.Add(display.Name))
            {
                errors.Add(place, $"nazwa '{display.Name}' powtarza się");
            }

            if (display.Jumps.Count > HmiCodes.MaxJumpsPerDisplay)
            {
                errors.Add(place, $"{display.Jumps.Count} skoków; V350 obsługuje maksymalnie {HmiCodes.MaxJumpsPerDisplay} na ekran");
            }

            // [INTENCJA I POWÓD DZIAŁANIA]
            // Skok reaguje na bit MB; bez przycisku z tym bitem na tym samym ekranie operator nie ma jak go wywołać.
            var buttonBits = display.Elements.Where(e => e.Type == HmiCodes.Button && e.TouchOprndAddr >= 0).Select(e => e.TouchOprndAddr).ToHashSet();
            foreach (var jump in display.Jumps)
            {
                if (jump.TouchAddress is < 0 or > HmiCodes.MaxOperandAddress)
                {
                    errors.Add(place, $"adres MB skoku {jump.TouchAddress} poza zakresem 0..{HmiCodes.MaxOperandAddress}");
                }
                else if (!buttonBits.Contains(jump.TouchAddress))
                {
                    errors.Add(place, $"skok z bitu MB {jump.TouchAddress} nie ma na tym ekranie przycisku z tym operandem");
                }

                if (jump.TargetDisplayId < 1 || jump.TargetDisplayId > displays.Count)
                {
                    errors.Add(place, $"skok do nieistniejącego ekranu {jump.TargetDisplayId} (dostępne 1..{displays.Count})");
                }
            }

            for (var e = 0; e < display.Elements.Count; e++)
            {
                ValidateElement(display.Elements[e], $"{place}, element {e + 1}", errors, effectiveScreen);
            }
        }
    }

    private static void ValidateElement(HmiElementSpec element, string place, DefinitionErrors errors, HmiScreen screen)
    {
        var minSize = element.Type == HmiCodes.Line ? 0 : 1;
        if (element.Dx < minSize || element.Dy < minSize)
        {
            errors.Add(place, $"niepoprawny rozmiar {element.Dx}x{element.Dy}");
        }

        if (!screen.Contains(element.Xs, element.Ys, element.Dx, element.Dy))
        {
            errors.Add(place, $"element poza ekranem {screen}: x={element.Xs}, y={element.Ys}, szer.={element.Dx}, wys.={element.Dy}");
        }

        if (element.Text.Length > MaxTextLength)
        {
            errors.Add(place, "tekst dłuższy niż 255 znaków");
        }

        foreach (var operand in element.Operands)
        {
            if (operand.Address is < 0 or > HmiCodes.MaxOperandAddress)
            {
                errors.Add(place, $"adres operandu {operand.Address} poza zakresem 0..{HmiCodes.MaxOperandAddress}");
            }
        }

        if (element.Type == HmiCodes.Button && element.TouchOprndAddr < 0)
        {
            errors.Add(place, $"przycisk '{element.Text}' bez operandu dotyku MB (pole 'operand'); na sterowniku nie wykona żadnej akcji");
        }

        if (element.Type == HmiCodes.Label && element.ColorBack != HmiColors.Transparent && element.ColorFore == element.ColorBack)
        {
            errors.Add(place, $"tekst '{element.Text}' ma ten sam kolor co tło ({element.ColorFore}) i jest niewidoczny");
        }

        ValidateTextFit(element, place, errors);
    }

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // VisiLogic nie kompiluje elementu, w którym tekst nie mieści się w polu (rysuje go kreskowanego), więc element
    // nie trafia do sterownika mimo poprawnego importu. Margines: 2 px dla etykiet i zmiennych, 4 px dla ramki 3D przycisku.
    private static void ValidateTextFit(HmiElementSpec element, string place, DefinitionErrors errors)
    {
        if (element.FitTexts.Count == 0)
        {
            return;
        }

        if (!HmiFonts.TryGet(element.FitFont, out var font))
        {
            errors.Add(place, $"czcionka {element.FitFont} nie istnieje w szablonie ekranów ({string.Join(", ", HmiFonts.KnownNames)})");
            return;
        }

        if (element.Dy < font.MinElementHeight)
        {
            errors.Add(place, $"wysokość {element.Dy} px za mała dla czcionki {font.Name} (minimum {font.MinElementHeight} px); VisiLogic nie skompiluje elementu");
        }

        var margin = element.Type == HmiCodes.Button ? 4 : 2;
        foreach (var text in element.FitTexts.Where(t => t.Length > 0))
        {
            var needed = font.TextWidth(text) + margin;
            if (needed > element.Dx)
            {
                errors.Add(place, $"tekst '{text}' wymaga ok. {needed} px szerokości czcionką {font.Name}, element ma {element.Dx} px; skróć tekst, poszerz element lub zmień czcionkę");
            }
        }
    }
}
