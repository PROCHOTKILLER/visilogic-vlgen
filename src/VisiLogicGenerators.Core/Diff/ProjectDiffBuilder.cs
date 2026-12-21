using System.Globalization;
using VisiLogicGenerators.Core.Inspection;

namespace VisiLogicGenerators.Core.Diff;

/// <summary>
/// Czysta funkcja porównania dwóch raportów odczytu (<see cref="InspectionReport"/>) bez dostępu do plików i bazy.
/// </summary>
/// <remarks>
/// [ARCHITEKTURA I ADR]
/// Rdzeń nie zna ścieżek ani gita: dostaje dwa gotowe raporty (strona „przed” i „po”), więc ten sam kod obsłuży porównanie
/// dwóch plików na dysku i wersji pobranej z repozytorium. Ekrany porównujemy tylko wtedy, gdy raporty niosą szczegóły elementów
/// (<see cref="DisplayInfo.Details"/>); drabinkę tylko, gdy raporty zawierają sekcję ladder.
/// </remarks>
public static partial class ProjectDiffBuilder
{
    public static ProjectDiffReport Build(InspectionReport before, InspectionReport after, DiffSections sections = DiffSections.All)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        return new ProjectDiffReport(
            before.File,
            after.File,
            sections.HasFlag(DiffSections.Operands) ? BuildOperands(before, after) : null,
            sections.HasFlag(DiffSections.Ladder) ? BuildLadder(before, after) : null,
            sections.HasFlag(DiffSections.Displays) ? BuildDisplays(before, after) : null,
            sections.HasFlag(DiffSections.Hardware) ? BuildHardware(before, after) : null);
    }

    /// <summary>Liczniki różnic na sekcję (klucze camelCase, np. <c>ladderAddedRungs</c>) oraz suma <c>differences</c>.</summary>
    public static IReadOnlyDictionary<string, int> Count(ProjectDiffReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        if (report.Operands is { } operands)
        {
            counts["operandsAdded"] = operands.Added.Count;
            counts["operandsRemoved"] = operands.Removed.Count;
            counts["operandsChanged"] = operands.Changed.Count;
        }

        if (report.Ladder is { } ladder)
        {
            counts["ladderAddedSubroutines"] = ladder.AddedSubroutines.Count;
            counts["ladderRemovedSubroutines"] = ladder.RemovedSubroutines.Count;
            counts["ladderAddedRungs"] = ladder.Subroutines.Sum(s => s.Added.Count);
            counts["ladderRemovedRungs"] = ladder.Subroutines.Sum(s => s.Removed.Count);
            counts["ladderChangedRungs"] = ladder.Subroutines.Sum(s => s.Changed.Count);
            counts["ladderCommentChanged"] = ladder.Subroutines.Sum(s => s.CommentChanged.Count);
            counts["ladderMovedRungs"] = ladder.Subroutines.Sum(s => s.Moved.Count);
            counts["ladderTransferredRungs"] = ladder.Transferred.Count;
        }

        if (report.Displays is { } displays)
        {
            counts["displaysAdded"] = displays.Added.Count;
            counts["displaysRemoved"] = displays.Removed.Count;
            counts["displaysRenamed"] = displays.Renamed.Count;
            counts["displayElementsAdded"] = displays.ElementsAdded.Count;
            counts["displayElementsRemoved"] = displays.ElementsRemoved.Count;
            counts["displayElementsChanged"] = displays.ElementsChanged.Count;
        }

        if (report.Hardware is { } hardware)
        {
            counts["hardwareElementsAdded"] = hardware.ElementsAdded.Count;
            counts["hardwareElementsRemoved"] = hardware.ElementsRemoved.Count;
            counts["hardwareElementsChanged"] = hardware.ElementsChanged.Count + (hardware.PlcModel is null ? 0 : 1);
            counts["hardwareAssignmentsAdded"] = hardware.AssignmentsAdded.Count;
            counts["hardwareAssignmentsRemoved"] = hardware.AssignmentsRemoved.Count;
            counts["hardwareAssignmentsChanged"] = hardware.AssignmentsChanged.Count;
        }

        counts["differences"] = counts.Values.Sum();
        return counts;
    }

    // ---------------------------------------------------------------- narzędzia wspólne

    private static string? Text(int? value) => value?.ToString(CultureInfo.InvariantCulture);

    private static string? Text(bool? value) => value is { } flag ? (flag ? "true" : "false") : null;

    private static void Compare(List<DiffFieldChange> changes, string field, string? before, string? after)
    {
        if (!string.Equals(before, after, StringComparison.Ordinal))
        {
            changes.Add(new DiffFieldChange(field, before, after));
        }
    }

    // ---------------------------------------------------------------- operandy

    private static DiffOperands BuildOperands(InspectionReport before, InspectionReport after)
    {
        var left = FlattenOperands(before);
        var right = FlattenOperands(after);

        var added = right
            .Where(p => !left.ContainsKey(p.Key))
            .Select(p => new DiffOperandRef(p.Key.Type, p.Key.Address, p.Value.Description))
            .ToList();
        var removed = left
            .Where(p => !right.ContainsKey(p.Key))
            .Select(p => new DiffOperandRef(p.Key.Type, p.Key.Address, p.Value.Description))
            .ToList();

        var changed = new List<DiffOperandChange>();
        foreach (var (key, current) in right)
        {
            if (!left.TryGetValue(key, out var previous))
            {
                continue;
            }

            var fields = new List<DiffFieldChange>();
            Compare(fields, "description", previous.Description, current.Description);
            Compare(fields, "powerUp", previous.PowerUp, current.PowerUp);
            Compare(fields, "ladderRefs", Text(previous.LadderRefs), Text(current.LadderRefs));
            Compare(fields, "hmiRefs", Text(previous.HmiRefs), Text(current.HmiRefs));
            Compare(fields, "hardwareIo", Text(previous.HardwareIo), Text(current.HardwareIo));
            if (fields.Count > 0)
            {
                changed.Add(new DiffOperandChange(key.Type, key.Address, fields));
            }
        }

        return new DiffOperands(added, removed, changed);
    }

    // Słownik zachowuje kolejność z raportu (typ według kolejności VisiLogic, potem adres).
    private static Dictionary<(string Type, int Address), OperandInfo> FlattenOperands(InspectionReport report)
    {
        var map = new Dictionary<(string Type, int Address), OperandInfo>();
        foreach (var type in report.Operands ?? [])
        {
            foreach (var item in type.Items)
            {
                map.TryAdd((type.Type, item.Address), item);
            }
        }

        return map;
    }

    // ---------------------------------------------------------------- drabinka

    private static DiffLadder BuildLadder(InspectionReport before, InspectionReport after)
    {
        var left = IndexSubroutines(before);
        var right = IndexSubroutines(after);

        var addedSubroutines = right
            .Where(p => !left.ContainsKey(p.Key))
            .Select(p => new DiffSubroutineRef(p.Value.Name, p.Value.Rungs.Count))
            .ToList();
        var removedSubroutines = left
            .Where(p => !right.ContainsKey(p.Key))
            .Select(p => new DiffSubroutineRef(p.Value.Name, p.Value.Rungs.Count))
            .ToList();

        var diffs = new List<DiffLadderSubroutine>();
        foreach (var (key, current) in right)
        {
            if (left.TryGetValue(key, out var previous))
            {
                diffs.Add(BuildSubroutine(previous, current));
            }
        }

        var transferred = FindTransfers(diffs);
        var subroutines = new List<DiffLadderSubroutine>();
        foreach (var diff in diffs)
        {
            var trimmed = transferred.Count == 0
                ? diff
                : diff with
                {
                    Added = diff.Added.Where(r => !transferred.Any(t => t.StripId == r.StripId && t.ToSubroutine == diff.Name)).ToList(),
                    Removed = diff.Removed.Where(r => !transferred.Any(t => t.StripId == r.StripId && t.FromSubroutine == diff.Name)).ToList(),
                };
            if (trimmed.Added.Count + trimmed.Removed.Count + trimmed.Changed.Count + trimmed.CommentChanged.Count + trimmed.Moved.Count > 0)
            {
                subroutines.Add(trimmed);
            }
        }

        return new DiffLadder(addedSubroutines, removedSubroutines, subroutines, transferred);
    }

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // StripID jest unikalny w całym projekcie, więc szczebel usunięty z jednego podprogramu i dodany w innym o tym samym StripID
    // to przeniesienie (operacja move z toSubroutine), a nie usunięcie i dodanie. Szczeble bez StripID (numer ujemny w kluczu)
    // nie są parowane między podprogramami, bo ich klucz zależy od numeru w podprogramie.
    private static List<DiffRungTransfer> FindTransfers(List<DiffLadderSubroutine> diffs)
    {
        var removed = new Dictionary<int, (string Subroutine, DiffRungRef Rung)>();
        foreach (var diff in diffs)
        {
            foreach (var rung in diff.Removed.Where(r => r.StripId >= 0))
            {
                removed.TryAdd(rung.StripId, (diff.Name, rung));
            }
        }

        var result = new List<DiffRungTransfer>();
        foreach (var diff in diffs)
        {
            foreach (var rung in diff.Added.Where(r => r.StripId >= 0))
            {
                if (removed.TryGetValue(rung.StripId, out var origin) && !string.Equals(origin.Subroutine, diff.Name, StringComparison.OrdinalIgnoreCase))
                {
                    var changed = !string.Equals(origin.Rung.Fingerprint, rung.Fingerprint, StringComparison.Ordinal);
                    result.Add(new DiffRungTransfer(rung.StripId, origin.Subroutine, diff.Name, origin.Rung.Number, rung.Number, changed));
                }
            }
        }

        return result;
    }

    private static Dictionary<string, LadderSubroutineInfo> IndexSubroutines(InspectionReport report)
    {
        var map = new Dictionary<string, LadderSubroutineInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var subroutine in report.Ladder ?? [])
        {
            map.TryAdd(subroutine.Name, subroutine);
        }

        return map;
    }

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Szczeble parujemy po StripID w obrębie podprogramu. Numer szczebla w pliku nie jest tożsamością (wstawienie lub usunięcie
    // szczebla przenumerowuje kolejne), dlatego "moved" oznacza zmianę kolejności względem innych wspólnych szczebli:
    // szczeble spoza najdłuższego podciągu zachowanej kolejności (LIS) to minimalny zbiór przesuniętych.
    // Zmiana treści = inny odcisk; listy linii to różnica multizbiorów linii kanonicznych, więc kolejność linii nie ma znaczenia.
    private static DiffLadderSubroutine BuildSubroutine(LadderSubroutineInfo before, LadderSubroutineInfo after)
    {
        var left = IndexRungs(before);
        var right = IndexRungs(after);
        var movedKeys = FindMovedRungs(left, right);

        var added = right
            .Where(p => !left.ContainsKey(p.Key))
            .Select(p => ToRef(p.Value))
            .ToList();
        var removed = left
            .Where(p => !right.ContainsKey(p.Key))
            .Select(p => ToRef(p.Value))
            .ToList();

        var changed = new List<DiffRungChange>();
        var comments = new List<DiffRungComment>();
        var moved = new List<DiffRungMove>();
        foreach (var (stripId, current) in right)
        {
            if (!left.TryGetValue(stripId, out var previous))
            {
                continue;
            }

            var (linesAdded, linesRemoved) = DiffLines(RungLines(previous), RungLines(current));
            var contentChanged = previous.Fingerprint is null && current.Fingerprint is null
                ? linesAdded.Count + linesRemoved.Count > 0
                : !string.Equals(previous.Fingerprint, current.Fingerprint, StringComparison.Ordinal);
            if (contentChanged)
            {
                changed.Add(new DiffRungChange(
                    stripId,
                    previous.Number,
                    current.Number,
                    previous.Fingerprint,
                    current.Fingerprint,
                    linesAdded,
                    linesRemoved));
            }

            if (!string.Equals(previous.Comment, current.Comment, StringComparison.Ordinal))
            {
                comments.Add(new DiffRungComment(stripId, current.Number, previous.Comment, current.Comment));
            }

            if (movedKeys.Contains(stripId))
            {
                moved.Add(new DiffRungMove(stripId, previous.Number, current.Number));
            }
        }

        return new DiffLadderSubroutine(after.Name, added, removed, changed, comments, moved);
    }

    private static HashSet<int> FindMovedRungs(Dictionary<int, LadderRungInfo> left, Dictionary<int, LadderRungInfo> right)
    {
        var beforeRank = new Dictionary<int, int>();
        var rank = 0;
        foreach (var (key, _) in left.Where(p => right.ContainsKey(p.Key)).OrderBy(p => p.Value.Number))
        {
            beforeRank[key] = rank++;
        }

        var keys = right.Where(p => left.ContainsKey(p.Key)).OrderBy(p => p.Value.Number).Select(p => p.Key).ToArray();
        var sequence = keys.Select(k => beforeRank[k]).ToArray();
        var stable = LongestIncreasingIndexes(sequence);

        var moved = new HashSet<int>();
        for (var i = 0; i < keys.Length; i++)
        {
            if (!stable.Contains(i))
            {
                moved.Add(keys[i]);
            }
        }

        return moved;
    }

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Najdłuższy podciąg rosnący w O(n log n): tails[k] to indeks najmniejszego zakończenia podciągu długości k + 1,
    // previous[i] wskazuje poprzednika i w podciągu; odtworzenie idzie wstecz od ostatniego zakończenia.
    private static HashSet<int> LongestIncreasingIndexes(int[] values)
    {
        var tails = new List<int>();
        var previous = new int[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            var low = 0;
            var high = tails.Count;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (values[tails[middle]] < values[i])
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            previous[i] = low > 0 ? tails[low - 1] : -1;
            if (low == tails.Count)
            {
                tails.Add(i);
            }
            else
            {
                tails[low] = i;
            }
        }

        var result = new HashSet<int>();
        for (var k = tails.Count > 0 ? tails[^1] : -1; k >= 0; k = previous[k])
        {
            result.Add(k);
        }

        return result;
    }

    // Szczebel bez StripID (odczyt starszego źródła) dostaje klucz ujemny z numeru, więc nie koliduje z prawdziwymi identyfikatorami.
    private static Dictionary<int, LadderRungInfo> IndexRungs(LadderSubroutineInfo subroutine)
    {
        var map = new Dictionary<int, LadderRungInfo>();
        foreach (var rung in subroutine.Rungs)
        {
            map.TryAdd(rung.StripId ?? -rung.Number, rung);
        }

        return map;
    }

    private static DiffRungRef ToRef(LadderRungInfo rung) =>
        new(rung.StripId ?? -rung.Number, rung.Number, rung.Comment, rung.Fingerprint);

    /// <summary>Linia kanoniczna elementu szczebla: <c>E|typ|x|y|dx|dy|flow|pin=operand;pin=operand</c> (pominięte Dx/Dy/Flow to 0).</summary>
    internal static string RungLine(LadderElementInfo element)
    {
        var head = string.Create(
            CultureInfo.InvariantCulture,
            $"E|{element.Type}|{element.X}|{element.Y}|{element.Dx ?? 0}|{element.Dy ?? 0}|{element.Flow ?? 0}|");
        return head + string.Join(';', element.Operands.Select(o => o.Pin + "=" + o.Operand));
    }

    private static List<string> RungLines(LadderRungInfo rung) => rung.Elements.Select(RungLine).ToList();

    // Różnica multizbiorów: linie, które w "po" nie mają pary w "przed" (dodane), i odwrotnie (usunięte); wynik posortowany porządkowo.
    private static (List<string> Added, List<string> Removed) DiffLines(List<string> before, List<string> after)
    {
        var remaining = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in before)
        {
            remaining[line] = remaining.GetValueOrDefault(line) + 1;
        }

        var added = new List<string>();
        foreach (var line in after)
        {
            if (remaining.TryGetValue(line, out var count) && count > 0)
            {
                remaining[line] = count - 1;
            }
            else
            {
                added.Add(line);
            }
        }

        var removed = new List<string>();
        foreach (var (line, count) in remaining)
        {
            for (var i = 0; i < count; i++)
            {
                removed.Add(line);
            }
        }

        added.Sort(StringComparer.Ordinal);
        removed.Sort(StringComparer.Ordinal);
        return (added, removed);
    }
}
