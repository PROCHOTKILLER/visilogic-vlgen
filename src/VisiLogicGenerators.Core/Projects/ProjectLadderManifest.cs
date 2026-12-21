using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Serialization;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Operands;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Odwołanie do szczebla istniejącego podprogramu: numer i komentarz-strażnik.</summary>
[Description("Odwołanie do szczebla istniejącego podprogramu. Oba pola są wymagane: numer (SeqNum w pliku źródłowym, od 1, Return Strip jest ostatni) oraz komentarz szczebla jako strażnik (porównanie po obcięciu spacji, wielkość liter ma znaczenie; pusty tekst oznacza szczebel bez komentarza).")]
public sealed class RungReferenceDefinition
{
    [Description("Numer szczebla w pliku źródłowym, od 1. Wszystkie numery w jednym podprogramie odnoszą się do stanu pliku przed jakąkolwiek operacją.")]
    public int? Number { get; set; }

    [Description("Komentarz szczebla w projekcie (strażnik); niezgodność przerywa plan kodem PRJ050. Pusty tekst oznacza szczebel bez komentarza.")]
    public string? Comment { get; set; }
}

/// <summary>Oczekiwana tożsamość szczebla (stripId i odcisk) sprawdzana przed operacją na szczeblu.</summary>
[Description("Oczekiwana tożsamość szczebla wskazanego polem 'rung', sprawdzana przed operacją na tym szczeblu. Co najmniej jedno z pól 'stripId' i 'fingerprint' jest wymagane (obie wartości zwraca inspect --section ladder). Niezgodność przerywa cały plan kodem PRJ043, także przy --dry-run, i plik nie powstaje.")]
public sealed class RungExpectDefinition
{
    [Description("Oczekiwany StripID szczebla w bazie (liczba całkowita >= 1), taki jak w polu stripId raportu inspect --section ladder.")]
    public int? StripId { get; set; }

    [Description("Oczekiwany odcisk zawartości szczebla w formacie 'fp1:' i 16 cyfr szesnastkowych (pole fingerprint raportu inspect --section ladder). Odcisk nie zależy od komentarza, etykiety ani identyfikatorów (ElementID, StripID), a zmienia się przy zmianie operandu, wartości stałej, typu albo geometrii elementu.")]
    public string? Fingerprint { get; set; }
}

/// <summary>Współrzędne elementu na siatce szczebla.</summary>
[Description("Współrzędne elementu w szczeblu: kolumna x i linia prądowa y (wartości z polecenia inspect --section ladder).")]
public sealed class ElementPositionDefinition
{
    [Description("Kolumna (Xs) lewego górnego rogu elementu, liczba całkowita >= 0.")]
    public int? X { get; set; }

    [Description("Linia prądowa (Ys) elementu, liczba całkowita >= 0.")]
    public int? Y { get; set; }
}

/// <summary>Oczekiwany typ (i opcjonalnie operand) elementu we wskazanych współrzędnych.</summary>
[Description("Oczekiwania wobec elementu we wskazanych współrzędnych; niezgodność przerywa plan kodem PRJ054.")]
public sealed class ElementExpectDefinition
{
    [Description("Oczekiwany typ elementu (wymagany), nazwa z polecenia inspect, np. contact-no, contact-nc, contact-rising, contact-falling, coil-direct, coil-set, coil-reset, coil-toggle, compare-lt, compare-gt, compare-eq, compare-le, compare-ge, compare-ne, math-add, math-sub, math-mul, math-div, math-mod, store, inc, dec, call, linearize; nieznany blok to fb-<kod>.")]
    public string? Type { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Oczekiwany operand (opcjonalny): adres jak 'MB 257' albo stała liczbowa. Sprawdzany jest operand pinu 'pin' operacji, a bez niego pierwszy operand wejściowy elementu (przy braku wejść pierwszy wyjściowy).")]
    public string? Operand { get; set; }
}

/// <summary>Pojedyncza operacja na drabince istniejącego podprogramu.</summary>
[Description("Operacja na drabince. Pole 'op': delete (rung), move (rung + dokładnie jedno z before, after, position, opcjonalnie toSubroutine: przeniesienie do innego podprogramu), insert (jedno z after, before, position + rungs), replace (rung + rungs z jednym szczeblem), comment (rung + text), rebind (from, to, opcjonalnie rung), element (rung, at, expect, action + pola akcji). Nieużywane pola są ignorowane.")]
public sealed class LadderOperationDefinition
{
    [Description("Rodzaj operacji: delete, move, insert, replace, comment, rebind albo element.")]
    public string? Op { get; set; }

    [Description("Szczebel docelowy (delete, move, replace, comment, element; w rebind opcjonalny: brak oznacza cały podprogram). Return Strip nie może być celem.")]
    public RungReferenceDefinition? Rung { get; set; }

    [Description("Opcjonalna kontrola tożsamości szczebla 'rung' (delete, move, replace, comment, element oraz rebind z polem 'rung'): stripId i/lub odcisk z inspect --section ladder. Niezgodność przerywa plan kodem PRJ043. Niedozwolone bez pola 'rung' i przy insert.")]
    public RungExpectDefinition? RungExpect { get; set; }

    [Description("Kotwica 'przed szczeblem' (move, insert). Wskazanie Return Strip oznacza koniec podprogramu.")]
    public RungReferenceDefinition? Before { get; set; }

    [Description("Kotwica 'za szczeblem' (move, insert). Return Strip nie może być kotwicą 'after'.")]
    public RungReferenceDefinition? After { get; set; }

    [Description("Pozycja bezwzględna (move, insert): jedyna dozwolona wartość to 'end' (na końcu, przed szczeblami z sekcji append i Return Strip).")]
    public string? Position { get; set; }

    [Description("Przeniesienie szczebla do innego podprogramu (move, opcjonalne): nazwa istniejącego podprogramu docelowego (FunctionType 2 lub 3, bez rozróżniania wielkości liter, nie _Start, nie nowy podprogram z sekcji subroutines i nie ten sam podprogram). Kotwice before, after i position odnoszą się wtedy do podprogramu docelowego (numery i komentarze-strażnicy z pliku źródłowego); before wskazujące Return Strip celu oznacza koniec celu. Szczebel z etykietą nie może być przeniesiony (PRJ059). Pominięte oznacza przeniesienie w obrębie podprogramu.")]
    public string? ToSubroutine { get; set; }

    [Description("Szczeble do wstawienia (insert: co najmniej jeden) albo szczebel zastępujący (replace: dokładnie jeden; gdy jego 'comment' jest pominięty, zostaje stary komentarz).")]
    public List<RungDefinition>? Rungs { get; set; }

    [Description("Nowy komentarz szczebla (comment), maks. 255 znaków; pusty tekst usuwa komentarz.")]
    public string? Text { get; set; }

    [Description("Operand do zastąpienia (rebind): adres typu MB, SB, MI, SI, ML, SL, MF, I, O, T, C, MDW lub SDW, np. 'O 5'.")]
    public string? From { get; set; }

    [Description("Operand zastępujący (rebind): adres tej samej klasy co 'from' (bit z bitem, liczba z liczbą, T z T, C z C), np. 'MB 120'.")]
    public string? To { get; set; }

    [Description("Współrzędne elementu (element): kolumna x i linia prądowa y; element jest szukany po (x, y), linie 100 i 101 są pomijane.")]
    public ElementPositionDefinition? At { get; set; }

    [Description("Oczekiwania wobec elementu (element, wymagane): typ i opcjonalnie operand.")]
    public ElementExpectDefinition? Expect { get; set; }

    [Description("Akcja na elemencie (element): set-kind (zmiana odmiany w obrębie rodziny, pole 'kind'), set-operand (pole 'operand', opcjonalnie 'pin'), remove (tylko styk i porównanie, zastępowane linią), insert-before albo insert-after (pole 'element': contact albo compare, wstawiany w istniejącą linię poziomą), add-parallel (pole 'branch' wymagane, opcjonalnie 'until' i 'untilExpect': dodaje równoległą gałąź OR pod elementem 'at' albo pod zakresem od 'at' do 'until' w tym samym rzędzie).")]
    public string? Action { get; set; }

    [Description("Nowa odmiana (set-kind): styk no, nc, rising, falling; cewka direct, inverted, set, reset, toggle; porównanie lt, gt, eq, le, ge, ne; matematyka add, sub, mul, div, mod. Zmiana tylko w obrębie tej samej rodziny.")]
    public string? Kind { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Nowy operand (set-operand): adres albo stała liczbowa (stała tylko na pinie wejściowym, zapis jak w polach odczytu: tekst niezaczynający się od litery).")]
    public string? Operand { get; set; }

    [Description("Pin elementu (set-operand): in1..in5 albo out1. Pominięty jest dozwolony tylko, gdy element ma jeden operand.")]
    public string? Pin { get; set; }

    [Description("Wstawiany element (insert-before, insert-after): definicja jak element rungu, typ contact albo compare.")]
    public ElementDefinition? Element { get; set; }

    [Description("Koniec zakresu gałęzi równoległej (add-parallel, opcjonalne): współrzędne x i y ostatniego elementu zakresu; y musi być równe 'at.y', a x nie mniejsze niż 'at.x'. Pominięte oznacza zakres jednego elementu 'at'. W zakresie mogą leżeć tylko styki, porównania i linie poziome, bez przerw.")]
    public ElementPositionDefinition? Until { get; set; }

    [Description("Oczekiwania wobec elementu końcowego zakresu (add-parallel, opcjonalne; wymaga pola 'until'): typ i opcjonalnie operand; niezgodność przerywa plan kodem PRJ054.")]
    public ElementExpectDefinition? UntilExpect { get; set; }

    [Description("Elementy nowej gałęzi równoległej (add-parallel, wymagane, co najmniej jeden): tylko contact i compare, od lewej do prawej, bez odstępów między elementami. Łączna szerokość nie może przekraczać szerokości zakresu; węższa gałąź jest dopełniana linią poziomą.")]
    public List<ElementDefinition>? Branch { get; set; }
}

/// <summary>Zmiany drabinki jednego istniejącego podprogramu.</summary>
[Description("Edycja drabinki istniejącego podprogramu (nie _Start i nie nowego z sekcji subroutines): opisy operandów dla nowych szczebli i lista operacji wykonywanych względem stanu pliku źródłowego.")]
public sealed class ProjectLadderEntry
{
    [Description("Nazwa istniejącego podprogramu (FunctionType 2 lub 3), bez rozróżniania wielkości liter. Jeden podprogram może wystąpić w sekcji tylko raz.")]
    public string? Subroutine { get; set; }

    [Description("Opisy operandów użytych w nowych szczeblach i wstawianych elementach (opcjonalne).")]
    public List<SubroutineOperandDefinition>? Operands { get; set; }

    [Description("Niepusta lista operacji. Numery szczebli odnoszą się do pliku źródłowego, niezależnie od kolejności operacji.")]
    public List<LadderOperationDefinition>? Operations { get; set; }
}

/// <summary>Rodzaj operacji na drabince.</summary>
public enum LadderOp
{
    Delete,
    Move,
    Insert,
    Replace,
    Comment,
    Rebind,
    Element,
}

/// <summary>Miejsce wstawienia lub przeniesienia szczebla względem kotwicy.</summary>
public enum LadderPlacement
{
    None,
    Before,
    After,
    End,
}

/// <summary>Akcja na pojedynczym elemencie szczebla.</summary>
public enum ElementAction
{
    None,
    SetKind,
    SetOperand,
    Remove,
    InsertBefore,
    InsertAfter,
    AddParallel,
}

/// <summary>Zwalidowane odwołanie do szczebla: numer w pliku źródłowym i komentarz-strażnik (po <c>Trim</c>).</summary>
/// <param name="StripId">Oczekiwany StripID (rungExpect) albo null, gdy nie wymagany.</param>
/// <param name="Fingerprint">Oczekiwany odcisk szczebla (małe litery) albo null, gdy nie wymagany.</param>
public sealed record ResolvedRungRef(int Number, string Comment, int? StripId = null, string? Fingerprint = null);

/// <summary>Pin elementu: wejście <c>inN</c> (<c>OprndInIdx</c> = N) albo wyjście <c>out1</c> (<c>OprndOutIdx</c> = 1).</summary>
public sealed record LadderPin(bool IsOutput, int Index);

/// <summary>Oczekiwany typ (kod elementu) i opcjonalnie operand elementu.</summary>
public sealed record ResolvedElementExpect(int TypeCode, VlxValue? Operand);

/// <summary>Zwalidowana operacja na drabince; użyte pola zależą od <see cref="Op"/>.</summary>
/// <param name="Index">Numer operacji w pozycji manifestu (od 1), do lokalizacji komunikatów.</param>
/// <param name="Spec">Szczeble nowe (insert, replace) albo szczebel z wstawianym elementem; zawiera opisy operandów pozycji.</param>
/// <param name="KeepComment">Replace: pominięty komentarz nowego szczebla, więc zostaje stary.</param>
/// <param name="UntilX">add-parallel: kolumna elementu końcowego zakresu (null = zakres jednego elementu).</param>
/// <param name="UntilY">add-parallel: rząd elementu końcowego zakresu (null = zakres jednego elementu).</param>
/// <param name="UntilExpect">add-parallel: oczekiwania wobec elementu końcowego zakresu.</param>
/// <param name="Branch">add-parallel: elementy nowej gałęzi (tylko styki i porównania) w kolejności od lewej.</param>
/// <param name="ToSubroutine">move: nazwa podprogramu docelowego przy przeniesieniu między podprogramami (null = przeniesienie lokalne).</param>
public sealed record ResolvedLadderOperation(
    int Index,
    LadderOp Op,
    ResolvedRungRef? Rung,
    ResolvedRungRef? Anchor,
    LadderPlacement Placement,
    VlxSubroutineSpec? Spec,
    bool KeepComment,
    string? Text,
    VlxValue? From,
    VlxValue? To,
    int X,
    int Y,
    ResolvedElementExpect? Expect,
    ElementAction Action,
    VlxOpcode? Kind,
    VlxValue? Operand,
    LadderPin? Pin,
    VlxElementSpec? Element,
    int? UntilX = null,
    int? UntilY = null,
    ResolvedElementExpect? UntilExpect = null,
    IReadOnlyList<VlxElementSpec>? Branch = null,
    string? ToSubroutine = null);

/// <summary>Zwalidowana pozycja sekcji <c>ladder</c>: podprogram, jego opisy operandów i operacje.</summary>
public sealed record ResolvedLadderEntry(
    int Index,
    string Subroutine,
    IReadOnlyDictionary<(int TypeCode, int Address), VlxOperandInfo> OperandInfo,
    IReadOnlyList<ResolvedLadderOperation> Operations);

/// <summary>Walidacja sekcji <c>ladder</c> manifestu: błędy zbiorczo, z lokalizacją <c>ladder, pozycja i, operacja j</c>.</summary>
internal static class LadderManifestResolver
{
    private const int MaxPin = 5;

    private static readonly string[] Actions = ["set-kind", "set-operand", "remove", "insert-before", "insert-after", "add-parallel"];

    private static readonly string[] Operations = ["delete", "move", "insert", "replace", "comment", "rebind", "element"];

    public static List<ResolvedLadderEntry> Resolve(IReadOnlyList<ProjectLadderEntry?>? entries, DefinitionErrors errors)
    {
        var result = new List<ResolvedLadderEntry>();
        for (var i = 0; i < (entries?.Count ?? 0); i++)
        {
            var location = $"ladder, pozycja {i + 1}";
            var entry = entries![i];
            if (entry is null)
            {
                errors.Add(location, "pusta pozycja");
                continue;
            }

            var resolved = ResolveEntry(entry, i + 1, location, errors);
            if (resolved is not null)
            {
                result.Add(resolved);
            }
        }

        return result;
    }

    private static ResolvedLadderEntry? ResolveEntry(ProjectLadderEntry entry, int index, string location, DefinitionErrors errors)
    {
        var before = errors.Count;
        var name = entry.Subroutine?.Trim() ?? string.Empty;
        if (name.Length is 0 or > SubroutineDefinition.MaxNameLength || name.Any(char.IsControl))
        {
            errors.Add(location, $"brak nazwy podprogramu ('subroutine', 1..{SubroutineDefinition.MaxNameLength} znaków bez znaków sterujących)");
        }

        var info = ResolveOperandInfo(entry, name, location, errors);

        if (entry.Operations is null || entry.Operations.Count == 0)
        {
            errors.Add(location, "brak operacji (oczekiwano niepustej tablicy 'operations')");
            return null;
        }

        var operations = new List<ResolvedLadderOperation>();
        for (var j = 0; j < entry.Operations.Count; j++)
        {
            var operation = ResolveOperation(entry.Operations[j], j + 1, $"{location}, operacja {j + 1}", name, info, errors);
            if (operation is not null)
            {
                operations.Add(operation);
            }
        }

        return errors.Count > before ? null : new ResolvedLadderEntry(index, name, info, operations);
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Opisy operandów pozycji są sprawdzane raz (przez pozorny jednoszczeblowy podprogram), a nie przy każdej operacji,
    // żeby błąd w opisie nie powtarzał się tyle razy, ile operacji ma pozycja.
    private static Dictionary<(int TypeCode, int Address), VlxOperandInfo> ResolveOperandInfo(ProjectLadderEntry entry, string name, string location, DefinitionErrors errors)
    {
        if (entry.Operands is null || entry.Operands.Count == 0)
        {
            return new Dictionary<(int TypeCode, int Address), VlxOperandInfo>();
        }

        var dummy = new SubroutineDefinition
        {
            Name = string.IsNullOrEmpty(name) ? "ladder" : name,
            Operands = entry.Operands,
            Rungs = [new RungDefinition { Elements = [], Output = new ElementDefinition { Type = "coil", Operand = "MB 0" } }],
        };

        try
        {
            return new Dictionary<(int TypeCode, int Address), VlxOperandInfo>(dummy.Resolve(location).OperandInfo);
        }
        catch (DefinitionException ex)
        {
            Merge(errors, location, ex);
            return new Dictionary<(int TypeCode, int Address), VlxOperandInfo>();
        }
    }

    private static ResolvedLadderOperation? ResolveOperation(
        LadderOperationDefinition? definition,
        int index,
        string location,
        string subroutine,
        IReadOnlyDictionary<(int TypeCode, int Address), VlxOperandInfo> info,
        DefinitionErrors errors)
    {
        if (definition is null)
        {
            errors.Add(location, "pusta operacja");
            return null;
        }

        var op = definition.Op?.Trim().ToLowerInvariant();
        var kind = op switch
        {
            "delete" => LadderOp.Delete,
            "move" => LadderOp.Move,
            "insert" => LadderOp.Insert,
            "replace" => LadderOp.Replace,
            "comment" => LadderOp.Comment,
            "rebind" => LadderOp.Rebind,
            "element" => LadderOp.Element,
            _ => (LadderOp?)null,
        };

        if (kind is null)
        {
            errors.Add(location, $"nieznana operacja 'op' '{definition.Op}' (dozwolone: {string.Join(", ", Operations)})");
            return null;
        }

        var before = errors.Count;
        if (definition.RungExpect is not null && (definition.Rung is null || kind.Value == LadderOp.Insert))
        {
            errors.Add(location, "'rungExpect' wymaga pola 'rung' i nie dotyczy operacji insert");
        }

        if (definition.ToSubroutine is not null && kind.Value != LadderOp.Move)
        {
            errors.Add(location, "'toSubroutine' dotyczy wyłącznie operacji move");
        }

        var context = new OperationContext(definition, index, location, subroutine, info, errors);
        var resolved = kind.Value switch
        {
            LadderOp.Delete => context.Build(LadderOp.Delete, rung: context.RequiredRung()),
            LadderOp.Move => context.BuildMove(),
            LadderOp.Insert => context.BuildInsert(),
            LadderOp.Replace => context.BuildReplace(),
            LadderOp.Comment => context.BuildComment(),
            LadderOp.Rebind => context.BuildRebind(),
            _ => context.BuildElement(),
        };

        return errors.Count > before ? null : resolved;
    }

    private static void Merge(DefinitionErrors errors, string prefix, DefinitionException exception)
    {
        foreach (var issue in exception.Issues)
        {
            errors.Add(string.IsNullOrEmpty(issue.Location) ? prefix : $"{prefix}, {issue.Location}", issue.Message);
        }
    }

    private sealed class OperationContext(
        LadderOperationDefinition definition,
        int index,
        string location,
        string subroutine,
        IReadOnlyDictionary<(int TypeCode, int Address), VlxOperandInfo> info,
        DefinitionErrors errors)
    {
        private string SafeName => string.IsNullOrEmpty(subroutine) ? "ladder" : subroutine;

        public ResolvedLadderOperation Build(
            LadderOp op,
            ResolvedRungRef? rung = null,
            ResolvedRungRef? anchor = null,
            LadderPlacement placement = LadderPlacement.None,
            VlxSubroutineSpec? spec = null,
            bool keepComment = false,
            string? text = null,
            VlxValue? from = null,
            VlxValue? to = null,
            int x = 0,
            int y = 0,
            ResolvedElementExpect? expect = null,
            ElementAction action = ElementAction.None,
            VlxOpcode? kind = null,
            VlxValue? operand = null,
            LadderPin? pin = null,
            VlxElementSpec? element = null,
            int? untilX = null,
            int? untilY = null,
            ResolvedElementExpect? untilExpect = null,
            IReadOnlyList<VlxElementSpec>? branch = null,
            string? toSubroutine = null) =>
            new(index, op, rung, anchor, placement, spec, keepComment, text, from, to, x, y, expect, action, kind, operand, pin, element, untilX, untilY, untilExpect, branch, toSubroutine);

        public ResolvedRungRef? RequiredRung() => ReadRung(definition.Rung, "rung", required: true);

        public ResolvedLadderOperation BuildMove()
        {
            var rung = RequiredRung();
            var (anchor, placement) = ReadPlacement();
            string? target = null;
            if (definition.ToSubroutine is not null)
            {
                target = definition.ToSubroutine.Trim();
                if (target.Length is 0 or > SubroutineDefinition.MaxNameLength || target.Any(char.IsControl))
                {
                    errors.Add(location, $"'toSubroutine' musi mieć 1..{SubroutineDefinition.MaxNameLength} znaków bez znaków sterujących");
                    target = null;
                }
            }

            return Build(LadderOp.Move, rung: rung, anchor: anchor, placement: placement, toSubroutine: target);
        }

        public ResolvedLadderOperation BuildInsert()
        {
            var (anchor, placement) = ReadPlacement();
            var spec = ReadRungs(1, exact: false);
            return Build(LadderOp.Insert, anchor: anchor, placement: placement, spec: spec);
        }

        public ResolvedLadderOperation BuildReplace()
        {
            var rung = RequiredRung();
            var spec = ReadRungs(1, exact: true);
            var keep = definition.Rungs is { Count: 1 } && definition.Rungs[0] is { Comment: null };
            return Build(LadderOp.Replace, rung: rung, spec: spec, keepComment: keep);
        }

        public ResolvedLadderOperation BuildComment()
        {
            var rung = RequiredRung();
            string? text = null;
            if (definition.Text is null)
            {
                errors.Add(location, "brak pola 'text' (nowy komentarz; pusty tekst usuwa komentarz)");
            }
            else
            {
                text = definition.Text.Trim();
                if (text.Length > SubroutineDefinition.MaxCommentLength || text.Any(char.IsControl))
                {
                    errors.Add(location, $"'text' dłuższy niż {SubroutineDefinition.MaxCommentLength} znaków albo zawiera znaki sterujące");
                }
            }

            return Build(LadderOp.Comment, rung: rung, text: text);
        }

        public ResolvedLadderOperation BuildRebind()
        {
            var rung = definition.Rung is null ? null : ReadRung(definition.Rung, "rung", required: false);
            var from = ReadAddress(definition.From, "from");
            var to = ReadAddress(definition.To, "to");
            if (from is not null && to is not null && from == to)
            {
                errors.Add(location, "'from' i 'to' wskazują ten sam operand");
            }

            return Build(LadderOp.Rebind, rung: rung, from: from, to: to);
        }

        public ResolvedLadderOperation BuildElement()
        {
            var rung = RequiredRung();
            var (x, y) = ReadAt();
            var expect = ReadExpect();

            var actionName = definition.Action?.Trim().ToLowerInvariant();
            var action = actionName switch
            {
                "set-kind" => ElementAction.SetKind,
                "set-operand" => ElementAction.SetOperand,
                "remove" => ElementAction.Remove,
                "insert-before" => ElementAction.InsertBefore,
                "insert-after" => ElementAction.InsertAfter,
                "add-parallel" => ElementAction.AddParallel,
                _ => ElementAction.None,
            };

            if (action == ElementAction.None)
            {
                errors.Add(location, $"nieznana akcja 'action' '{definition.Action}' (dozwolone: {string.Join(", ", Actions)})");
                return Build(LadderOp.Element, rung: rung, x: x, y: y, expect: expect);
            }

            if (action != ElementAction.AddParallel && (definition.Until is not null || definition.UntilExpect is not null || definition.Branch is not null))
            {
                errors.Add(location, "pola 'until', 'untilExpect' i 'branch' są dozwolone tylko przy akcji 'add-parallel'");
            }

            VlxOpcode? kind = null;
            VlxValue? operand = null;
            LadderPin? pin = null;
            VlxElementSpec? element = null;
            VlxSubroutineSpec? spec = null;
            int? untilX = null;
            int? untilY = null;
            ResolvedElementExpect? untilExpect = null;
            IReadOnlyList<VlxElementSpec>? branch = null;

            switch (action)
            {
                case ElementAction.SetKind:
                    if (VlxElementNames.TryGetKind(definition.Kind, out var opcode))
                    {
                        kind = opcode;
                    }
                    else
                    {
                        errors.Add(location, $"niepoprawne 'kind' '{definition.Kind}' (dozwolone: {string.Join(", ", VlxElementNames.KindNames)})");
                    }

                    break;
                case ElementAction.SetOperand:
                    pin = ReadPin();
                    operand = ReadValue(definition.Operand, "operand", allowConstant: pin is null || !pin.IsOutput);
                    break;
                case ElementAction.InsertBefore:
                case ElementAction.InsertAfter:
                    (element, spec) = ReadElement();
                    break;
                case ElementAction.AddParallel:
                    (untilX, untilY, untilExpect) = ReadUntil(x, y);
                    branch = ReadBranch();
                    break;
                default:
                    break;
            }

            return Build(
                LadderOp.Element,
                rung: rung,
                spec: spec,
                x: x,
                y: y,
                expect: expect,
                action: action,
                kind: kind,
                operand: operand,
                pin: pin,
                element: element,
                untilX: untilX,
                untilY: untilY,
                untilExpect: untilExpect,
                branch: branch);
        }

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Koniec zakresu add-parallel leży w tym samym rzędzie co 'at' i nie wcześniej; brak 'until' oznacza zakres jednego elementu,
        // a 'untilExpect' bez 'until' jest błędem (nie byłoby czego sprawdzać).
        private (int? X, int? Y, ResolvedElementExpect? Expect) ReadUntil(int atX, int atY)
        {
            if (definition.Until is null)
            {
                if (definition.UntilExpect is not null)
                {
                    errors.Add(location, "'untilExpect' wymaga pola 'until'");
                }

                return (null, null, null);
            }

            var x = definition.Until.X;
            var y = definition.Until.Y;
            if (x is not >= 0 || y is not >= 0)
            {
                errors.Add(location, "'until' wymaga 'x' i 'y' (liczby całkowite >= 0)");
                return (null, null, null);
            }

            if (y.Value != atY)
            {
                errors.Add(location, $"'until.y' ({y.Value}) musi być równe 'at.y' ({atY}): zakres leży w jednym rzędzie");
            }

            if (x.Value < atX)
            {
                errors.Add(location, $"'until.x' ({x.Value}) nie może być mniejsze niż 'at.x' ({atX})");
            }

            var expect = definition.UntilExpect is null ? null : ReadExpectOf(definition.UntilExpect, "untilExpect");
            return (x.Value, y.Value, expect);
        }

        private List<VlxElementSpec>? ReadBranch()
        {
            if (definition.Branch is not { Count: > 0 })
            {
                errors.Add(location, "brak pola 'branch' (wymagana niepusta lista elementów contact albo compare)");
                return null;
            }

            var ok = true;
            for (var k = 0; k < definition.Branch.Count; k++)
            {
                var type = definition.Branch[k]?.Type?.Trim().ToLowerInvariant();
                if (type is not ("contact" or "compare"))
                {
                    errors.Add(location, $"'branch', element {k + 1}: dozwolone tylko 'contact' i 'compare' (podano '{definition.Branch[k]?.Type}')");
                    ok = false;
                }
            }

            if (!ok)
            {
                return null;
            }

            var spec = ResolveSpec(new SubroutineDefinition
            {
                Name = SafeName,
                Rungs = [new RungDefinition { Elements = definition.Branch, Output = new ElementDefinition { Type = "coil", Operand = "MB 0" } }],
            });

            if (spec is not { Rungs: [{ } rung] })
            {
                return null;
            }

            var elements = new List<VlxElementSpec>();
            foreach (var item in rung.Items)
            {
                if (item is not VlxSingleItem single)
                {
                    errors.Add(location, "'branch' nie może zawierać zagnieżdżonych gałęzi");
                    return null;
                }

                elements.Add(single.Element);
            }

            return elements;
        }

        private ResolvedRungRef? ReadRung(RungReferenceDefinition? reference, string field, bool required)
        {
            if (reference is null)
            {
                if (required)
                {
                    errors.Add(location, $"brak pola '{field}' (wymagane: numer i komentarz szczebla)");
                }

                return null;
            }

            var ok = true;
            if (reference.Number is not >= 1)
            {
                errors.Add(location, $"'{field}': brak 'number' albo numer mniejszy niż 1");
                ok = false;
            }

            if (reference.Comment is null)
            {
                errors.Add(location, $"'{field}': brak 'comment' (komentarz-strażnik jest wymagany; pusty tekst oznacza szczebel bez komentarza)");
                ok = false;
            }

            if (!string.Equals(field, "rung", StringComparison.Ordinal))
            {
                return ok ? new ResolvedRungRef(reference.Number!.Value, reference.Comment!.Trim()) : null;
            }

            var (stripId, fingerprint, expectOk) = ReadRungExpect();
            return ok && expectOk
                ? new ResolvedRungRef(reference.Number!.Value, reference.Comment!.Trim(), stripId, fingerprint)
                : null;
        }

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // rungExpect bez żadnego pola, stripId < 1 albo odcisk w złym formacie to błąd manifestu (nie PRJ043), bo plan nie ma czego porównać.
        private (int? StripId, string? Fingerprint, bool Ok) ReadRungExpect()
        {
            var expect = definition.RungExpect;
            if (expect is null)
            {
                return (null, null, true);
            }

            var ok = true;
            if (expect.StripId is null && expect.Fingerprint is null)
            {
                errors.Add(location, "'rungExpect' wymaga co najmniej jednego pola: 'stripId' albo 'fingerprint'");
                return (null, null, false);
            }

            if (expect.StripId is < 1)
            {
                errors.Add(location, "'rungExpect.stripId' musi być liczbą >= 1");
                ok = false;
            }

            string? fingerprint = null;
            if (expect.Fingerprint is not null)
            {
                fingerprint = expect.Fingerprint.Trim().ToLowerInvariant();
                if (!VisiLogicGenerators.Core.Inspection.RungFingerprint.IsValid(fingerprint))
                {
                    errors.Add(location, "'rungExpect.fingerprint' musi mieć format 'fp1:' i 16 cyfr szesnastkowych (wartość z inspect --section ladder)");
                    ok = false;
                }
            }

            return (expect.StripId, fingerprint, ok);
        }

        private (ResolvedRungRef? Anchor, LadderPlacement Placement) ReadPlacement()
        {
            var count = (definition.Before is null ? 0 : 1) + (definition.After is null ? 0 : 1) + (definition.Position is null ? 0 : 1);
            if (count != 1)
            {
                errors.Add(location, "podaj dokładnie jedno z pól 'before', 'after' albo 'position'");
                return (null, LadderPlacement.None);
            }

            if (definition.Before is not null)
            {
                return (ReadRung(definition.Before, "before", required: true), LadderPlacement.Before);
            }

            if (definition.After is not null)
            {
                return (ReadRung(definition.After, "after", required: true), LadderPlacement.After);
            }

            if (!string.Equals(definition.Position?.Trim(), "end", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(location, $"'position' może mieć tylko wartość 'end' (podano '{definition.Position}')");
                return (null, LadderPlacement.None);
            }

            return (null, LadderPlacement.End);
        }

        private VlxSubroutineSpec? ReadRungs(int minimum, bool exact)
        {
            var count = definition.Rungs?.Count ?? 0;
            if (count < minimum || (exact && count != minimum))
            {
                errors.Add(location, exact
                    ? $"'rungs' musi zawierać dokładnie {minimum} szczebel"
                    : $"'rungs' musi zawierać co najmniej {minimum} szczebel");
                return null;
            }

            return ResolveSpec(new SubroutineDefinition { Name = SafeName, Rungs = definition.Rungs });
        }

        private VlxSubroutineSpec? ResolveSpec(SubroutineDefinition source)
        {
            try
            {
                var spec = source.Resolve(location);
                return spec with { OperandInfo = new Dictionary<(int TypeCode, int Address), VlxOperandInfo>(info) };
            }
            catch (DefinitionException ex)
            {
                Merge(errors, location, ex);
                return null;
            }
        }

        private (VlxElementSpec? Element, VlxSubroutineSpec? Spec) ReadElement()
        {
            var source = definition.Element;
            if (source is null)
            {
                errors.Add(location, "brak pola 'element' (wstawiany element: contact albo compare)");
                return (null, null);
            }

            var type = source.Type?.Trim().ToLowerInvariant();
            if (type is not ("contact" or "compare"))
            {
                errors.Add(location, $"wstawiany element musi mieć typ 'contact' albo 'compare' (podano '{source.Type}')");
                return (null, null);
            }

            var wrapper = new SubroutineDefinition
            {
                Name = SafeName,
                Rungs = [new RungDefinition { Elements = [source], Output = new ElementDefinition { Type = "coil", Operand = "MB 0" } }],
            };

            var spec = ResolveSpec(wrapper);
            return spec is { Rungs: [{ Items: [VlxSingleItem { Element: var element }] }] } ? (element, spec) : (null, null);
        }

        private (int X, int Y) ReadAt()
        {
            if (definition.At is null)
            {
                errors.Add(location, "brak pola 'at' (współrzędne x i y elementu)");
                return (0, 0);
            }

            var x = definition.At.X;
            var y = definition.At.Y;
            if (x is not >= 0 || y is not >= 0)
            {
                errors.Add(location, "'at' wymaga 'x' i 'y' (liczby całkowite >= 0)");
                return (0, 0);
            }

            return (x.Value, y.Value);
        }

        private ResolvedElementExpect? ReadExpect()
        {
            if (definition.Expect is null)
            {
                errors.Add(location, "brak pola 'expect' (wymagany co najmniej 'type')");
                return null;
            }

            return ReadExpectOf(definition.Expect, "expect");
        }

        private ResolvedElementExpect? ReadExpectOf(ElementExpectDefinition source, string field)
        {
            if (!VlxElementNames.TryGetCode(source.Type, out var code))
            {
                errors.Add(location, $"'{field}.type': nieznany typ '{source.Type}' (nazwy jak w poleceniu inspect --section ladder)");
                return null;
            }

            VlxValue? operand = null;
            if (!string.IsNullOrWhiteSpace(source.Operand))
            {
                operand = ReadValue(source.Operand, $"{field}.operand", allowConstant: true);
                if (operand is null)
                {
                    return null;
                }
            }

            return new ResolvedElementExpect(code, operand);
        }

        private LadderPin? ReadPin()
        {
            if (string.IsNullOrWhiteSpace(definition.Pin))
            {
                return null;
            }

            var text = definition.Pin.Trim().ToLowerInvariant();
            if (text == "out1")
            {
                return new LadderPin(true, 1);
            }

            if (text.Length == 3 && text.StartsWith("in", StringComparison.Ordinal) && char.IsAsciiDigit(text[2]) && text[2] - '0' is >= 1 and <= MaxPin)
            {
                return new LadderPin(false, text[2] - '0');
            }

            errors.Add(location, $"niepoprawny 'pin' '{definition.Pin}' (dozwolone: in1..in{MaxPin}, out1)");
            return null;
        }

        private VlxValue? ReadAddress(string? text, string field) => ReadValue(text, field, allowConstant: false);

        private VlxValue? ReadValue(string? text, string field, bool allowConstant)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                errors.Add(location, $"brak pola '{field}'");
                return null;
            }

            var trimmed = text.Trim();
            if (!char.IsAsciiLetter(trimmed[0]))
            {
                if (!allowConstant)
                {
                    errors.Add(location, $"'{field}': stała '{trimmed}' jest niedozwolona w tej pozycji (oczekiwano adresu operandu)");
                    return null;
                }

                if (!decimal.TryParse(trimmed, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
                {
                    errors.Add(location, $"'{field}': '{trimmed}' nie jest ani adresem operandu, ani liczbą");
                    return null;
                }

                return VlxValue.ForConstant(number);
            }

            if (!OperandAddress.TryParse(trimmed, out var address, out var error))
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
    }
}
