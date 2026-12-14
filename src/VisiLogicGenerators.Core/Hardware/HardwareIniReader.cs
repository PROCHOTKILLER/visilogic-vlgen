using System.Globalization;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Core.Hardware;

/// <summary>Problem zgłoszony przez parser albo katalog sprzętu: waga, stały kod HWCnnn, komunikat i plik źródłowy.</summary>
public sealed record HardwareProblem(ToolIssueSeverity Severity, string Code, string Message, string? File = null);

/// <summary>Wynik parsowania jednego pliku ini: element (null, gdy nie da się go zbudować) i zgłoszone problemy.</summary>
public sealed record HardwareParseResult(HardwareElement? Element, IReadOnlyList<HardwareProblem> Problems);

/// <summary>
/// Parser pliku <c>HW Cfg\*.ini</c> z VisiLogic (sekcje <c>Details of Element</c>, <c>Details of Memory Linked IO n</c>,
/// <c>Details of Operand n k</c>). Działa na tekście, więc testy podają go bez plików.
/// </summary>
public static class HardwareIniReader
{
    private const string ElementSection = "Details of Element";
    private const string MemoryLinkedPrefix = "Details of Memory Linked IO";
    private const string OperandPrefix = "Details of Operand";

    /// <summary>Parsuje tekst ini (ASCII; plik czytaj jako <c>Encoding.Latin1</c>).</summary>
    /// <param name="text">Zawartość pliku.</param>
    /// <param name="sourceName">Nazwa źródła (zwykle nazwa pliku), zapisywana w elemencie i w problemach.</param>
    /// <remarks>
    /// [INTENCJA I POWÓD DZIAŁANIA]
    /// Sekcje mogą być wcięte tabulatorami, linie zaczynające się od <c>;</c> są komentarzami, a klucze nie rozróżniają wielkości liter.
    /// Liczba sekcji operandów może być mniejsza niż <c>OperandsCount</c> (np. wyjścia analogowe), więc to nie jest błąd.
    /// [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    /// Nagłówek bez zamykającego <c>]</c> (w plikach V130-33-TR20 i V350-35-TR20 dostawcy) jest przyjmowany z informacją (Info),
    /// bo pominięcie go dopisałoby klucze następnej sekcji do poprzedniej. Nieparsowalna liczba daje problem i wartość 0.
    /// </remarks>
    public static HardwareParseResult Parse(string text, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(sourceName);

        var context = new ParseContext(sourceName);
        var lineNumber = 0;
        Dictionary<string, string>? current = null;
        foreach (var rawLine in text.Split('\n'))
        {
            lineNumber++;
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] == ';')
            {
                continue;
            }

            if (line[0] == '[')
            {
                current = OpenSection(line, lineNumber, context);
                continue;
            }

            var separator = line.IndexOf('=');
            if (separator <= 0)
            {
                context.Warn($"linia {lineNumber}: oczekiwano 'klucz=wartość', pominięto '{line}'");
                continue;
            }

            if (current is null)
            {
                context.Warn($"linia {lineNumber}: wartość poza sekcją, pominięto '{line}'");
                continue;
            }

            current[line[..separator].Trim()] = line[(separator + 1)..].Trim();
        }

        return Build(context);
    }

    /// <summary>Rodzaj elementu dla surowego <c>GeneralType</c>.</summary>
    public static HardwareElementKind ElementKindOf(int generalType) => generalType switch
    {
        1 => HardwareElementKind.Unit,
        2 => HardwareElementKind.IoConfiguration,
        3 => HardwareElementKind.ExpansionModule,
        5 => HardwareElementKind.IntegratedUnit,
        7 => HardwareElementKind.Umi,
        _ => HardwareElementKind.Unknown,
    };

    /// <summary>Rodzaj Memory Linked IO dla surowego <c>GeneralType</c> (znaczenia 6, 9 i 11 wstępne).</summary>
    public static HardwareIoKind IoKindOf(int generalType) => generalType switch
    {
        3 => HardwareIoKind.AnalogInput,
        4 => HardwareIoKind.AnalogOutput,
        5 => HardwareIoKind.HighSpeedInput,
        6 => HardwareIoKind.Temperature,
        7 => HardwareIoKind.CounterReload,
        8 => HardwareIoKind.Pwm,
        9 => HardwareIoKind.LoadCell,
        11 => HardwareIoKind.FastOutput,
        _ => HardwareIoKind.Unknown,
    };

    private static Dictionary<string, string> OpenSection(string line, int lineNumber, ParseContext context)
    {
        var inner = line[1..];
        if (inner.EndsWith(']'))
        {
            inner = inner[..^1];
        }
        else
        {
            context.Note($"linia {lineNumber}: nagłówek sekcji bez zamykającego ']' ('{line}'), przyjęto '{inner.Trim()}'");
        }

        inner = inner.Trim();
        if (string.Equals(inner, ElementSection, StringComparison.OrdinalIgnoreCase))
        {
            return context.ElementValues;
        }

        var memoryLinked = ParseIndices(inner, MemoryLinkedPrefix, 1);
        if (memoryLinked is not null)
        {
            var section = new SectionData(memoryLinked[0], 0);
            context.MemoryLinked.Add(section);
            return section.Values;
        }

        var operand = ParseIndices(inner, OperandPrefix, 2);
        if (operand is not null)
        {
            var section = new SectionData(operand[0], operand[1]);
            context.Operands.Add(section);
            return section.Values;
        }

        context.Warn($"linia {lineNumber}: nieznana sekcja '{inner}', jej wartości pominięto");
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Liczby z nazwy sekcji po prefiksie albo null, gdy nazwa nie pasuje do wzorca.</summary>
    private static int[]? ParseIndices(string name, string prefix, int count)
    {
        if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var parts = name[prefix.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != count)
        {
            return null;
        }

        var numbers = new int[count];
        for (var i = 0; i < count; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
            {
                return null;
            }
        }

        return numbers;
    }

    private static HardwareParseResult Build(ParseContext context)
    {
        var values = context.ElementValues;
        var model = ReadText(values, "ElementModel");
        if (model.Length == 0)
        {
            context.Warn("brak klucza ElementModel w sekcji 'Details of Element'; plik pominięto");
            return new HardwareParseResult(null, context.Problems);
        }

        if (!values.ContainsKey("GeneralType"))
        {
            context.Warn($"element {model}: brak klucza GeneralType, rodzaj nieznany");
        }

        var elementContext = $"element {model}";
        var generalType = ReadInt(values, "GeneralType", elementContext, context);
        var memoryLinked = BuildMemoryLinked(context);

        var element = new HardwareElement(
            context.SourceName,
            ReadInt(values, "VesionNumber", elementContext, context),
            generalType,
            ElementKindOf(generalType),
            model,
            ReadInt(values, "ExpansionsPort", elementContext, context),
            ReadInt(values, "InternalAdapter", elementContext, context),
            ReadInt(values, "DigitalInputsCount", elementContext, context),
            ReadText(values, "DigitalInputsPNPStatus"),
            ReadInt(values, "DigitalOutputsCount", elementContext, context),
            ReadText(values, "DigitalOutputsPNPStatus"),
            ReadText(values, "Description"),
            ReadInt(values, "MemoryLinkedIOsCount", elementContext, context),
            ReadInt(values, "PanelVersion", elementContext, context),
            ReadText(values, "CompileIOType"),
            ReadInt(values, "NeedsUnits", elementContext, context) != 0,
            ReadInt(values, "NeedsFilter", elementContext, context) != 0,
            ReadInt(values, "NeedsPNP", elementContext, context) != 0,
            ReadInt(values, "PanelFamily", elementContext, context),
            ReadText(values, "Caption"),
            ReadText(values, "ValidImmediateInputs"),
            ReadText(values, "ValidImmediateOutputs"),
            memoryLinked);
        return new HardwareParseResult(element, context.Problems);
    }

    private static HardwareMemoryLinkedIo[] BuildMemoryLinked(ParseContext context)
    {
        var result = new List<HardwareMemoryLinkedIo>(context.MemoryLinked.Count);
        var knownIndices = new HashSet<int>();
        foreach (var section in context.MemoryLinked)
        {
            knownIndices.Add(section.Index);
            var sectionContext = $"Memory Linked IO {section.Index}";
            var values = section.Values;
            var generalType = ReadInt(values, "GeneralType", sectionContext, context);
            var operands = context.Operands
                .Where(o => o.Index == section.Index)
                .OrderBy(o => o.Slot)
                .Select(o => BuildOperand(o, context))
                .ToArray();

            result.Add(new HardwareMemoryLinkedIo(
                section.Index,
                ReadInt(values, "IOGeneralIndex", sectionContext, context),
                generalType,
                IoKindOf(generalType),
                ReadInt(values, "IOIndexForType", sectionContext, context),
                ReadIntList(values, "AvailableOptions", sectionContext, context),
                ReadInt(values, "OperandsCount", sectionContext, context),
                ReadInt(values, "DestOperand", sectionContext, context),
                operands));
        }

        foreach (var orphan in context.Operands.Where(o => !knownIndices.Contains(o.Index)))
        {
            context.Warn($"sekcja operandu {orphan.Index} {orphan.Slot} nie ma odpowiadającej sekcji Memory Linked IO {orphan.Index}");
        }

        return [.. result];
    }

    private static HardwareOperandSlot BuildOperand(SectionData section, ParseContext context)
    {
        var sectionContext = $"Operand {section.Index} {section.Slot}";
        return new HardwareOperandSlot(
            section.Slot,
            ReadInt(section.Values, "OperandType", sectionContext, context),
            ReadIntList(section.Values, "OperandEnableTypes", sectionContext, context),
            ReadInt(section.Values, "OperandCaptionType", sectionContext, context));
    }

    private static string ReadText(Dictionary<string, string> values, string key) =>
        values.TryGetValue(key, out var text) ? text : string.Empty;

    private static int ReadInt(Dictionary<string, string> values, string key, string where, ParseContext context)
    {
        if (!values.TryGetValue(key, out var text) || text.Length == 0)
        {
            return 0;
        }

        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            return number;
        }

        context.Warn($"{where}: wartość '{text}' klucza {key} nie jest liczbą całkowitą, przyjęto 0");
        return 0;
    }

    private static int[] ReadIntList(Dictionary<string, string> values, string key, string where, ParseContext context)
    {
        if (!values.TryGetValue(key, out var text) || text.Length == 0)
        {
            return [];
        }

        var numbers = new List<int>();
        foreach (var part in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
            {
                numbers.Add(number);
            }
            else
            {
                context.Warn($"{where}: element '{part}' listy {key} nie jest liczbą całkowitą, pominięto");
            }
        }

        return [.. numbers];
    }

    /// <summary>Sekcja Memory Linked IO (Slot = 0) albo operandu (Index = n, Slot = k) z surowymi wartościami kluczy.</summary>
    private sealed class SectionData(int index, int slot)
    {
        public int Index { get; } = index;

        public int Slot { get; } = slot;

        public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class ParseContext(string sourceName)
    {
        public string SourceName { get; } = sourceName;

        public Dictionary<string, string> ElementValues { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<SectionData> MemoryLinked { get; } = [];

        public List<SectionData> Operands { get; } = [];

        public List<HardwareProblem> Problems { get; } = [];

        public void Warn(string message) =>
            Problems.Add(new HardwareProblem(ToolIssueSeverity.Warning, HardwareIssueCodes.FileUnreadable, message, SourceName));

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Odstępstwo naprawione przez parser bez utraty danych (np. brak ']' w nagłówku) jest informacją, nie ostrzeżeniem,
        // żeby znane usterki plików dostawcy nie dawały ostrzeżeń w każdym wywołaniu capabilities i hardware.
        public void Note(string message) =>
            Problems.Add(new HardwareProblem(ToolIssueSeverity.Info, HardwareIssueCodes.FileUnreadable, message, SourceName));
    }
}
