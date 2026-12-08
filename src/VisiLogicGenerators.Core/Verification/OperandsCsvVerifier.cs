using System.Globalization;
using VisiLogicGenerators.Core.Operands;

namespace VisiLogicGenerators.Core.Verification;

/// <summary>Weryfikacja pliku CSV operandów: nagłówek, 8192 kolejne adresy, liczba pól i limity opisów.</summary>
public static class OperandsCsvVerifier
{
    public static VerificationReport VerifyFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            var missing = new VerificationReport(path);
            missing.Error("OP001", "Plik nie istnieje.");
            return missing;
        }

        using var reader = new StreamReader(path, OperandsCsvFormat.FileEncoding);
        return Verify(reader, path);
    }

    public static VerificationReport Verify(TextReader reader, string target = "operands.csv")
    {
        ArgumentNullException.ThrowIfNull(reader);
        var report = new VerificationReport(target);

        var header = reader.ReadLine();
        if (header is null || header.TrimEnd(OperandsCsvFormat.Delimiter) != OperandsCsvFormat.Header)
        {
            report.Error("OP002", $"Nagłówek niezgodny ze specyfikacją (oczekiwano: {OperandsCsvFormat.Header}).", "wiersz 1");
            return report;
        }

        var expected = 0;
        var lineNumber = 1;
        var fieldCount = OperandsCsvFormat.Columns.Count;
        while (reader.ReadLine() is { } line)
        {
            lineNumber++;
            if (line.Length == 0)
            {
                continue;
            }

            var place = $"wiersz {lineNumber}";
            if (line.Contains('"', StringComparison.Ordinal))
            {
                report.Warning("OP003", "Cudzysłów w wierszu: parser VisiLogic go nie obsługuje.", place);
            }

            var fields = line.TrimEnd(OperandsCsvFormat.Delimiter).Split(OperandsCsvFormat.Delimiter);
            if (fields.Length > fieldCount)
            {
                report.Error("OP004", $"Za dużo pól ({fields.Length} > {fieldCount}); opis zawiera przecinek?", place);
                expected++;
                continue;
            }

            if (!int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var address) || address != expected)
            {
                report.Error("OP005", $"Adres '{fields[0]}' poza kolejnością (oczekiwano {expected}).", place);
            }

            expected++;
            for (var c = 1; c < fields.Length; c++)
            {
                var column = OperandsCsvFormat.Columns[c];
                if (!OperandsCsvFormat.SystemColumns.Contains(column) && fields[c].Length > OperandsCsvFormat.MaxDescriptionLength)
                {
                    report.Error("OP006", $"Opis {column} dłuższy niż {OperandsCsvFormat.MaxDescriptionLength} znaków.", place);
                }
            }
        }

        if (expected != OperandsCsvFormat.AddressCount)
        {
            report.Error("OP007", $"Liczba wierszy danych {expected}, oczekiwano {OperandsCsvFormat.AddressCount}.");
        }

        if (report.IsValid)
        {
            report.Info("OP000", $"Zweryfikowano {expected} adresów.");
        }

        return report;
    }
}
