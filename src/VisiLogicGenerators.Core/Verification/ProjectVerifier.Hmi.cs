using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Projects;

namespace VisiLogicGenerators.Core.Verification;

/// <summary>Kontrole układu i spójności elementów HMI: mieszczenie tekstów, nakładanie, kolumny lustrzane i zdublowany dotyk (PRJ133-PRJ137).</summary>
public static partial class ProjectVerifier
{
    private const int PurposeTouch = 2;
    private const int PurposeVisibility = 5;
    private const int TouchKeypadEntry = -2;
    private const int FlatTextMargin = 2;
    private const int Flat3DWidthMargin = 8;
    private const int Flat3DHeightMargin = 7;
    private const int MaxTextInMessage = 30;
    private const int MaxListedDisplays = 5;

    private static readonly HashSet<int> LayoutTypes = new() { HmiCodes.Label, HmiCodes.Variable, HmiCodes.Button };

    private static readonly string[] BinaryTextKeys = ["txt_1", "txt_2"];

    private static readonly string[] LayoutRequiredColumns = ["ID", "DisplayID", "Type", "Xs", "Ys", "Dx", "Dy"];

    private static readonly string[] LayoutOptionalColumns = ["VarType", "Flat3D", "FontNumber", "TouchOprndAddr", "VisibleOpAddr", "Binary", "Text"];

    private static string Inv(int value) => value.ToString(CultureInfo.InvariantCulture);

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Wymagany rozmiar elementu to wymiar tekstu w czcionce elementu plus ramka: Flat3D != 0 daje Dx >= w + 8 i Dy >= h + 7,
    // płaski tekst statyczny (typ 4) Dx >= w + 2, pozostałe płaskie Dx >= w; wysokość płaskiego wymaga Dy >= h.
    // Tekst zmiennej dwustanowej (VarType 2) mierzony jest szerszym ze stanów txt_1 i txt_2 w czcionce drawingtext_fontnumber,
    // zmiennej liczbowej (VarType 8) tekstem format + postfix w czcionce fontnumber; pozostałe zmienne są pomijane.
    private static void CheckHmiText(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        if (!snapshot.Scope.HmiLayout || !snapshot.Scope.HmiText || snapshot.HmiLayout.Count == 0)
        {
            return;
        }

        var fonts = new Dictionary<int, VerifyFontRow>();
        foreach (var font in snapshot.Fonts)
        {
            fonts.TryAdd(font.FontCrc, font);
        }

        var metricsCache = new Dictionary<int, HmiFontMetrics?>();
        var unknownFonts = new SortedDictionary<int, List<int>>();

        foreach (var element in snapshot.HmiLayout.Where(e => LayoutTypes.Contains(e.Type)).OrderBy(e => e.DisplayId).ThenBy(e => e.Id))
        {
            var source = ReadFitSource(element);
            if (source is null)
            {
                continue;
            }

            if (!metricsCache.TryGetValue(source.FontNumber, out var metrics))
            {
                metrics = fonts.TryGetValue(source.FontNumber, out var row) && row.Header is { } header ? HmiFontMetrics.Parse(header) : null;
                metricsCache[source.FontNumber] = metrics;
            }

            if (metrics is null)
            {
                if (!unknownFonts.TryGetValue(source.FontNumber, out var ids))
                {
                    ids = [];
                    unknownFonts[source.FontNumber] = ids;
                }

                ids.Add(element.Id);
                continue;
            }

            var widest = source.Texts.OrderByDescending(metrics.Measure).First();
            var width = metrics.Measure(widest);
            var requiredDx = element.Flat3D != 0 ? width + Flat3DWidthMargin : element.Type == HmiCodes.Label ? width + FlatTextMargin : width;
            var requiredDy = element.Flat3D != 0 ? metrics.Height + Flat3DHeightMargin : metrics.Height;
            if (element.Dx >= requiredDx && element.Dy >= requiredDy)
            {
                continue;
            }

            var shown = widest.Length > MaxTextInMessage ? widest[..MaxTextInMessage] + "..." : widest;
            report.Warning(
                ProjectIssueCodes.VerifyHmiTextOverflow,
                $"Element HMI {Inv(element.Id)} (ekran {Inv(element.DisplayId)}): tekst „{shown}” nie mieści się: Dx {Inv(element.Dx)}/wymagane {Inv(requiredDx)}, Dy {Inv(element.Dy)}/wymagane {Inv(requiredDy)}.");
        }

        foreach (var (fontNumber, ids) in unknownFonts)
        {
            var sample = string.Join(", ", ids.Take(MaxListedIds).Select(Inv));
            var suffix = ids.Count > MaxListedIds ? $" i {Inv(ids.Count - MaxListedIds)} kolejnych" : string.Empty;
            report.Warning(
                ProjectIssueCodes.VerifyHmiFontUnknown,
                $"Czcionka {Inv(fontNumber)} nie występuje w tblFonts albo ma uszkodzony FontHeader; nie sprawdzono mieszczenia tekstu elementów: {Inv(ids.Count)} (ID: {sample}{suffix}).");
        }
    }

    private sealed record FitSource(IReadOnlyList<string> Texts, int FontNumber);

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Uszkodzony property bag albo brak tekstu oznacza pominięcie elementu (bez ostrzeżenia): nie ma czego mierzyć,
    // a poprawność samego bagu bada osobna kontrola ekranów.
    private static FitSource? ReadFitSource(VerifyHmiLayoutRow element)
    {
        if (element.Type != HmiCodes.Variable)
        {
            var text = (element.Text ?? string.Empty).TrimEnd('\0');
            return text.Length == 0 ? null : new FitSource([text], element.FontNumber);
        }

        if (element.VarType != HmiCodes.VarBinaryText && element.VarType != HmiCodes.VarNumeric)
        {
            return null;
        }

        var bag = ReadBag(element.Binary);
        if (bag.Count == 0)
        {
            return null;
        }

        if (element.VarType == HmiCodes.VarBinaryText)
        {
            var texts = new List<string>();
            foreach (var key in BinaryTextKeys)
            {
                if (bag.TryGetValue(key, out var value) && value.Length > 0)
                {
                    texts.Add(value);
                }
            }

            return texts.Count == 0 ? null : new FitSource(texts, BagFont(bag, "drawingtext_fontnumber", element.FontNumber));
        }

        var numeric = bag.GetValueOrDefault("format", string.Empty) + bag.GetValueOrDefault("postfix", string.Empty);
        return numeric.Length == 0 ? null : new FitSource([numeric], BagFont(bag, "fontnumber", element.FontNumber));
    }

    private static int BagFont(Dictionary<string, string> bag, string key, int fallback) =>
        bag.TryGetValue(key, out var text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : fallback;

    private static Dictionary<string, string> ReadBag(byte[]? binary)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (binary is not { Length: > 0 })
        {
            return result;
        }

        IReadOnlyList<HmiPropertyBag.BagEntry> entries;
        try
        {
            entries = HmiPropertyBag.Parse(binary);
        }
        catch (InvalidDataException)
        {
            return result;
        }

        foreach (var entry in entries)
        {
            var value = entry.TextValue ?? entry.IntValue?.ToString(CultureInfo.InvariantCulture);
            if (value is not null)
            {
                result.TryAdd(entry.Name, value);
            }
        }

        return result;
    }

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Dwa prostokąty nakładają się, gdy ich przecięcie ma niepustą powierzchnię: a.Xs < b.Xs + b.Dx i b.Xs < a.Xs + a.Dx
    // oraz to samo dla osi Y. Styk krawędzi nie jest nakładaniem. Para jest liczona raz (a.ID < b.ID).
    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Elementy z różnymi operandami widoczności (cel 5) w tym samym miejscu to natywny wzorzec VisiLogic (komunikaty
    // i przyciski zamienne pokazywane naprzemiennie), więc taka para nie jest nakładaniem. Ten sam operand widoczności
    // albo warunek tylko po jednej stronie dalej daje ostrzeżenie, bo oba elementy mogą być widoczne jednocześnie.
    private static void CheckHmiOverlap(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        if (!snapshot.Scope.HmiLayout || snapshot.HmiLayout.Count == 0)
        {
            return;
        }

        var visibility = new Dictionary<int, VerifyHmiPurposeRow>();
        foreach (var row in snapshot.HmiPurposes.Where(p => p.Purpose == PurposeVisibility))
        {
            visibility.TryAdd(row.ElementId, row);
        }

        foreach (var display in snapshot.HmiLayout
                     .Where(e => LayoutTypes.Contains(e.Type) && e.Dx > 0 && e.Dy > 0)
                     .GroupBy(e => e.DisplayId)
                     .OrderBy(g => g.Key))
        {
            var items = display.OrderBy(e => e.Id).ToList();
            var pairs = new List<string>();
            var count = 0;
            for (var i = 0; i < items.Count; i++)
            {
                for (var j = i + 1; j < items.Count; j++)
                {
                    var a = items[i];
                    var b = items[j];
                    if (a.Xs < b.Xs + b.Dx && b.Xs < a.Xs + a.Dx && a.Ys < b.Ys + b.Dy && b.Ys < a.Ys + a.Dy
                        && !HaveExclusiveVisibility(a, b, visibility))
                    {
                        count++;
                        if (pairs.Count < MaxListedIds)
                        {
                            pairs.Add($"{Inv(a.Id)}/{Inv(b.Id)}");
                        }
                    }
                }
            }

            if (count == 0)
            {
                continue;
            }

            var suffix = count > MaxListedIds ? $" i {Inv(count - MaxListedIds)} kolejnych" : string.Empty;
            report.Warning(
                ProjectIssueCodes.VerifyHmiOverlap,
                $"Ekran {Inv(display.Key)}: nakładające się elementy tekstu, zmiennych i przycisków: {Inv(count)} par (ID: {string.Join(", ", pairs)}{suffix}).");
        }
    }

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Operand widoczności bierzemy z HMI_Operands (typ i adres); bez wiersza celu 5 z kolumny lustrzanej VisibleOpAddr (sam adres).
    // Para jest rozłączna, gdy oba elementy mają warunek i operandy są różne; przy znanym typie tylko po jednej stronie
    // porównywany jest sam adres.
    private static bool HaveExclusiveVisibility(VerifyHmiLayoutRow a, VerifyHmiLayoutRow b, Dictionary<int, VerifyHmiPurposeRow> visibility)
    {
        var hasA = visibility.TryGetValue(a.Id, out var rowA);
        var hasB = visibility.TryGetValue(b.Id, out var rowB);
        var addressA = hasA ? rowA!.Address : a.VisibleOpAddr;
        var addressB = hasB ? rowB!.Address : b.VisibleOpAddr;
        if (addressA < 0 || addressB < 0)
        {
            return false;
        }

        return hasA && hasB
            ? rowA!.Type != rowB!.Type || addressA != addressB
            : addressA != addressB;
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Kolumny lustrzane elementu (TouchOprndAddr, VisibleOpAddr) muszą wskazywać ten sam operand co wiersze HMI_Operands
    // o celu 2 (dotyk) i 5 (widoczność); rozjazd powoduje, że VisiLogic zachowuje się inaczej niż pokazuje edytor.
    private static void CheckHmiMirrors(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        if (!snapshot.Scope.HmiLayout || !snapshot.Scope.HmiMirror || snapshot.HmiLayout.Count == 0)
        {
            return;
        }

        var touch = new Dictionary<int, int>();
        var visibility = new Dictionary<int, int>();
        foreach (var row in snapshot.HmiPurposes)
        {
            if (row.Purpose == PurposeTouch)
            {
                touch.TryAdd(row.ElementId, row.Address);
            }
            else if (row.Purpose == PurposeVisibility)
            {
                visibility.TryAdd(row.ElementId, row.Address);
            }
        }

        var touchMismatch = new List<int>();
        var visibleMismatch = new List<int>();
        foreach (var element in snapshot.HmiLayout.OrderBy(e => e.Id))
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // -2 oznacza pole wpisu z klawiatury: jest poprawne zarówno z wierszem celu 2, jak i bez niego (ta sama reguła co w planerze edycji HMI).
            var touchOk = element.TouchOprndAddr == TouchKeypadEntry
                || (touch.TryGetValue(element.Id, out var touchAddress)
                    ? element.TouchOprndAddr == touchAddress
                    : element.TouchOprndAddr == -1);
            if (!touchOk)
            {
                touchMismatch.Add(element.Id);
            }

            var visibleOk = visibility.TryGetValue(element.Id, out var visibleAddress)
                ? element.VisibleOpAddr == visibleAddress
                : element.VisibleOpAddr == -1;
            if (!visibleOk)
            {
                visibleMismatch.Add(element.Id);
            }
        }

        Report(report, ProjectIssueCodes.VerifyHmiMirrorMismatch, "TouchOprndAddr różni się od operandu dotyku w HMI_Operands (cel 2), elementów HMI", touchMismatch);
        Report(report, ProjectIssueCodes.VerifyHmiMirrorMismatch, "VisibleOpAddr różni się od operandu widoczności w HMI_Operands (cel 5), elementów HMI", visibleMismatch);
    }

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Dwa elementy tego samego ekranu z tym samym bitem MB w kolumnie dotyku to konflikt operandu dotyku:
    // VisiLogic (Build All) odrzuci projekt z komunikatem o tym samym adresie operandu dotyku.
    private static void CheckHmiDuplicateTouch(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        if (!snapshot.Scope.HmiLayout || !snapshot.Scope.HmiMirror || snapshot.HmiLayout.Count == 0)
        {
            return;
        }

        var listed = 0;
        foreach (var group in snapshot.HmiLayout
                     .Where(e => e.TouchOprndAddr >= 0)
                     .GroupBy(e => (e.DisplayId, Address: e.TouchOprndAddr))
                     .Where(g => g.Count() > 1)
                     .OrderBy(g => g.Key.DisplayId)
                     .ThenBy(g => g.Key.Address))
        {
            if (++listed > MaxListedDisplays)
            {
                continue;
            }

            var ids = group.Select(e => e.Id).Order().ToList();
            var sample = string.Join(", ", ids.Take(MaxListedIds).Select(Inv));
            var suffix = ids.Count > MaxListedIds ? $" i {Inv(ids.Count - MaxListedIds)} kolejnych" : string.Empty;
            report.Error(
                ProjectIssueCodes.VerifyHmiDuplicateTouch,
                $"Ekran {Inv(group.Key.DisplayId)}: operand dotyku MB{Inv(group.Key.Address)} jest użyty przez {Inv(ids.Count)} elementów (ID: {sample}{suffix}); VisiLogic odrzuci projekt (taki sam adres operandu dotyku).");
        }

        if (listed > MaxListedDisplays)
        {
            report.Error(
                ProjectIssueCodes.VerifyHmiDuplicateTouch,
                $"Zdublowanych operandów dotyku jest więcej: pokazano {Inv(MaxListedDisplays)} z {Inv(listed)}.");
        }
    }

    // [OPTYMALIZACJA WYDAJNOŚCI (PERFORMANCE)]
    // Jedno zapytanie o układ wszystkich elementów (z kolumnami zależnymi od schematu) zamiast zapytania na element;
    // nazwy kolumn pochodzą ze stałych list, nie z danych wejściowych.
    private static List<VerifyHmiLayoutRow> ReadHmiLayout(OleDbConnection connection, ProjectSchemaProfile profile)
    {
        if (!LayoutRequiredColumns.All(c => profile.HasColumn("HMI_Elements", c)))
        {
            return [];
        }

        var columns = new List<string>(LayoutRequiredColumns);
        columns.AddRange(LayoutOptionalColumns.Where(c => profile.HasColumn("HMI_Elements", c)));
        var sql = "SELECT " + string.Join(", ", columns.Select(c => "[" + c + "]")) + " FROM HMI_Elements";

        int IntAt(OleDbDataReader r, string name, int fallback)
        {
            var index = columns.IndexOf(name);
            return index < 0 || r.IsDBNull(index) ? fallback : ProjectDb.ToInt(r[index]);
        }

        return ProjectDb.Query(
            connection,
            sql,
            r =>
            {
                var binaryIndex = columns.IndexOf("Binary");
                var textIndex = columns.IndexOf("Text");
                return new VerifyHmiLayoutRow(
                    IntAt(r, "ID", 0),
                    IntAt(r, "DisplayID", 0),
                    IntAt(r, "Type", 0),
                    IntAt(r, "VarType", 0),
                    IntAt(r, "Xs", 0),
                    IntAt(r, "Ys", 0),
                    IntAt(r, "Dx", 0),
                    IntAt(r, "Dy", 0),
                    IntAt(r, "Flat3D", 0),
                    IntAt(r, "FontNumber", 0),
                    IntAt(r, "TouchOprndAddr", -1),
                    IntAt(r, "VisibleOpAddr", -1),
                    binaryIndex >= 0 && r[binaryIndex] as byte[] is { } binary ? binary : null,
                    textIndex >= 0 && !r.IsDBNull(textIndex) ? ProjectDb.ToText(r[textIndex]) : null);
            });
    }

    private static List<VerifyHmiPurposeRow> ReadHmiPurposes(OleDbConnection connection, ProjectSchemaProfile profile)
    {
        if (!profile.HasColumn("HMI_Operands", "ElementID") || !profile.HasColumn("HMI_Operands", "OprndPurpose"))
        {
            return [];
        }

        return ProjectDb.Query(
            connection,
            "SELECT ElementID, OprndPurpose, OprndType, OprndAddr FROM HMI_Operands",
            r => new VerifyHmiPurposeRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToInt(r[2]), ProjectDb.ToInt(r[3])));
    }

    private static List<VerifyFontRow> ReadFonts(OleDbConnection connection, ProjectSchemaProfile profile)
    {
        if (!profile.HasColumn("tblFonts", "FontCRC") || !profile.HasColumn("tblFonts", "FontHeader"))
        {
            return [];
        }

        return ProjectDb.Query(
            connection,
            "SELECT FontCRC, FontHeader FROM tblFonts",
            r => new VerifyFontRow(ProjectDb.ToInt(r[0]), r[1] as byte[]));
    }
}
