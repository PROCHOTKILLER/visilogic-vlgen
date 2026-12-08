using System.Data.OleDb;
using VisiLogicGenerators.Core.Database;

namespace VisiLogicGenerators.Core.Subroutines;

/// <summary>Zapisuje plan <see cref="VlxPlan"/> do kopii szablonu .vlx (baza Jet, tabele <c>expimp_Ldr*</c>).</summary>
public static class VlxDatabaseWriter
{
    // [ARCHITEKTURA I ADR]
    // Szablon .vlx (z VisiLogic) zawiera schemat i rekord expimp_LdrFunctions; generator czyści tabele rungów
    // i wstawia nowe wiersze jednym zapisem transakcyjnym. Zero SQL sklejanego z danych: wszystko parametry '?'.
    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Kompaktowanie bazy (JRO) jest pominięte: wymaga COM tylko dla Jet 4.0 x86, a nieskompaktowany plik jest poprawny.
    private static readonly byte[] SingleByteZero = [0x00];
    private static readonly byte[] TwoBytesZero = new byte[2];
    private static readonly byte[] FourBytesZero = new byte[4];

    private static readonly byte[] ReturnTokensInfo = Convert.FromHexString("0000000400000008024500020100020701020000");

    private static readonly byte[] ReturnStlViewInfo = Convert.FromHexString(
        "00000002000000010000000000000002010000000000000000000000000000000000000A000000000000002000000000000000000000000100000000");

    private static readonly string[] ClearedTables = ["expimp_LdrElmsOprs", "expimp_LdrElements", "expimp_LdrStrips", "expimp_LdrOperands"];

    private const int NormalTokensAmount = 0;
    private const int ReturnTokensAmount = 4;

    /// <summary>Kopiuje szablon do <paramref name="outputPath"/> i zapisuje plan; przy błędzie usuwa niekompletny plik wynikowy.</summary>
    public static void Write(VisiLogicDatabaseOptions database, string templatePath, string outputPath, VlxPlan plan)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(templatePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(plan);

        if (!File.Exists(templatePath))
        {
            throw new FileNotFoundException($"Brak szablonu .vlx: {templatePath}", templatePath);
        }

        var fullOutput = Path.GetFullPath(outputPath);
        if (string.Equals(Path.GetFullPath(templatePath), fullOutput, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Plik wynikowy nie może być szablonem.", nameof(outputPath));
        }

        var directory = Path.GetDirectoryName(fullOutput);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.Copy(templatePath, fullOutput, overwrite: true);

        var succeeded = false;
        try
        {
            WriteCore(database, fullOutput, plan);
            succeeded = true;
        }
        finally
        {
            if (!succeeded)
            {
                // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
                // Połączenie jest już zamknięte (using w WriteCore), więc niekompletny plik można usunąć.
                TryDelete(fullOutput);
            }
        }
    }

    private static void WriteCore(VisiLogicDatabaseOptions database, string path, VlxPlan plan)
    {
        using var connection = database.OpenConnection(path, readOnly: false);
        using var transaction = connection.BeginTransaction();

        foreach (var table in ClearedTables)
        {
            // [OSTRZEŻENIA I KONSEKWENCJE]
            // Nazwy tabel pochodzą ze stałej tablicy powyżej, nigdy z danych wejściowych.
#pragma warning disable CA2100
            using var delete = new OleDbCommand($"DELETE FROM {table}", connection, transaction);
#pragma warning restore CA2100
            delete.ExecuteNonQuery();
        }

        int functionId;
        using (var select = new OleDbCommand("SELECT FuncID FROM expimp_LdrFunctions", connection, transaction))
        {
            functionId = select.ExecuteScalar() is { } value and not DBNull
                ? Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture)
                : throw new InvalidDataException("Szablon .vlx nie zawiera rekordu w expimp_LdrFunctions.");
        }

        using (var rename = new OleDbCommand("UPDATE expimp_LdrFunctions SET FuncName = ?, VscrlPos = 0", connection, transaction))
        {
            rename.Parameters.Add(Text(plan.FunctionName));
            rename.ExecuteNonQuery();
        }

        foreach (var strip in plan.Strips)
        {
            InsertStrip(connection, transaction, functionId, strip);
            foreach (var element in strip.Elements)
            {
                InsertElement(connection, transaction, element);
            }
        }

        foreach (var operand in plan.Operands)
        {
            InsertOperand(connection, transaction, operand);
        }

        transaction.Commit();
    }

    private static void InsertStrip(OleDbConnection connection, OleDbTransaction transaction, int functionId, PlannedStrip strip)
    {
        const string sql =
            "INSERT INTO expimp_LdrStrips (StripID, FuncID, SeqNum, StrpType, ShowNum, Height, IsLoaded, IsSelected, IsCompilable, " +
            "IsReturnStrip, CompileDirtyBit, ShowPowerFlow, LblName, LbComment, StrpNote, Comment, TokensInfo, StlViewInfo, ProblemsInfo, " +
            "ProblemsType, JunctionsInfo, JumpsInfo, RiseFallInfo, TokensAmount, LdrBitsCount, IsCollapsed, OrgHeight, ColorStrip) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

        using var command = new OleDbCommand(sql, connection, transaction);
        Fill(
            command,
        [
            Int(strip.StripId),
            Int(functionId),
            Int(strip.SequenceNumber),
            Int(1),
            Int(strip.SequenceNumber),
            Int(strip.Height),
            Int(0),
            Int(0),
            Int(-1),
            Int(strip.IsReturn ? -1 : 0),
            Int(-1),
            Int(0),
            Text(string.Empty),
            Text(string.Empty),
            Text(string.Empty),
            Text(strip.Comment),
            Binary(strip.IsReturn ? ReturnTokensInfo : SingleByteZero),
            Binary(strip.IsReturn ? ReturnStlViewInfo : FourBytesZero),
            Binary(FourBytesZero),
            Int(0),
            Binary(TwoBytesZero),
            Binary(FourBytesZero),
            Binary(FourBytesZero),
            Int(strip.IsReturn ? ReturnTokensAmount : NormalTokensAmount),
            Int(0),
            Int(0),
            Int(0),
            Int(0),
        ]);
        command.ExecuteNonQuery();
    }

    private static void InsertElement(OleDbConnection connection, OleDbTransaction transaction, PlannedElement element)
    {
        const string elementSql =
            "INSERT INTO expimp_LdrElements (ElmntID, StripID, ElmntType, Xs, Ys, Dx, Dy, LineFlowDirection, NumberOfInputs, " +
            "NumberOfOutputs, MoreParamsStr, MoreParamsLng, MoreParamsBin, IsMissing) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

        using (var command = new OleDbCommand(elementSql, connection, transaction))
        {
            Fill(
                command,
            [
                Int(element.ElementId),
                Int(element.StripId),
                Int(element.ElementType),
                Int(element.Xs),
                Int(element.Ys),
                Int(element.Dx),
                Int(element.Dy),
                // [OSTRZEŻENIA I KONSEKWENCJE]
                // Linie 100 w .vlx zostają z flow 0 jak do beta.9 (import potwierdzony w VisiLogic); kierunek z planu tylko dla linii 101.
                Int(element.ElementType == (int)VlxOpcode.WireVertical ? element.Flow : 0),
                Int(0),
                Int(0),
                Text(element.MoreParamsText),
                Int(0),
                new OleDbParameter { OleDbType = OleDbType.VarBinary, Value = DBNull.Value },
                Int(0),
            ]);
            command.ExecuteNonQuery();
        }

        const string bindingSql =
            "INSERT INTO expimp_LdrElmsOprs (ElmntID, Elmnt_Oprnd_Type, Elmnt_Oprnd_Adrs, Elmnt_Oprnd_NetworkId, OprndInIdx, OprndOutIdx) " +
            "VALUES (?, ?, ?, ?, ?, ?)";

        foreach (var binding in element.Bindings)
        {
            using var command = new OleDbCommand(bindingSql, connection, transaction);
            Fill(
                command,
            [
                Int(element.ElementId),
                Int(binding.TypeCode),
                Int(binding.Address),
                Int(0),
                Int(binding.InIndex),
                Int(binding.OutIndex),
            ]);
            command.ExecuteNonQuery();
        }
    }

    private static void InsertOperand(OleDbConnection connection, OleDbTransaction transaction, PlannedOperand operand)
    {
        const string sql =
            "INSERT INTO expimp_LdrOperands (OprndType, OprndAddress, NetworkID, AddressingType, OprndDescription, OprndPowerUp, " +
            "OprndEnablePowerUp, ReferenceCount, FormatView, ResetTimerOnPowerUp, TimerType) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

        using var command = new OleDbCommand(sql, connection, transaction);
        Fill(
            command,
        [
            Int(operand.TypeCode),
            Int(operand.Address),
            Int(0),
            Int(operand.AddressingType),
            Text(operand.Description),
            new OleDbParameter { OleDbType = OleDbType.Decimal, Value = operand.PowerUp },
            Int(0),
            Int(0),
            Int(0),
            Int(0),
            Int(0),
        ]);
        command.ExecuteNonQuery();
    }

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Parametry OLE DB są pozycyjne ('?'): kolejność w tablicy musi odpowiadać kolejności kolumn w poleceniu.
    private static void Fill(OleDbCommand command, OleDbParameter[] parameters)
    {
        foreach (var parameter in parameters)
        {
            command.Parameters.Add(parameter);
        }
    }

    private static OleDbParameter Int(int value) => new() { OleDbType = OleDbType.Integer, Value = value };

    private static OleDbParameter Text(string value) => new() { OleDbType = OleDbType.VarWChar, Value = value };

    private static OleDbParameter Binary(byte[] value) => new() { OleDbType = OleDbType.VarBinary, Value = value };

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Nie maskujemy pierwotnego błędu zapisu: zablokowanego pliku niekompletnego wyniku nie da się teraz usunąć.
        }
        catch (UnauthorizedAccessException)
        {
            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Brak uprawnień do usunięcia niekompletnego pliku nie może zastąpić pierwotnego błędu zapisu.
        }
    }
}
