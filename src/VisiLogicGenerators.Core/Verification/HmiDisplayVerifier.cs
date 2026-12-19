using System.Data.OleDb;
using System.Globalization;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.HmiDisplays;

namespace VisiLogicGenerators.Core.Verification;

/// <summary>Ustawienia weryfikatora ekranów; limit skoków domyślnie wynika z reguły V350 (4 skoki na ekran).</summary>
public sealed record HmiVerifyOptions(int MaxJumpsPerDisplay = HmiCodes.MaxJumpsPerDisplay, HmiScreen? Screen = null);

public sealed record HmiElementRow(
    int? Id,
    int? DisplayId,
    int? Type,
    int? Xs,
    int? Ys,
    int? Dx,
    int? Dy,
    bool HasBinary,
    int? FontNumber = null,
    string? Text = null,
    int? HatchStyle = null,
    int? PenWidth = null);

public sealed record HmiJumpRow(int? PageNum, int? DispOpAddress);

public sealed record HmiOperandRow(int? ElementId);

/// <summary>Zawartość bazy ekranów potrzebna do weryfikacji.</summary>
public sealed record HmiSnapshot(
    IReadOnlyList<int> PageIds,
    int PagesAllCount,
    int NotesCount,
    IReadOnlyList<HmiElementRow> Elements,
    IReadOnlyList<HmiJumpRow> Jumps,
    IReadOnlyList<HmiOperandRow> Operands);

/// <summary>Weryfikacja archiwum .vld: kontener ZIP, spójność tabel stron, geometria, powiązania i limit skoków.</summary>
public static class HmiDisplayVerifier
{
    public static VerificationReport VerifyFile(VisiLogicDatabaseOptions database, string vldPath, HmiVerifyOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(vldPath);
        var report = new VerificationReport(vldPath);
        if (!File.Exists(vldPath))
        {
            report.Error("VLD001", "Plik nie istnieje.");
            return report;
        }

        var work = HmiVldArchive.CreateWorkDirectory("vld_verify");
        try
        {
            var udb = Path.Combine(work, HmiVldArchive.DatabaseEntryName);
            try
            {
                if (!HmiVldArchive.TryExtractDatabase(vldPath, udb))
                {
                    report.Error("VLD002", $"Archiwum nie zawiera wpisu {HmiVldArchive.DatabaseEntryName}.");
                    return report;
                }
            }
            catch (InvalidDataException ex)
            {
                report.Error("VLD003", $"Plik nie jest poprawnym archiwum ZIP: {ex.Message}");
                return report;
            }

            try
            {
                return Verify(ReadSnapshot(database, udb), vldPath, options);
            }
            catch (OleDbException ex)
            {
                // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
                // Schemat bazy zależy od wersji VisiLogic; brak tabeli lub kolumny nie powinien kończyć się wyjątkiem.
                // [OSTRZEŻENIA I KONSEKWENCJE]
                // To błąd, nie ostrzeżenie: żadna kontrola ekranów się nie wykonała, więc raport bez błędów
                // (kod wyjścia 0) fałszywie potwierdzałby poprawność pliku, którego nie udało się odczytać.
                report.Error("VLD004", $"Nie udało się odczytać bazy ekranów (schemat?): {ex.Message}");
                return report;
            }
        }
        finally
        {
            HmiVldArchive.TryDeleteDirectory(work);
        }
    }

    public static VerificationReport Verify(HmiSnapshot snapshot, string target = "vld", HmiVerifyOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var settings = options ?? new HmiVerifyOptions();
        var report = new VerificationReport(target);

        if (snapshot.PageIds.Count == 0)
        {
            report.Error("VLD010", "Tabela Pages jest pusta (0 ekranów).");
        }
        else if (snapshot.PageIds.Count != snapshot.PagesAllCount || snapshot.PageIds.Count != snapshot.NotesCount)
        {
            report.Error("VLD011", $"Niezgodne tabele: Pages={snapshot.PageIds.Count}, Pages_all={snapshot.PagesAllCount}, DisplayNote={snapshot.NotesCount}.");
        }

        CheckJumps(snapshot, settings, report);
        CheckElements(snapshot, settings.Screen ?? HmiScreen.Default, report);

        if (report.IsValid)
        {
            report.Info("VLD000", $"Ekranów: {snapshot.PageIds.Count}, elementów: {snapshot.Elements.Count}, skoków: {snapshot.Jumps.Count}.");
        }

        return report;
    }

    private static void CheckJumps(HmiSnapshot snapshot, HmiVerifyOptions options, VerificationReport report)
    {
        if (options.MaxJumpsPerDisplay > HmiCodes.MaxJumpsPerDisplay)
        {
            report.Warning(
                "VLD020",
                $"Skonfigurowany limit skoków ({options.MaxJumpsPerDisplay}) jest większy niż reguła V350 ({HmiCodes.MaxJumpsPerDisplay} na ekran).");
        }

        var pageIds = snapshot.PageIds.ToHashSet();
        foreach (var group in snapshot.Jumps.Where(j => j.PageNum is not null).GroupBy(j => j.PageNum!.Value))
        {
            var count = group.Count();
            if (count > options.MaxJumpsPerDisplay)
            {
                report.Error("VLD021", $"Ekran {group.Key} ma {count} skoków, limit wynosi {options.MaxJumpsPerDisplay}.");
            }
            else if (count > HmiCodes.MaxJumpsPerDisplay)
            {
                report.Warning("VLD022", $"Ekran {group.Key} ma {count} skoków; V350 obsługuje maksymalnie {HmiCodes.MaxJumpsPerDisplay}.");
            }

            if (pageIds.Count > 0 && !pageIds.Contains(group.Key))
            {
                report.Error("VLD023", $"Skoki przypisane do nieistniejącego ekranu {group.Key}.");
            }
        }

        foreach (var jump in snapshot.Jumps.Where(j => j.DispOpAddress is not null && pageIds.Count > 0 && !pageIds.Contains(j.DispOpAddress.Value)))
        {
            report.Error("VLD024", $"Skok z ekranu {jump.PageNum} wskazuje nieistniejący ekran {jump.DispOpAddress}.");
        }
    }

    private static void CheckElements(HmiSnapshot snapshot, HmiScreen screen, VerificationReport report)
    {
        var pageIds = snapshot.PageIds.ToHashSet();
        var elementIds = new HashSet<int>();

        foreach (var element in snapshot.Elements)
        {
            var place = $"element {element.Id?.ToString(CultureInfo.InvariantCulture) ?? "NULL"}";
            if (element.Id is null || element.DisplayId is null || element.Type is null
                || element.Xs is null || element.Ys is null || element.Dx is null || element.Dy is null)
            {
                report.Error("VLD030", "Element z NULL w polach obowiązkowych.", place);
                continue;
            }

            if (!elementIds.Add(element.Id.Value))
            {
                report.Error("VLD031", "Powtórzone ID elementu.", place);
            }

            if (pageIds.Count > 0 && !pageIds.Contains(element.DisplayId.Value))
            {
                report.Error("VLD032", $"Element wskazuje nieistniejący ekran {element.DisplayId}.", place);
            }

            if (!screen.Contains(element.Xs.Value, element.Ys.Value, element.Dx.Value, element.Dy.Value))
            {
                report.Error(
                    "VLD033",
                    $"Element poza ekranem {screen}: Xs={element.Xs}, Ys={element.Ys}, Dx={element.Dx}, Dy={element.Dy}.",
                    place);
            }

            if (element.Type == HmiCodes.Variable && !element.HasBinary)
            {
                report.Error("VLD034", "Element zmiennej nie ma property bag (Binary = NULL).", place);
            }

            CheckText(element, place, report);

            if (element.Type == HmiCodes.Rectangle && element.HatchStyle is { } hatch && hatch != HmiCodes.HatchNone)
            {
                report.Warning("VLD038", $"Ramka z HatchStyle {hatch} jest rysowana jako kreskowana plama; ramka VisiLogic ma HatchStyle {HmiCodes.HatchNone} i PenWidth 1.", place);
            }
            else if (element.Type == HmiCodes.Rectangle && element.PenWidth == 0)
            {
                report.Warning("VLD038", "Ramka z PenWidth 0 nie ma widocznego obrysu.", place);
            }
        }

        foreach (var operand in snapshot.Operands.Where(o => o.ElementId is null || !elementIds.Contains(o.ElementId.Value)))
        {
            report.Error("VLD035", $"Powiązanie operandu wskazuje nieistniejący element {operand.ElementId?.ToString(CultureInfo.InvariantCulture) ?? "NULL"}.");
        }
    }

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Etykieta lub przycisk, w którym tekst nie mieści się w polu, nie jest kompilowany przez VisiLogic i nie
    // pojawia się na sterowniku. Czcionka spoza szablonu może istnieć w projekcie docelowym, więc to tylko ostrzeżenie.
    private static void CheckText(HmiElementRow element, string place, VerificationReport report)
    {
        if (element.Type is not (HmiCodes.Label or HmiCodes.Button) || element.FontNumber is not { } fontNumber)
        {
            return;
        }

        if (!HmiFonts.TryGet(fontNumber, out var font))
        {
            report.Warning("VLD037", $"Czcionka {fontNumber} nie występuje w szablonie ekranów; sprawdź, czy istnieje w projekcie VisiLogic.", place);
            return;
        }

        var text = element.Text ?? string.Empty;
        var margin = element.Type == HmiCodes.Button ? 4 : 2;
        if (element.Dy < font.MinElementHeight || font.TextWidth(text) + margin > element.Dx)
        {
            report.Error(
                "VLD036",
                $"Tekst '{text}' nie mieści się w elemencie {element.Dx}x{element.Dy} czcionką {font.Name} (min. wys. {font.MinElementHeight} px, szer. ok. {font.TextWidth(text) + margin} px); VisiLogic nie skompiluje elementu.",
                place);
        }
    }

    public static HmiSnapshot ReadSnapshot(VisiLogicDatabaseOptions database, string udbPath)
    {
        using var connection = database.OpenConnection(udbPath, readOnly: true, usePassword: false);
        return new HmiSnapshot(
            Query(connection, "SELECT Id FROM Pages", r => Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture)),
            Scalar(connection, "SELECT COUNT(*) FROM Pages_all"),
            Scalar(connection, "SELECT COUNT(*) FROM DisplayNote"),
            Query(
                connection,
                "SELECT ID, DisplayID, [Type], Xs, Ys, Dx, Dy, [Binary], FontNumber, [Text], HatchStyle, PenWidth FROM HMI_Elements",
                r => new HmiElementRow(
                    Int(r, 0),
                    Int(r, 1),
                    Int(r, 2),
                    Int(r, 3),
                    Int(r, 4),
                    Int(r, 5),
                    Int(r, 6),
                    !r.IsDBNull(7),
                    Int(r, 8),
                    r.IsDBNull(9) ? null : Convert.ToString(r.GetValue(9), CultureInfo.InvariantCulture),
                    Int(r, 10),
                    Int(r, 11))),
            Query(connection, "SELECT PageNum, DispOpAddress FROM HMIJumps", r => new HmiJumpRow(Int(r, 0), Int(r, 1))),
            Query(connection, "SELECT ElementID FROM HMI_Operands", r => new HmiOperandRow(Int(r, 0))));
    }

    private static int Scalar(OleDbConnection connection, string sql)
    {
        using var command = new OleDbCommand(sql, connection);
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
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
}
