using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Wspólne, wyłącznie odczytowe pomocniki dostępu do bazy Jet projektu (czytnik snapshotu i weryfikator).</summary>
internal static class ProjectDb
{
    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Baza projektu ma hasło dostawcy; gdy otwarcie się nie uda, próbujemy raz bez hasła (kopia z innego źródła),
    // a gdy i to zawiedzie, zgłaszamy pierwotny wyjątek.
    public static OleDbConnection OpenReadOnly(VisiLogicDatabaseOptions database, string path)
    {
        ArgumentNullException.ThrowIfNull(database);
        OleDbException? first = null;
        try
        {
            return database.OpenConnection(path, readOnly: true, usePassword: true);
        }
        catch (OleDbException ex)
        {
            first = ex;
        }

        try
        {
            return database.OpenConnection(path, readOnly: true, usePassword: false);
        }
        catch (OleDbException)
        {
            throw first!;
        }
    }

    public static int ToInt(object? value)
    {
        return value switch
        {
            null or DBNull => 0,
            bool flag => flag ? -1 : 0,
            _ => Convert.ToInt32(value, CultureInfo.InvariantCulture),
        };
    }

    public static decimal ToDecimal(object? value) =>
        value is null or DBNull ? 0m : Convert.ToDecimal(value, CultureInfo.InvariantCulture);

    public static string ToText(object? value) =>
        value is null or DBNull ? string.Empty : Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>Wykonuje SELECT i mapuje wiersze; błąd providera (np. brak tabeli) przy <paramref name="optional"/> daje pustą listę.</summary>
    public static List<T> Query<T>(OleDbConnection connection, string sql, Func<OleDbDataReader, T> map, bool optional = false)
    {
        var result = new List<T>();
        try
        {
            // [OSTRZEŻENIA I KONSEKWENCJE]
            // Zapytania są stałymi tekstami wywołujących; żadna wartość wejściowa nie jest doklejana do SQL.
#pragma warning disable CA2100
            using var command = new OleDbCommand(sql, connection);
#pragma warning restore CA2100
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                result.Add(map(reader));
            }
        }
        catch (OleDbException) when (optional)
        {
            result.Clear();
        }

        return result;
    }

    /// <summary>Największa wartość całkowita z zapytania typu <c>SELECT MAX(...)</c> (brak wierszy lub tabeli przy opcjonalnym = 0).</summary>
    public static int Max(OleDbConnection connection, string sql, bool optional = false) =>
        Query(connection, sql, r => ToInt(r[0]), optional).DefaultIfEmpty(0).Max();
}

/// <summary>Odczyt (tylko SELECT) bazy projektu .vlp do <see cref="ProjectSnapshot"/>.</summary>
public static class ProjectSnapshotReader
{
    /// <param name="includeLadder">Czy wczytać szczeble, elementy, powiązania i zbocza (potrzebne tylko sekcji <c>ladder</c> manifestu).</param>
    /// <param name="includeHmi">Czy wczytać elementy ekranów HMI z property bagami i operandami (potrzebne tylko operacjom <c>displays.operations</c>).</param>
    public static ProjectSnapshot Read(VisiLogicDatabaseOptions database, string udbPath, bool includeLadder = true, bool includeHmi = false)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(udbPath);

        using var connection = ProjectDb.OpenReadOnly(database, udbPath);

        // [ARCHITEKTURA I ADR]
        // Profil schematu czytany jako pierwszy: od niego zależą zapytania o GUID (rodziny V130 i legacy nie mają części kolumn)
        // oraz ograniczenia funkcji sprawdzane przez planer (PRJ042).
        var profile = ProjectSchemaProfile.Read(connection);

        var functions = ProjectDb.Query(
            connection,
            "SELECT FuncID, FuncName, FunctionType FROM LdrFunctions ORDER BY FuncID",
            r => new SnapshotFunction(ProjectDb.ToInt(r[0]), ProjectDb.ToText(r[1]), ProjectDb.ToInt(r[2])));

        var operandRows = ProjectDb.Query(
            connection,
            "SELECT OprndType, OprndAddress, OprndDescription, OprndPowerUp FROM LdrOperands",
            r => (Type: ProjectDb.ToInt(r[0]), Address: ProjectDb.ToInt(r[1]), Description: ProjectDb.ToText(r[2]), PowerUp: ProjectDb.ToDecimal(r[3])));

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Liczba elementów na stronę decyduje, czy pusty ekran startowy szablonu można przejąć (tryb --template).
        var elementCounts = ProjectDb.Query(
            connection,
            "SELECT DisplayID, COUNT(*) FROM HMI_Elements GROUP BY DisplayID",
            r => (DisplayId: ProjectDb.ToInt(r[0]), Count: ProjectDb.ToInt(r[1])),
            optional: true)
            .ToDictionary(c => c.DisplayId, c => c.Count);

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Rodzina legacy nie ma kolumny Pages.GUID; wtedy GUID ekranu wynosi 0, a zapytanie nie wskazuje brakującej kolumny.
        var pages = ProjectDb.Query(
            connection,
            profile.HasPageGuids
                ? "SELECT Id, Description, [GUID], ModuleID FROM Pages ORDER BY Id"
                : "SELECT Id, Description, ModuleID FROM Pages ORDER BY Id",
            r => profile.HasPageGuids
                ? new SnapshotPage(ProjectDb.ToInt(r[0]), ProjectDb.ToText(r[1]), ProjectDb.ToInt(r[2]), ProjectDb.ToInt(r[3]))
                : new SnapshotPage(ProjectDb.ToInt(r[0]), ProjectDb.ToText(r[1]), 0, ProjectDb.ToInt(r[2])),
            optional: true)
            .Select(p => p with { ElementCount = elementCounts.GetValueOrDefault(p.Id) })
            .ToList();

        var trendRows = ProjectDb.Query(
            connection,
            "SELECT TrendID, [Name], HistoryPoints FROM Trends ORDER BY TrendID",
            r => (Id: ProjectDb.ToInt(r[0]), Name: ProjectDb.ToText(r[1]), History: ProjectDb.ToInt(r[2])),
            optional: true);

        // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
        // Krzywe trendu mają CurveID = (TrendID - 1) * 8 + n, n = 1..8, więc trend krzywej to (CurveID - 1) / 8 + 1.
        var curveCounts = ProjectDb.Query(connection, "SELECT CurveID FROM Curves", r => ProjectDb.ToInt(r[0]), optional: true)
            .GroupBy(id => ((id - 1) / 8) + 1)
            .ToDictionary(g => g.Key, g => g.Count());

        var written = ProjectDb.Query(
            connection,
            "SELECT Elmnt_Oprnd_Type, Elmnt_Oprnd_Adrs FROM LdrElmsOprs WHERE OprndOutIdx > 0",
            r => (Type: ProjectDb.ToInt(r[0]), Address: ProjectDb.ToInt(r[1])));

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Dane sprzętu (sekcja hardware manifestu): elementy i operandy HW oraz użycie wejść/wyjść (typy 9 i 10) w LAD i HMI.
        // Zapytania są opcjonalne, bo nie każdy schemat ma tabele HW_*; brak tabeli daje pustą listę, a planer zgłasza to dopiero
        // wtedy, gdy manifest ma sekcję hardware.
        var hwElements = ProjectDb.Query(
            connection,
            "SELECT ElementID, GeneralType, ElementModel, RailIndex, ElementPosition FROM HW_Elements ORDER BY ElementID",
            r => new SnapshotHwElement(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToText(r[2]), ProjectDb.ToInt(r[3]), ProjectDb.ToInt(r[4])),
            optional: true);

        var hwOperands = ProjectDb.Query(
            connection,
            "SELECT ElementID, IOID, IOGeneralType, IOType, IOgeneralIndex, OperandIndex, HW_Elmnt_Oprnd_Type, HW_Elmnt_Oprnd_Adrs, " +
            "HW_Elmnt_Oprnd_NetworkId, FilterType, Units FROM HW_Elements_Operands ORDER BY ElementID, IOID, OperandIndex",
            r => new SnapshotHwOperand(
                ProjectDb.ToInt(r[0]),
                ProjectDb.ToInt(r[1]),
                ProjectDb.ToInt(r[2]),
                ProjectDb.ToInt(r[3]),
                ProjectDb.ToInt(r[4]),
                ProjectDb.ToInt(r[5]),
                ProjectDb.ToInt(r[6]),
                ProjectDb.ToInt(r[7]),
                ProjectDb.ToInt(r[8]),
                ProjectDb.ToInt(r[9]),
                ProjectDb.ToInt(r[10])),
            optional: true);

        var ioInLadder = ProjectDb.Query(
            connection,
            "SELECT Elmnt_Oprnd_Type, Elmnt_Oprnd_Adrs FROM LdrElmsOprs WHERE Elmnt_Oprnd_Type IN (9, 10)",
            r => (Type: ProjectDb.ToInt(r[0]), Address: ProjectDb.ToInt(r[1])),
            optional: true);

        var ioInHmi = ProjectDb.Query(
                connection,
                "SELECT OprndType, OprndAddr FROM HMI_Operands WHERE OprndType IN (9, 10)",
                r => (Type: ProjectDb.ToInt(r[0]), Address: ProjectDb.ToInt(r[1])),
                optional: true)
            .Concat(ProjectDb.Query(
                connection,
                "SELECT VarOprndType, VarOprndAddr FROM HMI_Elements WHERE VarOprndType IN (9, 10)",
                r => (Type: ProjectDb.ToInt(r[0]), Address: ProjectDb.ToInt(r[1])),
                optional: true))
            .ToList();

        // [OSTRZEŻENIA I KONSEKWENCJE]
        // Wartość ProjectTable 58 (podpis) nie jest przechowywana: do snapshotu trafia wyłącznie jej długość.
        var pt58Length = ProjectDb.Query(
            connection,
            "SELECT StringField FROM ProjectTable WHERE ID = 58",
            r => ProjectDb.ToText(r[0]).Length,
            optional: true).DefaultIfEmpty(0).First();

        // [ARCHITEKTURA I ADR]
        // Rejestrem GUID obiektów jest DownloadDLUs (ciągłe 0..N-1 w projektach zapisanych przez VisiLogic). GUID palety HMI
        // (HMI_Palettes, 15 w pustych V350) to osobna przestrzeń: w K9 VisiLogic nadał GUID 15 kodowi podprogramu mimo palety 15.
        // Wliczanie palety do MAX dawało w pustym szablonie dziurę w DLU (GUID 15) i ostrzeżenie PRJ117.
        // Zapytania o GUID wykonywane są tylko dla tabel i kolumn obecnych w profilu (rodziny V130 i legacy mają ich mniej).
        var maxGuid = new[]
        {
            profile.HasHmiElementGuids ? ProjectDb.Max(connection, "SELECT MAX([GUID]) FROM HMI_Elements", optional: true) : 0,
            profile.HasPageGuids ? ProjectDb.Max(connection, "SELECT MAX([GUID]) FROM Pages", optional: true) : 0,
            profile.HasDluRegistry ? ProjectDb.Max(connection, "SELECT MAX([GUID]) FROM DownloadDLUs", optional: true) : 0,
            profile.HasFunctionGuids ? ProjectDb.Max(connection, "SELECT MAX([GUID]) FROM LdrFunctions", optional: true) : 0,
            profile.HasFunctionGuids ? ProjectDb.Max(connection, "SELECT MAX(DataGuid) FROM LdrFunctions", optional: true) : 0,
        }.Max();

        var strips = includeLadder
            ? ProjectDb.Query(
                connection,
                "SELECT StripID, FuncID, SeqNum, IsReturnStrip, [Comment], LblName, Height FROM LdrStrips ORDER BY FuncID, SeqNum",
                r => new SnapshotStrip(
                    ProjectDb.ToInt(r[0]),
                    ProjectDb.ToInt(r[1]),
                    ProjectDb.ToInt(r[2]),
                    ProjectDb.ToInt(r[3]) != 0,
                    ProjectDb.ToText(r[4]),
                    ProjectDb.ToText(r[5]),
                    ProjectDb.ToInt(r[6])))
            : [];

        var elements = includeLadder
            ? ProjectDb.Query(
                connection,
                "SELECT ElmntID, StripID, ElmntType, Xs, Ys, Dx, Dy, LineFlowDirection FROM LdrElements ORDER BY StripID, ElmntID",
                r => new SnapshotElement(
                    ProjectDb.ToInt(r[0]),
                    ProjectDb.ToInt(r[1]),
                    ProjectDb.ToInt(r[2]),
                    ProjectDb.ToInt(r[3]),
                    ProjectDb.ToInt(r[4]),
                    ProjectDb.ToInt(r[5]),
                    ProjectDb.ToInt(r[6]),
                    ProjectDb.ToInt(r[7])))
            : [];

        var bindings = includeLadder
            ? ProjectDb.Query(
                connection,
                "SELECT ElmntID, Elmnt_Oprnd_Type, Elmnt_Oprnd_Adrs, OprndInIdx, OprndOutIdx FROM LdrElmsOprs ORDER BY ElmntID, OprndInIdx, OprndOutIdx",
                r => new SnapshotBinding(
                    ProjectDb.ToInt(r[0]),
                    ProjectDb.ToInt(r[1]),
                    ProjectDb.ToInt(r[2]),
                    ProjectDb.ToInt(r[3]),
                    ProjectDb.ToInt(r[4])))
            : [];

        var riseFalls = includeLadder
            ? ProjectDb.Query(
                connection,
                "SELECT RiseFallID, ElementID, StripID, [Index] FROM RiseFallTbl ORDER BY StripID, [Index]",
                r => new SnapshotRiseFall(
                    ProjectDb.ToInt(r[0]),
                    ProjectDb.ToInt(r[1]),
                    ProjectDb.ToInt(r[2]),
                    ProjectDb.ToInt(r[3])),
                optional: true)
            : [];

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Elementy HMI czytane są tylko wtedy, gdy schemat ma wszystkie potrzebne kolumny; w przeciwnym razie listy zostają puste,
        // a planer zgłasza PRJ042 na podstawie profilu (zapytanie o brakującą kolumnę nie przerywa odczytu snapshotu).
        var readHmi = includeHmi && ProjectHmiEditSchema.IsSupported(profile);
        var hmiElements = readHmi
            ? ProjectDb.Query(
                connection,
                "SELECT [ID], [DisplayID], [GUID], [Type], [VarType], [Xs], [Ys], [Dx], [Dy], [Text], [FontNumber], [ColorFore], [ColorBack], " +
                "[ColorForeTouch], [ColorBackTouch], [Flat3D], [TouchOprndAddr], [VisibleOpAddr], [VarOprndType], [VarOprndAddr], [Binary] " +
                "FROM HMI_Elements ORDER BY [DisplayID], [ID]",
                r => new SnapshotHmiElement(
                    ProjectDb.ToInt(r[0]),
                    ProjectDb.ToInt(r[1]),
                    ProjectDb.ToInt(r[2]),
                    ProjectDb.ToInt(r[3]),
                    ProjectDb.ToInt(r[4]),
                    ProjectDb.ToInt(r[5]),
                    ProjectDb.ToInt(r[6]),
                    ProjectDb.ToInt(r[7]),
                    ProjectDb.ToInt(r[8]),
                    ProjectDb.ToText(r[9]),
                    ProjectDb.ToInt(r[10]),
                    ProjectDb.ToInt(r[11]),
                    ProjectDb.ToInt(r[12]),
                    ProjectDb.ToInt(r[13]),
                    ProjectDb.ToInt(r[14]),
                    ProjectDb.ToInt(r[15]),
                    ProjectDb.ToInt(r[16]),
                    ProjectDb.ToInt(r[17]),
                    ProjectDb.ToInt(r[18]),
                    ProjectDb.ToInt(r[19]),
                    r[20] as byte[]))
            : [];

        var hmiOperands = readHmi
            ? ProjectDb.Query(
                connection,
                "SELECT ElementID, OprndType, OprndAddr, OprndPurpose FROM HMI_Operands ORDER BY ElementID, OprndPurpose",
                r => new SnapshotHmiOperand(ProjectDb.ToInt(r[0]), ProjectDb.ToInt(r[1]), ProjectDb.ToInt(r[2]), ProjectDb.ToInt(r[3])))
            : [];

        var hasFreeDluSlot = readHmi
            && ProjectDb.Max(connection, "SELECT COUNT(*) FROM DownloadDLUs WHERE TopicType = -1 AND InUse = False", optional: true) > 0;

        return new ProjectSnapshot
        {
            HmiElements = hmiElements,
            HmiOperands = hmiOperands,
            HasFreeDluSlot = hasFreeDluSlot,
            Schema = profile,
            MaxStripId = ProjectDb.Max(connection, "SELECT MAX(StripID) FROM LdrStrips"),
            MaxElementId = ProjectDb.Max(connection, "SELECT MAX(ElmntID) FROM LdrElements"),
            MaxRiseFallId = ProjectDb.Max(connection, "SELECT MAX(RiseFallID) FROM RiseFallTbl", optional: true),
            MaxFuncId = functions.DefaultIfEmpty(new SnapshotFunction(0, string.Empty, 0)).Max(f => f.FuncId),
            MaxHmiElementId = ProjectDb.Max(connection, "SELECT MAX(ID) FROM HMI_Elements", optional: true),
            MaxPageId = pages.DefaultIfEmpty(new SnapshotPage(0, string.Empty, 0, 0)).Max(p => p.Id),
            MaxTrendId = trendRows.DefaultIfEmpty((Id: 0, Name: string.Empty, History: 0)).Max(t => t.Id),
            MaxGuid = maxGuid,
            Functions = functions,
            Operands = operandRows.Select(o => new SnapshotOperand(o.Type, o.Address, o.Description)).ToList(),
            Constants = operandRows.Where(o => o.Type == 37).Select(o => new SnapshotConstant(o.Address, o.PowerUp)).ToList(),
            Pages = pages,
            Trends = trendRows.Select(t => new SnapshotTrend(t.Id, t.Name, t.History, curveCounts.GetValueOrDefault(t.Id))).ToList(),
            Strips = strips,
            Elements = elements,
            Bindings = bindings,
            RiseFalls = riseFalls,
            WrittenOperands = new HashSet<(int Type, int Address)>(written.Select(w => (w.Type, w.Address))),
            HwElements = hwElements,
            HwOperands = hwOperands,
            IoUsedInLadder = new HashSet<(int Type, int Address)>(ioInLadder),
            IoUsedInHmi = new HashSet<(int Type, int Address)>(ioInHmi),
            Pt58Length = pt58Length,
        };
    }
}

/// <summary>Kolumny schematu wymagane do edycji istniejących ekranów HMI (<c>displays.operations</c>).</summary>
public static class ProjectHmiEditSchema
{
    // [ARCHITEKTURA I ADR]
    // Edycja wymaga pełnego HMI bieżącej rodziny: kolumn elementu (w tym GUID i bit zmian), GUID i bitu zmian ekranu, operandów
    // elementów oraz rejestru DLU. Rodziny V130 i legacy ich nie mają, więc planer odmawia edycji kodem PRJ042 zamiast zgadywać.
    private static readonly (string Table, string Column)[] Required =
    [
        ("HMI_Elements", "ID"), ("HMI_Elements", "DisplayID"), ("HMI_Elements", "GUID"), ("HMI_Elements", "Type"),
        ("HMI_Elements", "VarType"), ("HMI_Elements", "Xs"), ("HMI_Elements", "Ys"), ("HMI_Elements", "Dx"),
        ("HMI_Elements", "Dy"), ("HMI_Elements", "Text"), ("HMI_Elements", "FontNumber"), ("HMI_Elements", "ColorFore"),
        ("HMI_Elements", "ColorBack"), ("HMI_Elements", "ColorForeTouch"), ("HMI_Elements", "ColorBackTouch"),
        ("HMI_Elements", "Flat3D"), ("HMI_Elements", "TouchOprndAddr"), ("HMI_Elements", "VisibleOpAddr"),
        ("HMI_Elements", "VarOprndType"), ("HMI_Elements", "VarOprndAddr"), ("HMI_Elements", "Binary"),
        ("HMI_Elements", "DownLoadDirtyBit"), ("HMI_Elements", "GroupID"),
        ("Pages", "Id"), ("Pages", "Description"), ("Pages", "GUID"), ("Pages", "DownLoadDirtyBit"),
        ("HMI_Operands", "ElementID"), ("HMI_Operands", "OprndType"), ("HMI_Operands", "OprndAddr"),
        ("HMI_Operands", "OprndNetID"), ("HMI_Operands", "OprndPurpose"),
        ("DownloadDLUs", "Guid"), ("DownloadDLUs", "TopicType"), ("DownloadDLUs", "InUse"),
        ("DownloadDLUs", "IsCompiled"), ("DownloadDLUs", "NeedToDownload"),
        ("LdrOperands", "OprndType"), ("LdrOperands", "OprndAddress"), ("LdrOperands", "OprndDescription"),
    ];

    /// <summary>Czy schemat ma wszystkie tabele i kolumny potrzebne edycji ekranów.</summary>
    public static bool IsSupported(ProjectSchemaProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return Required.All(r => profile.HasColumn(r.Table, r.Column));
    }
}
