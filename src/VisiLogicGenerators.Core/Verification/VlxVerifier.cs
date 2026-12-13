using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Verification;

public sealed record VlxFunctionRow(int? FuncId, string? FuncName);

public sealed record VlxStripRow(int? StripId, int? SeqNum, int? IsReturnStrip);

public sealed record VlxElementRow(int? ElementId, int? StripId, int? ElementType, int? Xs, int? Ys, int? Dx, int? Dy);

public sealed record VlxBindingRow(int? ElementId, int? TypeCode, int? Address);

public sealed record VlxOperandRow(int? TypeCode, int? Address);

/// <summary>Zawartość pliku .vlx potrzebna do weryfikacji; wartości NULL z bazy są przenoszone jako null.</summary>
public sealed record VlxSnapshot(
    IReadOnlyList<VlxFunctionRow> Functions,
    IReadOnlyList<VlxStripRow> Strips,
    IReadOnlyList<VlxElementRow> Elements,
    IReadOnlyList<VlxBindingRow> Bindings,
    IReadOnlyList<VlxOperandRow> Operands);

/// <summary>Weryfikacja podprogramu .vlx: czysta logika reguł na <see cref="VlxSnapshot"/> oraz cienki czytnik bazy Jet.</summary>
public static class VlxVerifier
{
    /// <summary>Kolumna cewki w układzie sprzed beta.11; akceptowana z ostrzeżeniem VLX038.</summary>
    private const int LegacyCoilColumn = 74;

    public static VerificationReport VerifyFile(VisiLogicDatabaseOptions database, string path)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            var missing = new VerificationReport(path);
            missing.Error("VLX001", "Plik nie istnieje.");
            return missing;
        }

        return Verify(ReadSnapshot(database, path), path);
    }

    public static VerificationReport Verify(VlxSnapshot snapshot, string target = "vlx")
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var report = new VerificationReport(target);

        CheckFunction(snapshot, report);
        CheckStrips(snapshot, report);
        CheckElements(snapshot, report);
        CheckBindings(snapshot, report);

        if (report.IsValid)
        {
            report.Info(
                "VLX000",
                $"Pasków: {snapshot.Strips.Count}, elementów: {snapshot.Elements.Count}, powiązań: {snapshot.Bindings.Count}, operandów: {snapshot.Operands.Count}.");
        }

        return report;
    }

    private static void CheckFunction(VlxSnapshot snapshot, VerificationReport report)
    {
        if (snapshot.Functions.Count == 0)
        {
            report.Error("VLX010", "Brak rekordu w expimp_LdrFunctions.");
            return;
        }

        if (snapshot.Functions.Count > 1)
        {
            report.Warning("VLX011", $"expimp_LdrFunctions zawiera {snapshot.Functions.Count} rekordów (oczekiwano 1).");
        }

        var function = snapshot.Functions[0];
        if (function.FuncId is null)
        {
            report.Error("VLX012", "FuncID funkcji jest NULL.");
        }

        if (string.IsNullOrWhiteSpace(function.FuncName))
        {
            report.Error("VLX013", "Nazwa funkcji (FuncName) jest pusta.");
        }
    }

    private static void CheckStrips(VlxSnapshot snapshot, VerificationReport report)
    {
        if (snapshot.Strips.Any(s => s.StripId is null || s.SeqNum is null))
        {
            report.Error("VLX020", "Pasek z NULL w StripID lub SeqNum.");
        }

        var duplicated = snapshot.Strips.Where(s => s.StripId is not null).GroupBy(s => s.StripId).Where(g => g.Count() > 1).Select(g => g.Key);
        foreach (var id in duplicated)
        {
            report.Error("VLX021", $"Powtórzony StripID {id}.");
        }

        var returns = snapshot.Strips.Where(s => s.IsReturnStrip is not null and not 0).ToList();
        if (returns.Count != 1)
        {
            report.Error("VLX022", $"Oczekiwano dokładnie jednego Return Strip (IsReturnStrip = -1), znaleziono {returns.Count}.");
            return;
        }

        var lastSequence = snapshot.Strips.Where(s => s.SeqNum is not null).Max(s => s.SeqNum);
        if (returns[0].SeqNum != lastSequence)
        {
            report.Error("VLX023", "Return Strip nie jest ostatnim paskiem (SeqNum).");
        }
    }

    private static void CheckElements(VlxSnapshot snapshot, VerificationReport report)
    {
        var stripsById = snapshot.Strips.Where(s => s.StripId is not null).GroupBy(s => s.StripId!.Value).ToDictionary(g => g.Key, g => g.First());

        foreach (var duplicate in snapshot.Elements.Where(e => e.ElementId is not null).GroupBy(e => e.ElementId).Where(g => g.Count() > 1))
        {
            report.Error("VLX030", $"Powtórzony ElmntID {duplicate.Key}.");
        }

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Rung z odcinkami 101 ma gałęzie lub wyjścia równoległe w niższych rzędach (RungRow + suma wysokości elementów),
        // więc Ys > RungRow jest w nim poprawne; w rungach bez linii pionowych rząd nadal musi wynosić RungRow.
        var stripsWithBranches = snapshot.Elements
            .Where(e => e.StripId is not null && e.ElementType == (int)VlxOpcode.WireVertical)
            .Select(e => e.StripId!.Value)
            .ToHashSet();

        foreach (var element in snapshot.Elements)
        {
            var place = $"element {element.ElementId?.ToString(CultureInfo.InvariantCulture) ?? "NULL"}";
            if (element.ElementId is null || element.StripId is null || element.ElementType is null
                || element.Xs is null || element.Ys is null || element.Dx is null || element.Dy is null)
            {
                report.Error("VLX031", "Element z NULL w polach kluczowych lub geometrii.", place);
                continue;
            }

            if (!stripsById.TryGetValue(element.StripId.Value, out var strip))
            {
                report.Error("VLX032", $"Element wskazuje nieistniejący pasek {element.StripId}.", place);
                continue;
            }

            if (!VlxGeometry.IsKnownOpcode(element.ElementType.Value))
            {
                report.Warning("VLX033", $"Nieznany kod elementu {element.ElementType}.", place);
            }

            var isReturn = strip.IsReturnStrip is not null and not 0;
            var expectedRow = isReturn ? VlxGeometry.ReturnRow : VlxGeometry.RungRow;
            var rowAllowed = element.Ys == expectedRow
                || (!isReturn && element.Ys > expectedRow && stripsWithBranches.Contains(element.StripId.Value));
            if (!rowAllowed)
            {
                report.Warning("VLX034", $"Ys={element.Ys}, oczekiwano {expectedRow}.", place);
            }

            if (IsCoil(element.ElementType.Value) && element.Xs != VlxGeometry.CoilColumn)
            {
                // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
                // Cewka w kolumnie 74 to poprawny, lecz dawny układ (sprzed beta.11): ostrzeżenie VLX038 zamiast błędu VLX035.
                if (element.Xs == LegacyCoilColumn)
                {
                    report.Warning("VLX038", $"Układ sprzed beta.11 (cewka X {LegacyCoilColumn}); wygeneruj ponownie.", place);
                }
                else
                {
                    report.Error("VLX035", $"Cewka powinna mieć Xs={VlxGeometry.CoilColumn}, jest {element.Xs}.", place);
                }
            }
        }

        CheckOverlaps(snapshot, report);
        CheckJunctions(snapshot, report);
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // VLX037 (ostrzeżenie): odcinek 101 niedotykający końca linii 100 ani krawędzi elementu albo linia 100 przechodząca przez punkt styku
    // bez podziału; VisiLogic może wtedy narysować gałąź jako niepołączoną. Reguła wspólna z PRJ125 (LadderJunctionChecker).
    private static void CheckJunctions(VlxSnapshot snapshot, VerificationReport report)
    {
        var complete = snapshot.Elements
            .Where(e => e is { ElementId: not null, StripId: not null, ElementType: not null, Xs: not null, Ys: not null, Dx: not null, Dy: not null })
            .GroupBy(e => e.StripId!.Value);
        foreach (var strip in complete)
        {
            var geometry = strip
                .Select(e => new LadderGeometryElement(e.ElementId!.Value, e.ElementType!.Value, e.Xs!.Value, e.Ys!.Value, e.Dx!.Value, e.Dy!.Value))
                .ToList();
            foreach (var issue in LadderJunctionChecker.Check(geometry))
            {
                report.Warning("VLX037", $"Pasek {strip.Key}: {issue.Message}.", $"element {issue.ElementId}");
            }
        }
    }

    private static void CheckOverlaps(VlxSnapshot snapshot, VerificationReport report)
    {
        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Linie pionowe (101) mają Dx = 0 i zaczynają się w kolumnie, w której kończy lub zaczyna się linia pozioma, więc nie biorą udziału w kontroli zakładek.
        var complete = snapshot.Elements.Where(
            e => e is { ElementId: not null, StripId: not null, Xs: not null, Ys: not null, Dx: not null }
                && e.ElementType != (int)VlxOpcode.WireVertical);
        foreach (var group in complete.GroupBy(e => (e.StripId, e.Ys)))
        {
            var ordered = group.OrderBy(e => e.Xs).ToList();
            for (var i = 1; i < ordered.Count; i++)
            {
                // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
                // Koniec linii poziomej 100 to Xs + Dx; koniec pozostałych elementów to Xs + szerokość z geometrii (ich Dx nie jest szerokością).
                // Elementy stykające się (Xs następnego == koniec poprzedniego) nie są zakładką.
                var previous = ordered[i - 1];
                var previousEnd = previous.Xs!.Value + (previous.ElementType == (int)VlxOpcode.WireHorizontal
                    ? previous.Dx!.Value
                    : VlxGeometry.WidthOf(previous.ElementType ?? 0) ?? 0);
                if (ordered[i].Xs < previousEnd)
                {
                    report.Error(
                        "VLX036",
                        $"Elementy {ordered[i - 1].ElementId} i {ordered[i].ElementId} nakładają się w pasku {group.Key.StripId}.");
                }
            }
        }
    }

    private static void CheckBindings(VlxSnapshot snapshot, VerificationReport report)
    {
        var elementIds = snapshot.Elements.Where(e => e.ElementId is not null).Select(e => e.ElementId!.Value).ToHashSet();
        var registry = snapshot.Operands.Where(o => o.TypeCode is not null && o.Address is not null).Select(o => (o.TypeCode!.Value, o.Address!.Value)).ToHashSet();

        if (snapshot.Operands.Any(o => o.TypeCode is null || o.Address is null))
        {
            report.Error("VLX040", "Operand z NULL w OprndType lub OprndAddress.");
        }

        if (snapshot.Bindings.Count > 0 && snapshot.Operands.Count == 0)
        {
            report.Warning("VLX041", "Powiązania elementów istnieją, ale rejestr operandów jest pusty.");
        }

        foreach (var binding in snapshot.Bindings)
        {
            if (binding.ElementId is null || binding.TypeCode is null || binding.Address is null)
            {
                report.Error("VLX042", "Powiązanie z NULL w ElmntID, typie lub adresie operandu.");
                continue;
            }

            var place = $"element {binding.ElementId}";
            if (!elementIds.Contains(binding.ElementId.Value))
            {
                report.Error("VLX043", "Powiązanie wskazuje nieistniejący element.", place);
            }

            var type = binding.TypeCode.Value;
            var isSpecial = type is VlxOperandTypes.SubroutineCall or VlxOperandTypes.Constant;
            if (!VlxOperandTypes.IsKnownCode(type))
            {
                report.Warning("VLX044", $"Nieznany typ operandu {type}.", place);
            }
            else if (!isSpecial && binding.Address is < 0 or > 8191)
            {
                report.Error("VLX045", $"Adres operandu {binding.Address} poza zakresem 0..8191.", place);
            }

            if (!isSpecial && !registry.Contains((type, binding.Address.Value)))
            {
                report.Warning("VLX046", $"Operand typu {type}, adres {binding.Address} nie występuje w expimp_LdrOperands.", place);
            }
        }
    }

    private static bool IsCoil(int opcode) => opcode is (int)VlxOpcode.CoilDirect or (int)VlxOpcode.CoilInverted or (int)VlxOpcode.CoilSet
        or (int)VlxOpcode.CoilReset or (int)VlxOpcode.CoilToggle;

    public static VlxSnapshot ReadSnapshot(VisiLogicDatabaseOptions database, string path)
    {
        using var connection = database.OpenConnection(path, readOnly: true);
        return new VlxSnapshot(
            Query(connection, "SELECT FuncID, FuncName FROM expimp_LdrFunctions", r => new VlxFunctionRow(Int(r, 0), Str(r, 1))),
            Query(connection, "SELECT StripID, SeqNum, IsReturnStrip FROM expimp_LdrStrips", r => new VlxStripRow(Int(r, 0), Int(r, 1), Int(r, 2))),
            Query(
                connection,
                "SELECT ElmntID, StripID, ElmntType, Xs, Ys, Dx, Dy FROM expimp_LdrElements",
                r => new VlxElementRow(Int(r, 0), Int(r, 1), Int(r, 2), Int(r, 3), Int(r, 4), Int(r, 5), Int(r, 6))),
            Query(
                connection,
                "SELECT ElmntID, Elmnt_Oprnd_Type, Elmnt_Oprnd_Adrs FROM expimp_LdrElmsOprs",
                r => new VlxBindingRow(Int(r, 0), Int(r, 1), Int(r, 2))),
            Query(connection, "SELECT OprndType, OprndAddress FROM expimp_LdrOperands", r => new VlxOperandRow(Int(r, 0), Int(r, 1))));
    }

    private static List<T> Query<T>(OleDbConnection connection, string sql, Func<OleDbDataReader, T> map)
    {
        // [OSTRZEŻENIA I KONSEKWENCJE]
        // Zapytania są stałymi literałami bez danych użytkownika.
        using var command = new OleDbCommand(sql, connection);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    private static int? Int(OleDbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private static string? Str(OleDbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
}
