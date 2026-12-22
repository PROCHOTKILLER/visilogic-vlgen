using System.Globalization;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Operands;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Verification;

/// <summary>Verification of an operand CSV file: header, 8192 consecutive addresses, field count and description limits.</summary>
public static class OperandsCsvVerifier
{
    public static VerificationReport VerifyFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            var missing = new VerificationReport(path);
            missing.Error("OP001", CoreText.Common_FileNotFound);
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
            report.Error("OP002", Msg.Format(CoreText.Verification_CsvHeader, OperandsCsvFormat.Header), Msg.Format(CoreText.Verification_Line, 1));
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

            var place = Msg.Format(CoreText.Verification_Line, lineNumber);
            if (line.Contains('"', StringComparison.Ordinal))
            {
                report.Warning("OP003", CoreText.Verification_CsvQuote, place);
            }

            var fields = line.TrimEnd(OperandsCsvFormat.Delimiter).Split(OperandsCsvFormat.Delimiter);
            if (fields.Length > fieldCount)
            {
                report.Error("OP004", Msg.Format(CoreText.Verification_CsvTooManyFields, fields.Length, fieldCount), place);
                expected++;
                continue;
            }

            if (!int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var address) || address != expected)
            {
                report.Error("OP005", Msg.Format(CoreText.Verification_CsvAddressOrder, fields[0], expected), place);
            }

            expected++;
            for (var c = 1; c < fields.Length; c++)
            {
                var column = OperandsCsvFormat.Columns[c];
                if (!OperandsCsvFormat.SystemColumns.Contains(column) && fields[c].Length > OperandsCsvFormat.MaxDescriptionLength)
                {
                    report.Error("OP006", Msg.Format(CoreText.Verification_CsvDescriptionTooLong, column, OperandsCsvFormat.MaxDescriptionLength), place);
                }
            }
        }

        if (expected != OperandsCsvFormat.AddressCount)
        {
            report.Error("OP007", Msg.Format(CoreText.Verification_CsvRowCount, expected, OperandsCsvFormat.AddressCount));
        }

        if (report.IsValid)
        {
            report.Info("OP000", Msg.Format(CoreText.Verification_CsvSummary, expected));
        }

        return report;
    }
}
