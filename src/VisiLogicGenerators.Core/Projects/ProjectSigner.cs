using System.Data.OleDb;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;
using VisiLogicGenerators.Core.Database;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Obliczanie sumy kontrolnej tabeli <c>LdrFunctions</c> (CRC używany w podpisie projektu).</summary>
public interface IFunctionTableCrc
{
    /// <summary>Liczy CRC tabeli funkcji bazy <paramref name="databasePath"/> (hasło dostawcy przekazywane przez wywołującego).</summary>
    long Compute(string databasePath, string password);
}

/// <summary>Implementacja przez COM <c>UnUtGlb1.clsMD5</c> z instalacji VisiLogic (tylko proces x86).</summary>
public sealed class ComFunctionTableCrc : IFunctionTableCrc
{
    public const string ProgId = "UnUtGlb1.clsMD5";

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Biblioteka COM VisiLogic jest 32-bitowa i wymaga VisiLogic na stacji; bez COM podpis jest niedostępny.
    public static bool IsAvailable => !Environment.Is64BitProcess && Type.GetTypeFromProgID(ProgId) is not null;

    public long Compute(string databasePath, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        ArgumentNullException.ThrowIfNull(password);

        var md5Type = Type.GetTypeFromProgID(ProgId)
            ?? throw new PlatformNotSupportedException($"Brak biblioteki COM {ProgId} (wymaga instalacji VisiLogic i procesu x86).");
        var connectionType = Type.GetTypeFromProgID("ADODB.Connection")
            ?? throw new PlatformNotSupportedException("Brak biblioteki COM ADODB.Connection.");
        var recordsetType = Type.GetTypeFromProgID("ADODB.Recordset")
            ?? throw new PlatformNotSupportedException("Brak biblioteki COM ADODB.Recordset.");

        object? md5 = null;
        object? connection = null;
        object? recordset = null;
        try
        {
            md5 = Activator.CreateInstance(md5Type);
            connection = Activator.CreateInstance(connectionType);
            recordset = Activator.CreateInstance(recordsetType);

            // [INTENCJA I POWÓD DZIAŁANIA]
            // ADODB wymaga własnego połączenia (Jet 4.0 + hasło dostawcy); Recordset jest statyczny (CursorLocation 3),
            // a CRC liczy biblioteka VisiLogic na zbiorze wierszy posortowanym po FuncID.
            dynamic dynamicConnection = connection!;
            dynamicConnection.Open($"Provider=Microsoft.Jet.OLEDB.4.0;Data Source={databasePath};Jet OLEDB:Database Password={password};Mode=Read");

            dynamic dynamicRecordset = recordset!;
            dynamicRecordset.CursorLocation = 3;
            dynamicRecordset.Open("SELECT * FROM LdrFunctions ORDER by FuncID", dynamicConnection, 3, 1);

            dynamic dynamicMd5 = md5!;
            object result = dynamicMd5.GenerateCrcFromResulSetData(dynamicRecordset, true);
            return Convert.ToInt64(result, CultureInfo.InvariantCulture);
        }
        catch (COMException ex)
        {
            throw new InvalidDataException($"Błąd COM przy liczeniu CRC tabeli funkcji (0x{ex.HResult:X8}).", ex);
        }
        catch (RuntimeBinderException ex)
        {
            throw new InvalidDataException("Biblioteka COM VisiLogic ma nieoczekiwany interfejs (GenerateCrcFromResulSetData).", ex);
        }
        finally
        {
            CloseQuietly(recordset);
            CloseQuietly(connection);
            Release(recordset);
            Release(connection);
            Release(md5);
        }
    }

    private static void CloseQuietly(object? comObject)
    {
        if (comObject is null)
        {
            return;
        }

        try
        {
            dynamic dynamicObject = comObject;
            dynamicObject.Close();
        }
        catch (COMException)
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Zamknięcie jest best-effort: błąd COM przy sprzątaniu nie może zasłonić wyniku ani pierwotnego błędu.
        }
        catch (RuntimeBinderException)
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Obiekt bez metody Close (nieotwarty) pomijamy.
        }
    }

    private static void Release(object? comObject)
    {
        if (comObject is not null && Marshal.IsComObject(comObject))
        {
            Marshal.FinalReleaseComObject(comObject);
        }
    }
}

/// <summary>Wynik podpisywania: czy podpis zapisano i jaką wartość <c>VscrlPos</c> trzeba było ustawić nowej funkcji.</summary>
public sealed record SignResult(bool Signed, int VscrlPos);

/// <summary>Pola ProjectTable potrzebne do podpisu: znacznik czasu (ID 121) i podpis (ID 58); wartości nie trafiają do logów.</summary>
public sealed record SignatureFields(string? Pt121, string? Pt58)
{
    public override string ToString() => nameof(SignatureFields);

    /// <summary>Czyta oba pola z bazy projektu (połączenie tylko do odczytu).</summary>
    public static SignatureFields Read(VisiLogicDatabaseOptions database, string databasePath)
    {
        ArgumentNullException.ThrowIfNull(database);
        try
        {
            using var connection = database.OpenConnection(databasePath, readOnly: true);
            using var command = new OleDbCommand("SELECT ID, StringField FROM ProjectTable WHERE ID IN (58, 121)", connection);
            using var reader = command.ExecuteReader();
            string? pt58 = null;
            string? pt121 = null;
            while (reader.Read())
            {
                var value = reader.IsDBNull(1) ? null : Convert.ToString(reader.GetValue(1), CultureInfo.InvariantCulture);
                switch (Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture))
                {
                    case 58:
                        pt58 = value;
                        break;
                    case 121:
                        pt121 = value;
                        break;
                }
            }

            return new SignatureFields(pt121, pt58);
        }
        finally
        {
            OleDbConnection.ReleaseObjectPool();
        }
    }
}

/// <summary>Podpis projektu (ProjectTable 58) po dodaniu funkcji: czysta arytmetyka oraz zapis do bazy.</summary>
public sealed class ProjectSigner(VisiLogicDatabaseOptions database, IFunctionTableCrc crc)
{
    public const int MaxVscrlPos = 200;

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Nowy podpis to cały wzór ProjectSignature dla niezmienionego PT121 i nowego CRC. Warunki:
    // 1) wzór z CRC odniesienia odtwarza bieżący podpis znak w znak (inaczej źródło jest niepodpisane lub wzór nie pasuje);
    // 2) suma części środkowej mieści się w 10 cyfrach (CRC ujemne jest dozwolone, VisiLogic sam je zapisuje);
    // 3) długość podpisu się nie zmienia. Warunek 2 można spełnić solą w VscrlPos, warunku 1 nie.
    public static bool TryComputeSignature(string? pt121, string? pt58Reference, long crcReference, long crcNew, out string? signature)
    {
        signature = null;
        if (!ReferenceMatches(pt121, pt58Reference, crcReference))
        {
            return false;
        }

        if (!ProjectSignature.TryBuild(pt121, crcNew, out var next) || next.Length != pt58Reference!.Length)
        {
            return false;
        }

        signature = next;
        return true;
    }

    /// <summary>Czy wzór z CRC odniesienia odtwarza bieżący podpis (warunek bezpiecznego przepisania podpisu).</summary>
    public static bool ReferenceMatches(string? pt121, string? pt58Reference, long crcReference) =>
        !string.IsNullOrEmpty(pt58Reference)
        && ProjectSignature.TryBuild(pt121, crcReference, out var reference)
        && string.Equals(reference, pt58Reference, StringComparison.Ordinal);

    public long ComputeCrc(string databasePath) => crc.Compute(databasePath, database.EffectivePassword);

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Gdy podpis kopii źródłowej nie odpowiada wzorowi, przerywamy bez zapisu: nadpisanie go dałoby plik, którego VisiLogic
    // nie otworzy (Error 20101025). Gdy suma części środkowej z nowym CRC wychodzi poza 10 cyfr, zmieniamy VscrlPos nowej
    // funkcji (0..200; pole kosmetyczne pozycji przewijania) i liczymy CRC ponownie. Po zapisie podpis jest odczytywany
    // i sprawdzany jeszcze raz.
    /// <summary>Podpisuje projekt po zapisie nowych funkcji; <paramref name="crcReference"/> to CRC niezmienionej kopii.</summary>
    public SignResult Sign(string databasePath, long crcReference, int newFuncId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        var fields = SignatureFields.Read(database, databasePath);
        if (!ReferenceMatches(fields.Pt121, fields.Pt58, crcReference))
        {
            throw new InvalidDataException(
                "Podpis kopii źródłowej (ProjectTable 58) nie odpowiada wzorowi z ProjectTable 121 i CRC tabeli funkcji; projektu nie podpisano. Otwórz i zapisz źródło w VisiLogic, potem powtórz.");
        }

        for (var position = 0; position <= MaxVscrlPos; position++)
        {
            if (position > 0)
            {
                SetVscrlPos(databasePath, newFuncId, position);
            }

            var crcNew = ComputeCrc(databasePath);
            if (TryComputeSignature(fields.Pt121, fields.Pt58, crcReference, crcNew, out var signature))
            {
                WritePt58(databasePath, signature!);
                var written = SignatureFields.Read(database, databasePath);
                if (ProjectSignature.Check(written.Pt121, written.Pt58, ComputeCrc(databasePath)) != ProjectSignatureState.Verified)
                {
                    throw new InvalidDataException("Zapisany podpis projektu nie przeszedł kontroli wzoru i CRC.");
                }

                return new SignResult(true, position);
            }
        }

        throw new InvalidDataException("Nie udało się dobrać poprawnego podpisu projektu (część środkowa poza 10 cyframi dla VscrlPos 0..200).");
    }

    private void WritePt58(string databasePath, string value)
    {
        try
        {
            using var connection = database.OpenConnection(databasePath, readOnly: false);
            using var command = new OleDbCommand("UPDATE ProjectTable SET StringField = ? WHERE ID = 58", connection);
            command.Parameters.Add(new OleDbParameter { OleDbType = OleDbType.VarWChar, Value = value });
            if (command.ExecuteNonQuery() != 1)
            {
                throw new InvalidDataException("Nie zaktualizowano ProjectTable 58 (oczekiwano jednego wiersza).");
            }
        }
        finally
        {
            OleDbConnection.ReleaseObjectPool();
        }
    }

    private void SetVscrlPos(string databasePath, int funcId, int position)
    {
        try
        {
            using var connection = database.OpenConnection(databasePath, readOnly: false);
            using var command = new OleDbCommand("UPDATE LdrFunctions SET VscrlPos = ? WHERE FuncID = ?", connection);
            command.Parameters.Add(new OleDbParameter { OleDbType = OleDbType.Integer, Value = position });
            command.Parameters.Add(new OleDbParameter { OleDbType = OleDbType.Integer, Value = funcId });
            command.ExecuteNonQuery();
        }
        finally
        {
            OleDbConnection.ReleaseObjectPool();
        }
    }
}
