using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Verification;

/// <summary>Ustawienia weryfikatora projektu; limit historii trendów domyślnie wynika z modelu V350.</summary>
public sealed record ProjectVerifyOptions(int TrendHistoryLimit = ProjectManifest.DefaultTrendHistoryLimit);

/// <summary>
/// Funkcja projektu; <see cref="FunctionType"/> wg <c>LdrFunctions</c>: 1 = start modułu (<c>_Start</c>, bez Return Strip),
/// 2 = procedura główna, 3 = podprogram użytkownika.
/// </summary>
public sealed record VerifyFunctionRow(int FuncId, int Guid, int DataGuid, int FunctionType = VerifyFunctionRow.SubroutineType)
{
    public const int ModuleStartType = 1;

    public const int SubroutineType = 3;
}

public sealed record VerifyStripRow(int StripId, int FuncId, int SeqNum, bool IsReturn);

/// <summary>Element drabinki; <see cref="Xs"/> i <see cref="Ys"/> ujemne oznaczają brak współrzędnych (nie biorą udziału w kontroli nakładania); <see cref="Dx"/> i <see cref="Dy"/> to długość linii 100 i 101.</summary>
public sealed record VerifyLdrElementRow(int ElementId, int StripId, int ElementType, int Xs = -1, int Ys = -1, int Dx = 0, int Dy = 0);

public sealed record VerifyBindingRow(int ElementId, int Type, int Address);

public sealed record VerifyPageRow(int Id, int Guid);

public sealed record VerifyHmiElementRow(int Id, int DisplayId, int Guid);

public sealed record VerifyHmiOperandRow(int ElementId, int Type, int Address);

public sealed record VerifyTrendRow(int TrendId, int HistoryPoints, int CurveCount);

/// <summary>Zawartość bazy projektu potrzebna do weryfikacji (czyste dane, bez typów OleDb).</summary>
public sealed class ProjectVerifySnapshot
{
    public IReadOnlyList<VerifyFunctionRow> Functions { get; init; } = [];

    public IReadOnlyList<VerifyStripRow> Strips { get; init; } = [];

    public IReadOnlyList<VerifyLdrElementRow> Elements { get; init; } = [];

    public IReadOnlyList<VerifyBindingRow> Bindings { get; init; } = [];

    /// <summary>Identyfikatory szczebli wskazywane przez wiersze <c>RiseFallTbl</c>.</summary>
    public IReadOnlyList<int> RiseFallStripIds { get; init; } = [];

    public IReadOnlySet<(int Type, int Address)> Operands { get; init; } = new HashSet<(int Type, int Address)>();

    public IReadOnlyList<VerifyPageRow> Pages { get; init; } = [];

    public IReadOnlyList<VerifyHmiElementRow> HmiElements { get; init; } = [];

    public IReadOnlyList<VerifyHmiOperandRow> HmiOperands { get; init; } = [];

    /// <summary>Wiersze DLU: Guid i TopicType.</summary>
    public IReadOnlyList<(int Guid, int TopicType)> Dlus { get; init; } = [];

    public IReadOnlyList<VerifyTrendRow> Trends { get; init; } = [];

    /// <summary>Stan podpisu ProjectTable 58 względem wzoru; same wartości podpisu nie są przechowywane.</summary>
    public ProjectSignatureState Signature { get; init; }
}

/// <summary>Weryfikacja projektu .vlp: spójność funkcji, szczebli, operandów, HMI, DLU, trendów i podpisu (kody PRJ1xx).</summary>
public static class ProjectVerifier
{
    private const int TopicTypePage = 3;
    private const int CallOpcode = (int)VlxOpcode.CallSub;
    private const int MaxListedIds = 5;

    private static ReadOnlySpan<byte> ZipSignature => new byte[] { 0x50, 0x4B, 0x03, 0x04 };

    /// <summary>
    /// Otwiera plik .vlp (kopia robocza bazy, tylko odczyt) i weryfikuje jego zawartość; z <paramref name="crc"/> (COM, x86)
    /// podpis jest sprawdzany w całości, bez niego tylko jego zgodność ze wzorem.
    /// </summary>
    public static VerificationReport VerifyFile(VisiLogicDatabaseOptions database, string vlpPath, ProjectVerifyOptions? options = null, IFunctionTableCrc? crc = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(vlpPath);

        var report = new VerificationReport(vlpPath);
        if (!File.Exists(vlpPath))
        {
            report.Error(ProjectIssueCodes.VerifyNotZip, "Plik nie istnieje.");
            return report;
        }

        var work = HmiVldArchive.CreateWorkDirectory("vlp_verify");
        try
        {
            var header = new byte[4];
            int read;
            using (var stream = new FileStream(vlpPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            }

            if (!header.AsSpan(0, read).StartsWith(ZipSignature))
            {
                report.Error(ProjectIssueCodes.VerifyNotZip, "Plik nie jest archiwum ZIP projektu .vlp.");
                return report;
            }

            ExtractedDatabase extracted;
            try
            {
                extracted = VisiLogicContainer.Extract(vlpPath, work);
            }
            catch (InvalidDataException ex)
            {
                report.Error(ProjectIssueCodes.VerifyNoDatabase, $"Archiwum nie zawiera bazy {VisiLogicContainer.ProjectEntryName}: {ex.Message}");
                return report;
            }

            try
            {
                var fields = SignatureFields.Read(database, extracted.DatabasePath);
                long? actualCrc = null;
                string? crcProblem = null;
                if (crc is not null)
                {
                    try
                    {
                        actualCrc = crc.Compute(extracted.DatabasePath, database.EffectivePassword);
                    }
                    catch (Exception ex) when (ex is InvalidDataException or PlatformNotSupportedException)
                    {
                        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
                        // Awaria COM nie blokuje weryfikacji: podpis jest wtedy sprawdzany tylko ze wzorem, z ostrzeżeniem.
                        crcProblem = ex.Message;
                    }
                }

                var signature = ProjectSignature.Check(fields.Pt121, fields.Pt58, actualCrc);
                var result = Verify(ReadSnapshot(database, extracted.DatabasePath, signature), vlpPath, options);
                if (crcProblem is not null)
                {
                    result.Warning(ProjectIssueCodes.VerifySignatureUnchecked, $"Nie policzono CRC tabeli funkcji: {crcProblem}");
                }

                return result;
            }
            catch (OleDbException ex)
            {
                // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
                // Po zapisie brak możliwości odczytu bazy oznacza, że wyniku nie da się potwierdzić: to błąd, nie ostrzeżenie.
                report.Error(ProjectIssueCodes.VerifyNoDatabase, $"Nie udało się odczytać bazy projektu: {ex.Message}");
                return report;
            }
        }
        finally
        {
            OleDbConnection.ReleaseObjectPool();
            HmiVldArchive.TryDeleteDirectory(work);
        }
    }

    /// <summary>Czysta weryfikacja snapshotu (testowana bez providera Jet).</summary>
    public static VerificationReport Verify(ProjectVerifySnapshot snapshot, string target = "vlp", ProjectVerifyOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var settings = options ?? new ProjectVerifyOptions();
        var report = new VerificationReport(target);

        CheckOrphans(snapshot, report);
        CheckSequences(snapshot, report);
        CheckOperands(snapshot, report);
        CheckHmi(snapshot, report);
        CheckDlus(snapshot, report);
        CheckCalls(snapshot, report);
        CheckElementOverlap(snapshot, report);
        CheckJunctions(snapshot, report);
        CheckTrends(snapshot, settings, report);

        CheckSignature(snapshot.Signature, report);

        if (report.IsValid)
        {
            report.Info(
                ProjectIssueCodes.VerifySummary,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Funkcji: {snapshot.Functions.Count}, szczebli: {snapshot.Strips.Count}, ekranów: {snapshot.Pages.Count}, elementów HMI: {snapshot.HmiElements.Count}, trendów: {snapshot.Trends.Count}."));
        }

        return report;
    }

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Podpis niezgodny ze wzorem lub z CRC tabeli funkcji oznacza, że VisiLogic odmówi otwarcia projektu (Error 20101025).
    // Bez COM VisiLogic błąd w samej części środkowej podpisu jest niewykrywalny, stąd informacja PRJ123.
    private static void CheckSignature(ProjectSignatureState state, VerificationReport report)
    {
        const string Rejected = "VisiLogic odrzuci projekt (Error 20101025).";
        switch (state)
        {
            case ProjectSignatureState.Verified:
                break;
            case ProjectSignatureState.Consistent:
                report.Info(ProjectIssueCodes.VerifySignatureUnchecked, "Podpis zgodny ze wzorem; CRC tabeli funkcji nie sprawdzono (wymaga vlgen x86 i COM VisiLogic).");
                break;
            case ProjectSignatureState.UnsupportedCrc:
                report.Warning(ProjectIssueCodes.VerifySignature, "Podpis zgodny ze wzorem, ale z niedodatnim CRC (przypadek niepotwierdzony); sprawdź otwarcie w VisiLogic.");
                break;
            case ProjectSignatureState.Missing:
                report.Error(ProjectIssueCodes.VerifySignature, $"Podpis projektu (ProjectTable 58) jest pusty albo go brak. {Rejected}");
                break;
            case ProjectSignatureState.BadTimestamp:
                report.Error(ProjectIssueCodes.VerifySignature, $"ProjectTable 121 (znacznik czasu podpisu) nie ma postaci DD_MM_YY_HH_NN_SS. {Rejected}");
                break;
            case ProjectSignatureState.Malformed:
                report.Error(ProjectIssueCodes.VerifySignature, $"Podpis projektu (ProjectTable 58) nie odpowiada wzorowi dla ProjectTable 121. {Rejected}");
                break;
            case ProjectSignatureState.CrcMismatch:
                report.Error(ProjectIssueCodes.VerifySignature, $"Podpis projektu (ProjectTable 58) nie zgadza się z CRC tabeli LdrFunctions. {Rejected}");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(state), state, "Nieznany stan podpisu.");
        }
    }

    private static void CheckOrphans(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var functionIds = snapshot.Functions.Select(f => f.FuncId).ToHashSet();
        var stripIds = snapshot.Strips.Select(s => s.StripId).ToHashSet();
        var elementIds = snapshot.Elements.Select(e => e.ElementId).ToHashSet();

        var orphanStrips = snapshot.Strips.Where(s => !functionIds.Contains(s.FuncId)).Select(s => s.StripId).ToList();
        var orphanElements = snapshot.Elements.Where(e => !stripIds.Contains(e.StripId)).Select(e => e.ElementId).ToList();
        var orphanBindings = snapshot.Bindings.Where(b => !elementIds.Contains(b.ElementId)).Select(b => b.ElementId).Distinct().ToList();
        var orphanRiseFalls = snapshot.RiseFallStripIds.Where(id => !stripIds.Contains(id)).Distinct().ToList();

        Report(report, ProjectIssueCodes.VerifyOrphans, "Osierocone szczeble (FuncID bez funkcji)", orphanStrips);
        Report(report, ProjectIssueCodes.VerifyOrphans, "Osierocone elementy drabinki (StripID bez szczebla)", orphanElements);
        Report(report, ProjectIssueCodes.VerifyOrphans, "Osierocone powiązania operandów (ElmntID bez elementu)", orphanBindings);
        Report(report, ProjectIssueCodes.VerifyOrphans, "Osierocone wiersze RiseFallTbl (StripID bez szczebla)", orphanRiseFalls);
    }

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // W każdej funkcji ze szczeblami SeqNum po posortowaniu musi tworzyć ciąg 1..n, a jedyny Return Strip ma największy SeqNum.
    // Wyjątek: start modułu (FunctionType 1, _Start) w VisiLogic nie ma Return Strip, więc musi mieć ich zero.
    private static void CheckSequences(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var moduleStarts = snapshot.Functions
            .Where(f => f.FunctionType == VerifyFunctionRow.ModuleStartType)
            .Select(f => f.FuncId)
            .ToHashSet();

        foreach (var group in snapshot.Strips.GroupBy(s => s.FuncId).OrderBy(g => g.Key))
        {
            var ordered = group.OrderBy(s => s.SeqNum).ToList();
            var contiguous = true;
            for (var i = 0; i < ordered.Count; i++)
            {
                if (ordered[i].SeqNum != i + 1)
                {
                    contiguous = false;
                    break;
                }
            }

            if (!contiguous)
            {
                report.Error(ProjectIssueCodes.VerifySequence, "SeqNum szczebli nie tworzy ciągu 1..n.", $"FuncID {group.Key}");
            }

            var returns = ordered.Where(s => s.IsReturn).ToList();
            if (moduleStarts.Contains(group.Key))
            {
                if (returns.Count != 0)
                {
                    report.Error(ProjectIssueCodes.VerifyReturnStrip, "Start modułu (_Start) nie może mieć Return Strip.", $"FuncID {group.Key}");
                }
            }
            else if (returns.Count != 1 || !ReferenceEquals(returns[0], ordered[^1]))
            {
                report.Error(ProjectIssueCodes.VerifyReturnStrip, "Funkcja musi mieć dokładnie jeden Return Strip, ostatni w kolejności.", $"FuncID {group.Key}");
            }
        }
    }

    private static void CheckOperands(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var missing = new HashSet<(int Type, int Address)>();
        foreach (var binding in snapshot.Bindings)
        {
            if (!snapshot.Operands.Contains((binding.Type, binding.Address)))
            {
                missing.Add((binding.Type, binding.Address));
            }
        }

        foreach (var operand in snapshot.HmiOperands)
        {
            if (!snapshot.Operands.Contains((operand.Type, operand.Address)))
            {
                missing.Add((operand.Type, operand.Address));
            }
        }

        if (missing.Count > 0)
        {
            var sample = string.Join(", ", missing.OrderBy(m => m.Type).ThenBy(m => m.Address).Take(MaxListedIds).Select(m => $"{m.Type}:{m.Address}"));
            report.Error(
                ProjectIssueCodes.VerifyOperandMissing,
                $"Operandy użyte w drabince lub HMI bez wiersza w LdrOperands: {missing.Count} (typ:adres: {sample}).");
        }
    }

    private static void CheckHmi(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var dluGuids = snapshot.Dlus.Select(d => d.Guid).ToHashSet();
        var pageIds = snapshot.Pages.Select(p => p.Id).ToHashSet();
        var elementsPerPage = snapshot.HmiElements.GroupBy(e => e.DisplayId).ToDictionary(g => g.Key, g => g.Count());
        var topicsByGuid = snapshot.Dlus.ToLookup(d => d.Guid, d => d.TopicType);

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Strona bez wiersza DLU jest błędem zawsze. Strona z DLU innego tematu niż 3 jest natywnym stanem nieskompilowanej pustej
        // strony VisiLogic (TopicType -1 do kompilacji strony), więc błędem staje się dopiero wtedy, gdy ma elementy HMI.
        var withoutDlu = new List<int>();
        var wrongTopic = new List<(int Id, int Topic)>();
        foreach (var page in snapshot.Pages)
        {
            var topics = topicsByGuid[page.Guid].ToList();
            if (topics.Count == 0)
            {
                withoutDlu.Add(page.Id);
            }
            else if (!topics.Contains(TopicTypePage) && elementsPerPage.GetValueOrDefault(page.Id) > 0)
            {
                wrongTopic.Add((page.Id, topics[0]));
            }
        }

        Report(report, ProjectIssueCodes.VerifyPageDlu, "Ekrany bez wiersza DLU", withoutDlu);
        if (wrongTopic.Count > 0)
        {
            var sample = string.Join(", ", wrongTopic.Take(MaxListedIds).Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Id} (TopicType {p.Topic})")));
            var suffix = wrongTopic.Count > MaxListedIds ? $" i {wrongTopic.Count - MaxListedIds} kolejnych" : string.Empty;
            report.Error(
                ProjectIssueCodes.VerifyPageDlu,
                $"Ekrany z elementami HMI i DLU o TopicType innym niż 3: {wrongTopic.Count} (ID: {sample}{suffix}).");
        }

        Report(report, ProjectIssueCodes.VerifyElementPage, "Elementy HMI na nieistniejących ekranach", snapshot.HmiElements.Where(e => !pageIds.Contains(e.DisplayId)).Select(e => e.Id).ToList());
        Report(report, ProjectIssueCodes.VerifyElementDlu, "Elementy HMI bez DLU", snapshot.HmiElements.Where(e => !dluGuids.Contains(e.Guid)).Select(e => e.Id).ToList());

        var duplicates = snapshot.Pages.Select(p => p.Guid)
            .Concat(snapshot.HmiElements.Select(e => e.Guid))
            .GroupBy(g => g)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();
        Report(report, ProjectIssueCodes.VerifyGuidDuplicate, "Zduplikowane GUID ekranów i elementów HMI", duplicates);
    }

    private static void CheckDlus(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        if (snapshot.Dlus.Count > 0)
        {
            var maxGuid = snapshot.Dlus.Max(d => d.Guid);
            if (snapshot.Dlus.Count != maxGuid + 1)
            {
                report.Warning(
                    ProjectIssueCodes.VerifyDluCount,
                    $"Liczba wierszy DownloadDLUs ({snapshot.Dlus.Count}) różni się od MAX(Guid)+1 ({maxGuid + 1}).");
            }
        }

        var dluGuids = snapshot.Dlus.Select(d => d.Guid).ToHashSet();
        var broken = snapshot.Functions
            .Where(f => !dluGuids.Contains(f.Guid) || !dluGuids.Contains(f.DataGuid))
            .Select(f => f.FuncId)
            .ToList();
        Report(report, ProjectIssueCodes.VerifyFunctionDlu, "Funkcje bez DLU kodu lub danych", broken);
    }

    private static void CheckCalls(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var functionIds = snapshot.Functions.Select(f => f.FuncId).ToHashSet();
        var callElements = snapshot.Elements.Where(e => e.ElementType == CallOpcode).Select(e => e.ElementId).ToHashSet();
        var broken = snapshot.Bindings
            .Where(b => callElements.Contains(b.ElementId) && b.Type == VlxOperandTypes.SubroutineCall && !functionIds.Contains(b.Address))
            .Select(b => b.ElementId)
            .Distinct()
            .ToList();
        Report(report, ProjectIssueCodes.VerifyCallTarget, "Wywołania nieistniejącej funkcji (ElmntID)", broken);
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Edycja drabinki wstawia i przesuwa elementy; dwa elementy (poza liniami 100/101) w tym samym polu siatki szczebla
    // oznaczają błąd geometrii, którego VisiLogic nie naprawi (PRJ124).
    private static void CheckElementOverlap(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var overlapped = snapshot.Elements
            .Where(e => e.Xs >= 0 && e.Ys >= 0 && e.ElementType is not ((int)VlxOpcode.WireHorizontal or (int)VlxOpcode.WireVertical))
            .GroupBy(e => (e.StripId, e.Xs, e.Ys))
            .Where(g => g.Count() > 1)
            .Select(g => g.Key.StripId)
            .Distinct()
            .OrderBy(id => id)
            .ToList();
        Report(report, ProjectIssueCodes.VerifyElementOverlap, "Szczeble z elementami w tym samym polu siatki (StripID)", overlapped);
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // PRJ125 (ostrzeżenie): odcinek 101 niełączący się z linią 100 ani krawędzią elementu albo linia 100 przechodząca przez punkt
    // styku bez podziału; VisiLogic może narysować taką gałąź jako rozłączoną. Reguła wspólna z VLX037 (LadderJunctionChecker).
    private static void CheckJunctions(ProjectVerifySnapshot snapshot, VerificationReport report)
    {
        var stripsWithVerticals = snapshot.Elements
            .Where(e => e.ElementType == (int)VlxOpcode.WireVertical && e.Xs >= 0 && e.Ys >= 0)
            .Select(e => e.StripId)
            .ToHashSet();

        var flagged = new List<int>();
        foreach (var strip in snapshot.Elements
            .Where(e => stripsWithVerticals.Contains(e.StripId) && e.Xs >= 0 && e.Ys >= 0)
            .GroupBy(e => e.StripId)
            .OrderBy(g => g.Key))
        {
            var geometry = strip
                .Select(e => new LadderGeometryElement(e.ElementId, e.ElementType, e.Xs, e.Ys, e.Dx, e.Dy))
                .ToList();
            if (LadderJunctionChecker.Check(geometry).Count > 0)
            {
                flagged.Add(strip.Key);
            }
        }

        if (flagged.Count == 0)
        {
            return;
        }

        var sample = string.Join(", ", flagged.Take(MaxListedIds).Select(i => i.ToString(CultureInfo.InvariantCulture)));
        var suffix = flagged.Count > MaxListedIds ? $" i {flagged.Count - MaxListedIds} kolejnych" : string.Empty;
        report.Warning(
            ProjectIssueCodes.VerifyJunctionGap,
            $"Szczeble z liniami pionowymi (101) niepołączonymi z linią poziomą lub elementem: {flagged.Count} (ID: {sample}{suffix}).");
    }

    private static void CheckTrends(ProjectVerifySnapshot snapshot, ProjectVerifyOptions options, VerificationReport report)
    {
        // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
        // Kompilator liczy SUM(HistoryPoints) po złączeniu Trends z Curves, czyli punkty razy liczba krzywych trendu.
        long used = snapshot.Trends.Sum(t => (long)t.HistoryPoints * t.CurveCount);
        if (used > options.TrendHistoryLimit)
        {
            report.Warning(
                ProjectIssueCodes.VerifyTrendHistory,
                string.Create(CultureInfo.InvariantCulture, $"Suma historii trendów ({used}) przekracza limit {options.TrendHistoryLimit}; Download będzie zablokowany (błąd 56)."));
        }
    }

    private static void Report(VerificationReport report, string code, string message, List<int> ids)
    {
        if (ids.Count == 0)
        {
            return;
        }

        var sample = string.Join(", ", ids.Take(MaxListedIds).Select(i => i.ToString(CultureInfo.InvariantCulture)));
        var suffix = ids.Count > MaxListedIds ? $" i {ids.Count - MaxListedIds} kolejnych" : string.Empty;
        report.Error(code, $"{message}: {ids.Count} (ID: {sample}{suffix}).");
    }

    private static ProjectVerifySnapshot ReadSnapshot(VisiLogicDatabaseOptions database, string udbPath, ProjectSignatureState signature)
    {
        using var connection = ProjectDb.OpenReadOnly(database, udbPath);

        var curveCounts = ProjectDb.Query(connection, "SELECT CurveID FROM Curves", r => ProjectDb.ToInt(r[0]), optional: true)
            .GroupBy(id => ((id - 1) / 8) + 1)
            .ToDictionary(g => g.Key, g => g.Count());

        // [OSTRZEŻENIA I KONSEKWENCJE]
        // Wartości ProjectTable 58 i 121 nie są przechowywane ani wypisywane: do snapshotu trafia wyłącznie stan podpisu.
        return new ProjectVerifySnapshot
        {
            Functions = ProjectDb.Query(
                connection,
                "SELECT FuncID, [Guid], DataGuid, FunctionType FROM LdrFunctions",
                r => new VerifyFunctionRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToInt(r[2]), ProjectDb.ToInt(r[3]))),
            Strips = ProjectDb.Query(
                connection,
                "SELECT StripID, FuncID, SeqNum, IsReturnStrip FROM LdrStrips",
                r => new VerifyStripRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToInt(r[2]), ProjectDb.ToInt(r[3]) != 0)),
            Elements = ProjectDb.Query(
                connection,
                "SELECT ElmntID, StripID, ElmntType, Xs, Ys, Dx, Dy FROM LdrElements",
                r => new VerifyLdrElementRow(
                    ProjectDb.ToInt(r[0]),
                    ProjectDb.ToInt(r[1]),
                    ProjectDb.ToInt(r[2]),
                    ProjectDb.ToInt(r[3]),
                    ProjectDb.ToInt(r[4]),
                    ProjectDb.ToInt(r[5]),
                    ProjectDb.ToInt(r[6]))),
            Bindings = ProjectDb.Query(
                connection,
                "SELECT ElmntID, Elmnt_Oprnd_Type, Elmnt_Oprnd_Adrs FROM LdrElmsOprs",
                r => new VerifyBindingRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToInt(r[2]))),
            RiseFallStripIds = ProjectDb.Query(connection, "SELECT StripID FROM RiseFallTbl", r => ProjectDb.ToInt(r[0]), optional: true),
            Operands = new HashSet<(int Type, int Address)>(
                ProjectDb.Query(connection, "SELECT OprndType, OprndAddress FROM LdrOperands", r => (Type: ProjectDb.ToInt(r[0]), Address: ProjectDb.ToInt(r[1])))),
            Pages = ProjectDb.Query(
                connection,
                "SELECT Id, [GUID] FROM Pages",
                r => new VerifyPageRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1])),
                optional: true),
            HmiElements = ProjectDb.Query(
                connection,
                "SELECT ID, DisplayID, [GUID] FROM HMI_Elements",
                r => new VerifyHmiElementRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToInt(r[2])),
                optional: true),
            HmiOperands = ProjectDb.Query(
                connection,
                "SELECT ElementID, OprndType, OprndAddr FROM HMI_Operands",
                r => new VerifyHmiOperandRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToInt(r[2])),
                optional: true),
            Dlus = ProjectDb.Query(
                connection,
                "SELECT [Guid], TopicType FROM DownloadDLUs",
                r => (Guid: ProjectDb.ToInt(r[0]), TopicType: ProjectDb.ToInt(r[1])),
                optional: true),
            Trends = ProjectDb.Query(
                connection,
                "SELECT TrendID, HistoryPoints FROM Trends",
                r => new VerifyTrendRow(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), curveCounts.GetValueOrDefault(ProjectDb.ToInt(r[0])) ),
                optional: true),
            Signature = signature,
        };
    }
}
