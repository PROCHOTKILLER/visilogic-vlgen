using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Serialization;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Operands;

namespace VisiLogicGenerators.Core.Subroutines;

/// <summary>Opis operandu podprogramu: opis tekstowy i (dla timerów) wartość początkowa.</summary>
[Description("Opis operandu użytego w podprogramie: opis tekstowy i (dla timera) wartość zadana.")]
public sealed class SubroutineOperandDefinition
{
    [Description("Adres operandu: typ MB, SB, MI, SI, ML, SL, MF, I, O, T, C, MDW lub SDW i numer 0..8191, np. 'MB 20' lub 'T 1'.")]
    public string? Address { get; set; }

    [Description("Opis operandu, maks. 50 znaków; pusty jest dozwolony.")]
    public string? Description { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Wartość zadana timera (liczba >= 0, np. 50); tylko dla operandów typu T.")]
    public string? Preset { get; set; }
}

/// <summary>Element rungu w pliku JSON; użyte pola zależą od <see cref="Type"/> (contact, compare, math, store, inc, dec, linearize, call, coil, timer).</summary>
[Description("Element rungu; użyte pola zależą od 'type'. Wartość stała to tekst niezaczynający się od litery (np. 100) i jest dozwolona tylko w polach odczytu (left, right, source, x1, y1, x2, y2).")]
public sealed class ElementDefinition
{
    [Description("Typ elementu: contact, compare, math, store, inc, dec, linearize, call albo parallel (grupa gałęzi równoległych OR, tylko wśród elementów szeregowych, pola 'branches'); w polu output: coil lub timer; w polu outputs: coil, timer, store, math, inc, dec, call (linearize tylko jako jedyne wyjście).")]
    public string? Type { get; set; }

    [Description("Odmiana elementu. contact: no (domyślnie), nc, rising, falling. coil: direct (domyślnie), inverted, set, reset, toggle. compare (wymagane): lt, gt, eq, le, ge, ne. math (wymagane): add, sub, mul, div, mod. Pozostałe typy nie używają tego pola.")]
    public string? Kind { get; set; }

    [Description("Operand elementu. contact: bit MB, SB, I, O, T lub C. coil: bit MB, SB lub O. timer: operand T. inc i dec: operand liczbowy (nie bit).")]
    public string? Operand { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("compare, math: lewy argument; operand liczbowy (nie bit) albo stała liczbowa.")]
    public string? Left { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("compare, math: prawy argument; operand liczbowy (nie bit) albo stała liczbowa.")]
    public string? Right { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("store: źródło; operand liczbowy (nie bit) albo stała liczbowa.")]
    public string? Source { get; set; }

    [Description("math, store, linearize: cel zapisu; operand liczbowy (nie bit), bez stałych.")]
    public string? Destination { get; set; }

    [Description("linearize: wejście X; operand liczbowy (nie bit), bez stałych.")]
    public string? Input { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("linearize: X1, stała liczbowa; musi różnić się od x2.")]
    public string? X1 { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("linearize: Y1, stała liczbowa.")]
    public string? Y1 { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("linearize: X2, stała liczbowa; musi różnić się od x1.")]
    public string? X2 { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("linearize: Y2, stała liczbowa.")]
    public string? Y2 { get; set; }

    [Description("call: nazwa wywoływanego podprogramu, 1..50 znaków bez znaków sterujących.")]
    public string? Name { get; set; }

    [Description("parallel: co najmniej 2 gałęzie równoległe (OR). Pierwsza gałąź leży w rzędzie głównym, kolejne poniżej. Gałąź może zawierać tylko elementy contact i compare; zagnieżdżone gałęzie nie są obsługiwane.")]
    public List<BranchDefinition>? Branches { get; set; }
}

/// <summary>Jedna gałąź grupy równoległej: elementy połączone szeregowo.</summary>
[Description("Gałąź grupy równoległej: co najmniej jeden element contact albo compare, połączone szeregowo.")]
public sealed class BranchDefinition
{
    [Description("Elementy gałęzi (contact, compare), od lewej do prawej; wymagany co najmniej jeden.")]
    public List<ElementDefinition>? Elements { get; set; }
}

/// <summary>Rung: komentarz, elementy szeregowe (styki, bloki, grupy OR) oraz element wyjściowy albo wyjścia równoległe.</summary>
[Description("Rung drabinki: komentarz, elementy szeregowe przed cewką (także grupy parallel) i wyjście ('output') albo kilka wyjść równoległych ('outputs').")]
public sealed class RungDefinition
{
    [Description("Komentarz rungu, maks. 255 znaków.")]
    public string? Comment { get; set; }

    [Description("Elementy szeregowe (styki, bloki i grupy równoległe type 'parallel') przed wyjściem; muszą mieścić się przed kolumną cewki (grupa zajmuje szerokość najszerszej gałęzi). Może być pusta.")]
    public List<ElementDefinition>? Elements { get; set; }

    [Description("Element wyjściowy rungu: type 'coil' albo 'timer'. Podaj dokładnie jedno z pól 'output' i 'outputs'.")]
    public ElementDefinition? Output { get; set; }

    [Description("Wyjścia równoległe rungu (jedno pod drugim w kolumnie cewki): coil, timer, store, math, inc, dec, call; linearize tylko jako jedyne wyjście. Podaj dokładnie jedno z pól 'output' i 'outputs'; 'outputs' z jedną pozycją jest równoważne 'output'.")]
    public List<ElementDefinition>? Outputs { get; set; }
}

/// <summary>Plik wejściowy JSON generatora podprogramu .vlx.</summary>
[Description("Plik wejściowy generatora podprogramu LAD (.vlx): nazwa, opisy operandów i rungi.")]
public sealed class SubroutineDefinition
{
    public const int MaxNameLength = 50;
    public const int MaxCommentLength = 255;
    public const int MaxDescriptionLength = OperandsCsvFormat.MaxDescriptionLength;

    [Description("Nazwa podprogramu (wymagana), maks. 50 znaków, bez znaków sterujących.")]
    public string? Name { get; set; }

    [Description("Opisy operandów użytych w podprogramie (opcjonalne); adres nie może się powtarzać.")]
    public List<SubroutineOperandDefinition>? Operands { get; set; }

    [Description("Niepusta lista rungów (numerowanych od 1 w komunikatach błędów).")]
    public List<RungDefinition>? Rungs { get; set; }

    public static SubroutineDefinition Load(string path) => DefinitionJson.Load<SubroutineDefinition>(path);

    public static SubroutineDefinition Parse(string json) => DefinitionJson.Parse<SubroutineDefinition>(json, "subroutine");

    /// <summary>Waliduje definicję (błędy zbiorczo z numerem rungu i elementu) i zamienia ją na model gotowy do rozmieszczenia.</summary>
    public VlxSubroutineSpec Resolve(string source = "subroutine")
    {
        var errors = new DefinitionErrors();
        var spec = new Resolver(errors).Build(this);
        errors.ThrowIfAny(source);
        return spec;
    }

    private enum Slot
    {
        ContactBit,
        CoilBit,
        NumericRead,
        NumericWrite,
        Timer,
    }

    private sealed class Resolver(DefinitionErrors errors)
    {
        private static readonly Dictionary<string, VlxOpcode> ContactKinds = new(StringComparer.Ordinal)
        {
            ["no"] = VlxOpcode.ContactNo,
            ["nc"] = VlxOpcode.ContactNc,
            ["rising"] = VlxOpcode.ContactRising,
            ["falling"] = VlxOpcode.ContactFalling,
        };

        private static readonly Dictionary<string, VlxOpcode> CoilKinds = new(StringComparer.Ordinal)
        {
            ["direct"] = VlxOpcode.CoilDirect,
            ["inverted"] = VlxOpcode.CoilInverted,
            ["set"] = VlxOpcode.CoilSet,
            ["reset"] = VlxOpcode.CoilReset,
            ["toggle"] = VlxOpcode.CoilToggle,
        };

        private static readonly Dictionary<string, VlxOpcode> CompareKinds = new(StringComparer.Ordinal)
        {
            ["lt"] = VlxOpcode.CompareLt,
            ["gt"] = VlxOpcode.CompareGt,
            ["eq"] = VlxOpcode.CompareEq,
            ["le"] = VlxOpcode.CompareLe,
            ["ge"] = VlxOpcode.CompareGe,
            ["ne"] = VlxOpcode.CompareNe,
        };

        private static readonly Dictionary<string, VlxOpcode> MathKinds = new(StringComparer.Ordinal)
        {
            ["sub"] = VlxOpcode.MathSub,
            ["div"] = VlxOpcode.MathDiv,
            ["add"] = VlxOpcode.MathAdd,
            ["mul"] = VlxOpcode.MathMul,
            ["mod"] = VlxOpcode.MathMod,
        };

        public VlxSubroutineSpec Build(SubroutineDefinition definition)
        {
            var name = ReadName(definition.Name);
            var info = ReadOperandInfo(definition.Operands);

            var rungs = new List<VlxRungSpec>();
            if (definition.Rungs is null || definition.Rungs.Count == 0)
            {
                errors.Add("rungs", "brak rungów (oczekiwano niepustej tablicy 'rungs')");
            }
            else
            {
                for (var r = 0; r < definition.Rungs.Count; r++)
                {
                    var rung = BuildRung(definition.Rungs[r], r + 1);
                    if (rung is not null)
                    {
                        rungs.Add(rung);
                    }
                }
            }

            return new VlxSubroutineSpec(name, rungs, info);
        }

        private string ReadName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                errors.Add("name", "brak nazwy podprogramu");
                return string.Empty;
            }

            var trimmed = name.Trim();
            if (trimmed.Length > MaxNameLength || trimmed.Any(char.IsControl))
            {
                errors.Add("name", $"nazwa '{trimmed}' jest za długa (maks. {MaxNameLength}) lub zawiera znaki sterujące");
            }

            return trimmed;
        }

        private Dictionary<(int TypeCode, int Address), VlxOperandInfo> ReadOperandInfo(List<SubroutineOperandDefinition>? operands)
        {
            var info = new Dictionary<(int TypeCode, int Address), VlxOperandInfo>();
            for (var i = 0; i < (operands?.Count ?? 0); i++)
            {
                var location = $"operands, pozycja {i + 1}";
                var entry = operands![i];
                if (entry is null)
                {
                    errors.Add(location, "pusta pozycja");
                    continue;
                }

                var value = ParseAddress(entry.Address, location, "address");
                if (value is null)
                {
                    continue;
                }

                var description = entry.Description?.Trim() ?? string.Empty;
                if (description.Length > MaxDescriptionLength)
                {
                    errors.Add(location, $"opis dłuższy niż {MaxDescriptionLength} znaków");
                }

                var preset = 0m;
                if (!string.IsNullOrWhiteSpace(entry.Preset))
                {
                    if (value.TypeCode != 11)
                    {
                        errors.Add(location, "'preset' dotyczy tylko timerów (typ T)");
                    }
                    else if (!TryParseNumber(entry.Preset, out preset) || preset < 0)
                    {
                        errors.Add(location, $"niepoprawny 'preset': '{entry.Preset}'");
                    }
                }

                if (!info.TryAdd((value.TypeCode, value.Address), new VlxOperandInfo(description, preset)))
                {
                    errors.Add(location, $"operand '{entry.Address}' podany więcej niż raz");
                }
            }

            return info;
        }

        private VlxRungSpec? BuildRung(RungDefinition? rung, int number)
        {
            var location = $"rung {number}";
            if (rung is null)
            {
                errors.Add(location, "pusty rung");
                return null;
            }

            var comment = rung.Comment?.Trim() ?? string.Empty;
            if (comment.Length > MaxCommentLength)
            {
                errors.Add(location, $"komentarz dłuższy niż {MaxCommentLength} znaków");
            }

            var items = new List<VlxSeriesItem>();
            for (var e = 0; e < (rung.Elements?.Count ?? 0); e++)
            {
                var item = BuildItem(rung.Elements![e], $"{location}, element {e + 1}");
                if (item is not null)
                {
                    items.Add(item);
                }
            }

            var outputs = BuildOutputs(rung, location);
            if (outputs is null)
            {
                return null;
            }

            if (!VlxLayoutPlanner.FitsInRung(items))
            {
                errors.Add(location, $"elementy nie mieszczą się przed cewką w kolumnie {VlxGeometry.CoilColumn} (zajmują {VlxLayoutPlanner.MeasureRungEnd(items)} kolumn)");
            }

            return new VlxRungSpec(comment, items, outputs);
        }

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Pozycja szeregowa to pojedynczy element albo grupa 'parallel'; reszta typów przechodzi tą samą ścieżką co dotychczas.
        private VlxSeriesItem? BuildItem(ElementDefinition? definition, string location)
        {
            if (definition is not null && string.Equals(definition.Type?.Trim(), "parallel", StringComparison.OrdinalIgnoreCase))
            {
                return BuildParallel(definition, location);
            }

            var element = BuildElement(definition, location, isOutput: false);
            return element is null ? null : new VlxSingleItem(element);
        }

        private VlxParallelSpec? BuildParallel(ElementDefinition definition, string location)
        {
            var errorsBefore = errors.Count;
            var branches = new List<IReadOnlyList<VlxElementSpec>>();
            var count = definition.Branches?.Count ?? 0;
            if (count < 2)
            {
                errors.Add(location, "'parallel' wymaga co najmniej 2 gałęzi w polu 'branches'");
            }

            for (var b = 0; b < count; b++)
            {
                var branchLocation = $"{location}, branch {b + 1}";
                var branch = definition.Branches![b];
                if (branch?.Elements is not { Count: > 0 })
                {
                    errors.Add(branchLocation, "pusta gałąź (wymagany co najmniej jeden element contact albo compare)");
                    continue;
                }

                var elements = new List<VlxElementSpec>(branch.Elements.Count);
                for (var k = 0; k < branch.Elements.Count; k++)
                {
                    var element = BuildBranchElement(branch.Elements[k], $"{branchLocation}, element {k + 1}");
                    if (element is not null)
                    {
                        elements.Add(element);
                    }
                }

                branches.Add(elements);
            }

            return errors.Count == errorsBefore ? new VlxParallelSpec(branches) : null;
        }

        private VlxElementSpec? BuildBranchElement(ElementDefinition? definition, string location)
        {
            if (definition is null)
            {
                errors.Add(location, "pusty element");
                return null;
            }

            var type = definition.Type?.Trim().ToLowerInvariant();
            if (type == "parallel")
            {
                errors.Add(location, "zagnieżdżone gałęzie nieobsługiwane (w gałęzi dozwolone tylko 'contact' i 'compare')");
                return null;
            }

            if (type is not ("contact" or "compare"))
            {
                errors.Add(location, $"w gałęzi dozwolone tylko elementy 'contact' i 'compare' (podano '{definition.Type}')");
                return null;
            }

            return BuildElement(definition, location, isOutput: false);
        }

        // [ARCHITEKTURA I ADR]
        // Pole 'output' zachowuje dotychczasową, ścisłą regułę (coil/timer); 'outputs' dopuszcza dodatkowo bloki. Linearyzacja
        // ma szerokość 17 i wysokość bloku, więc nie łączymy jej w stos z innymi wyjściami.
        private List<VlxElementSpec>? BuildOutputs(RungDefinition rung, string location)
        {
            if (rung.Output is not null && rung.Outputs is not null)
            {
                errors.Add(location, "podaj dokładnie jedno z pól 'output' i 'outputs'");
                return null;
            }

            if (rung.Outputs is null)
            {
                var output = BuildElement(rung.Output, $"{location}, wyjście", isOutput: true);
                return output is null ? null : new List<VlxElementSpec> { output };
            }

            if (rung.Outputs.Count == 0)
            {
                errors.Add(location, "brak wyjścia rungu ('outputs' jest puste)");
                return null;
            }

            var errorsBefore = errors.Count;
            var outputs = new List<VlxElementSpec>(rung.Outputs.Count);
            for (var i = 0; i < rung.Outputs.Count; i++)
            {
                var output = BuildOutputElement(rung.Outputs[i], $"{location}, wyjście {i + 1}", single: rung.Outputs.Count == 1);
                if (output is not null)
                {
                    outputs.Add(output);
                }
            }

            return errors.Count == errorsBefore ? outputs : null;
        }

        private VlxElementSpec? BuildOutputElement(ElementDefinition? definition, string location, bool single)
        {
            if (definition is null)
            {
                errors.Add(location, "pusta pozycja wyjścia");
                return null;
            }

            var type = definition.Type?.Trim().ToLowerInvariant();
            var allowed = type is "coil" or "timer" or "store" or "math" or "inc" or "dec" or "call" || (single && type == "linearize");
            if (!allowed)
            {
                errors.Add(
                    location,
                    $"wyjście w 'outputs' ma niedozwolony typ '{definition.Type}' (dozwolone: coil, timer, store, math, inc, dec, call; linearize tylko jako jedyne wyjście)");
                return null;
            }

            return BuildElement(definition, location, isOutput: false);
        }

        private VlxElementSpec? BuildElement(ElementDefinition? definition, string location, bool isOutput)
        {
            if (definition is null)
            {
                errors.Add(location, isOutput ? "brak wyjścia rungu ('output' albo 'outputs')" : "pusty element");
                return null;
            }

            var type = definition.Type?.Trim().ToLowerInvariant();
            if (isOutput && type is not ("coil" or "timer"))
            {
                errors.Add(location, $"wyjście rungu musi mieć typ 'coil' lub 'timer' (podano '{definition.Type}')");
                return null;
            }

            return type switch
            {
                "contact" => BuildContact(definition, location),
                "coil" => BuildCoil(definition, location),
                "timer" => BuildTimer(definition, location),
                "compare" => BuildCompare(definition, location),
                "math" => BuildMath(definition, location),
                "store" => BuildStore(definition, location),
                "inc" => BuildIncDec(definition, location, VlxOpcode.Inc),
                "dec" => BuildIncDec(definition, location, VlxOpcode.Dec),
                "linearize" => BuildLinearize(definition, location),
                "call" => BuildCall(definition, location),
                "parallel" => Fail<VlxElementSpec>(location, "grupa 'parallel' jest dozwolona tylko wśród elementów szeregowych rungu"),
                _ => Fail<VlxElementSpec>(location, $"nieznany typ elementu '{definition.Type}'"),
            };
        }

        private VlxElementSpec? BuildContact(ElementDefinition d, string location)
        {
            var opcode = ReadKind(d.Kind, ContactKinds, "no", location);
            var operand = ReadValue(d.Operand, Slot.ContactBit, location, "operand");
            return opcode is null || operand is null
                ? null
                : new VlxElementSpec(opcode.Value, VlxGeometry.ContactWidth, [new VlxBindingSpec(operand, 1, 0)]);
        }

        private VlxElementSpec? BuildCoil(ElementDefinition d, string location)
        {
            var opcode = ReadKind(d.Kind, CoilKinds, "direct", location);
            var operand = ReadValue(d.Operand, Slot.CoilBit, location, "operand");
            return opcode is null || operand is null
                ? null
                : new VlxElementSpec(opcode.Value, VlxGeometry.CoilWidth, [new VlxBindingSpec(operand, 0, 1)]);
        }

        private VlxElementSpec? BuildTimer(ElementDefinition d, string location)
        {
            var operand = ReadValue(d.Operand, Slot.Timer, location, "operand");
            if (operand is null)
            {
                return null;
            }

            return new VlxElementSpec(VlxOpcode.CoilDirect, VlxGeometry.CoilWidth, [new VlxBindingSpec(operand, 0, 1)]);
        }

        private VlxElementSpec? BuildCompare(ElementDefinition d, string location)
        {
            var opcode = ReadKind(d.Kind, CompareKinds, null, location);
            var left = ReadValue(d.Left, Slot.NumericRead, location, "left");
            var right = ReadValue(d.Right, Slot.NumericRead, location, "right");
            return opcode is null || left is null || right is null
                ? null
                : new VlxElementSpec(opcode.Value, VlxGeometry.BlockWidth, [new VlxBindingSpec(left, 1, 0), new VlxBindingSpec(right, 2, 0)]);
        }

        private VlxElementSpec? BuildMath(ElementDefinition d, string location)
        {
            var opcode = ReadKind(d.Kind, MathKinds, null, location);
            var left = ReadValue(d.Left, Slot.NumericRead, location, "left");
            var right = ReadValue(d.Right, Slot.NumericRead, location, "right");
            var destination = ReadValue(d.Destination, Slot.NumericWrite, location, "destination");
            return opcode is null || left is null || right is null || destination is null
                ? null
                : new VlxElementSpec(
                    opcode.Value,
                    VlxGeometry.BlockWidth,
                    [new VlxBindingSpec(left, 1, 0), new VlxBindingSpec(right, 2, 0), new VlxBindingSpec(destination, 0, 1)]);
        }

        private VlxElementSpec? BuildStore(ElementDefinition d, string location)
        {
            var source = ReadValue(d.Source, Slot.NumericRead, location, "source");
            var destination = ReadValue(d.Destination, Slot.NumericWrite, location, "destination");
            return source is null || destination is null
                ? null
                : new VlxElementSpec(VlxOpcode.Store, VlxGeometry.BlockWidth, [new VlxBindingSpec(source, 1, 0), new VlxBindingSpec(destination, 0, 1)]);
        }

        private VlxElementSpec? BuildIncDec(ElementDefinition d, string location, VlxOpcode opcode)
        {
            var operand = ReadValue(d.Operand, Slot.NumericWrite, location, "operand");
            return operand is null
                ? null
                : new VlxElementSpec(opcode, VlxGeometry.BlockWidth, [new VlxBindingSpec(operand, 0, 1)]);
        }

        // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
        // Linearyzacja: Y = Y1 + (X - X1) * (Y2 - Y1) / (X2 - X1). Wejścia: X (indeks 5), X1..Y2 (indeksy 1..4, stałe), wyjście Y (indeks 1 wyjściowy).
        private VlxElementSpec? BuildLinearize(ElementDefinition d, string location)
        {
            var input = ReadValue(d.Input, Slot.NumericRead, location, "input", allowConstant: false);
            var destination = ReadValue(d.Destination, Slot.NumericWrite, location, "destination");
            var x1 = ReadValue(d.X1, Slot.NumericRead, location, "x1", requireConstant: true);
            var y1 = ReadValue(d.Y1, Slot.NumericRead, location, "y1", requireConstant: true);
            var x2 = ReadValue(d.X2, Slot.NumericRead, location, "x2", requireConstant: true);
            var y2 = ReadValue(d.Y2, Slot.NumericRead, location, "y2", requireConstant: true);
            if (input is null || destination is null || x1 is null || y1 is null || x2 is null || y2 is null)
            {
                return null;
            }

            if (x1.Constant == x2.Constant)
            {
                errors.Add(location, "x1 i x2 muszą się różnić (dzielenie przez zero w skalowaniu)");
                return null;
            }

            return new VlxElementSpec(
                VlxOpcode.Linearize,
                VlxGeometry.LinearizeWidth,
                [
                    new VlxBindingSpec(input, 5, 0),
                    new VlxBindingSpec(x1, 1, 0),
                    new VlxBindingSpec(y1, 2, 0),
                    new VlxBindingSpec(x2, 3, 0),
                    new VlxBindingSpec(y2, 4, 0),
                    new VlxBindingSpec(destination, 0, 1),
                ]);
        }

        private VlxElementSpec? BuildCall(ElementDefinition d, string location)
        {
            var name = d.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength || name.Any(char.IsControl))
            {
                errors.Add(location, $"wywołanie podprogramu wymaga pola 'name' (1..{MaxNameLength} znaków, bez znaków sterujących)");
                return null;
            }

            var call = new VlxValue(VlxOperandTypes.SubroutineCall, VlxOperandTypes.SubroutineCallAddress);
            return new VlxElementSpec(VlxOpcode.CallSub, VlxGeometry.BlockWidth, [new VlxBindingSpec(call, 0, 1)], name);
        }

        private VlxOpcode? ReadKind(string? kind, Dictionary<string, VlxOpcode> map, string? defaultKind, string location)
        {
            var key = string.IsNullOrWhiteSpace(kind) ? defaultKind : kind.Trim().ToLowerInvariant();
            if (key is not null && map.TryGetValue(key, out var opcode))
            {
                return opcode;
            }

            errors.Add(location, $"niepoprawne 'kind' '{kind}' (dozwolone: {string.Join(", ", map.Keys)})");
            return null;
        }

        private VlxValue? ReadValue(string? text, Slot slot, string location, string field, bool allowConstant = true, bool requireConstant = false)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                errors.Add(location, $"brak pola '{field}'");
                return null;
            }

            var trimmed = text.Trim();
            var startsWithLetter = char.IsAsciiLetter(trimmed[0]);
            if (!startsWithLetter)
            {
                return ReadConstant(trimmed, slot, location, field, allowConstant);
            }

            if (requireConstant)
            {
                errors.Add(location, $"'{field}' musi być stałą liczbową (podano '{trimmed}')");
                return null;
            }

            var value = ParseAddress(trimmed, location, field);
            if (value is null)
            {
                return null;
            }

            var type = TypeName(value.TypeCode);
            var isBit = VlxOperandTypes.IsBit(type);
            var valid = slot switch
            {
                Slot.ContactBit => type is "MB" or "SB" or "I" or "O" or "T" or "C",
                Slot.CoilBit => type is "MB" or "SB" or "O",
                Slot.Timer => type is "T",
                _ => !isBit,
            };

            if (!valid)
            {
                errors.Add(
                    location,
                    slot == Slot.Timer
                        ? "timer wymaga operandu typu T (np. 'T 3')"
                        : $"'{field}': operand {type} nie pasuje do tej pozycji elementu");
                return null;
            }

            return value;
        }

        private VlxValue? ReadConstant(string text, Slot slot, string location, string field, bool allowConstant)
        {
            if (!allowConstant || slot is not (Slot.NumericRead))
            {
                errors.Add(location, $"'{field}': stała '{text}' jest niedozwolona w tej pozycji");
                return null;
            }

            if (!TryParseNumber(text, out var number))
            {
                errors.Add(location, $"'{field}': '{text}' nie jest ani adresem operandu, ani liczbą");
                return null;
            }

            return VlxValue.ForConstant(number);
        }

        private VlxValue? ParseAddress(string? text, string location, string field)
        {
            if (!OperandAddress.TryParse(text, out var address, out var error))
            {
                errors.Add(location, $"'{field}': {error}");
                return null;
            }

            if (!VlxOperandTypes.TryGetCode(address.Type, out var code))
            {
                errors.Add(location, $"'{field}': nieobsługiwany typ '{address.Type}' (dozwolone: {string.Join(", ", VlxOperandTypes.KnownTypes)})");
                return null;
            }

            if (address.Index >= OperandsCsvFormat.AddressCount)
            {
                errors.Add(location, $"'{field}': {address} poza zakresem 0..{OperandsCsvFormat.AddressCount - 1}");
                return null;
            }

            return new VlxValue(code, address.Index);
        }

        private static string TypeName(int code) =>
            VlxOperandTypes.KnownTypes.First(t => VlxOperandTypes.TryGetCode(t, out var c) && c == code);

        private static bool TryParseNumber(string text, out decimal value) =>
            decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);

        private T? Fail<T>(string location, string message)
            where T : class
        {
            errors.Add(location, message);
            return null;
        }
    }
}
