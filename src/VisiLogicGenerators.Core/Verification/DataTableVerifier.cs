using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Operands;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Verification;

/// <summary>Verification of a Data Tables XML file (<c>PLC_DB</c>): structure, column types, sizes and element descriptions.</summary>
public static class DataTableVerifier
{
    private const int MaxXmlFieldType = 6;
    private const int MaxValue = 65535;

    public static VerificationReport VerifyFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var report = new VerificationReport(path);
        if (!File.Exists(path))
        {
            report.Error("DT001", CoreText.Common_FileNotFound);
            return report;
        }

        // [INTENT AND RATIONALE]
        // The parser reads the bytes itself so that the encoding declared by the file (windows-1250) is honoured.
        _ = OperandsCsvFormat.FileEncoding;
        using var stream = File.OpenRead(path);
        return Verify(settings => XmlReader.Create(stream, settings), report);
    }

    public static VerificationReport VerifyXml(string xml, string target = "datatables")
    {
        ArgumentNullException.ThrowIfNull(xml);
        using var stringReader = new StringReader(xml);
        return Verify(settings => XmlReader.Create(stringReader, settings), new VerificationReport(target));
    }

    // [WARNINGS AND CONSEQUENCES]
    // Parser with DtdProcessing.Prohibit and no resolver: the file comes from outside, so entities and DTDs are rejected (XXE).
    private static VerificationReport Verify(Func<XmlReaderSettings, XmlReader> open, VerificationReport report)
    {
        XDocument document;
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = open(settings);
            document = XDocument.Load(reader);
        }
        catch (XmlException ex)
        {
            report.Error("DT002", Msg.Format(CoreText.Verification_DtInvalidXml, ex.Message));
            return report;
        }

        if (document.Root is not { Name.LocalName: "PLC_DB" } root)
        {
            report.Error("DT003", CoreText.Verification_DtRootElement);
            return report;
        }

        var tables = root.Elements("Table").ToList();
        if (tables.Count == 0)
        {
            report.Error("DT004", CoreText.Verification_DtNoTables);
            return report;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var t = 0; t < tables.Count; t++)
        {
            VerifyTable(tables[t], Msg.Format(CoreText.Verification_DtTablePlace, t + 1), names, report);
        }

        if (report.IsValid)
        {
            report.Info("DT000", Msg.Format(CoreText.Verification_DtSummary, tables.Count));
        }

        return report;
    }

    private static void VerifyTable(XElement table, string place, HashSet<string> names, VerificationReport report)
    {
        var name = table.Element("Description")?.Value.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            report.Error("DT010", CoreText.Verification_DtNoTableName, place);
        }
        else if (!names.Add(name))
        {
            report.Warning("DT011", Msg.Format(CoreText.Verification_DtDuplicateTableName, name), place);
        }

        if (!TryReadNumber(table, "RowsCount", out var rows) || rows < 1)
        {
            report.Error("DT012", CoreText.Verification_DtNumOfRows, place);
        }

        var columns = table.Elements("Column").ToList();
        if (columns.Count == 0)
        {
            report.Error("DT013", CoreText.Verification_DtNoColumns, place);
            return;
        }

        if (!TryReadNumber(table, "FieldsCount", out var fields) || fields != columns.Count)
        {
            report.Error("DT013", Msg.Format(CoreText.Verification_DtFieldsCount, columns.Count), place);
        }

        for (var c = 0; c < columns.Count; c++)
        {
            VerifyColumn(columns[c], Msg.Format(CoreText.Verification_DtColumnPlace, place, c + 1), report);
        }
    }

    private static void VerifyColumn(XElement column, string place, VerificationReport report)
    {
        if (string.IsNullOrWhiteSpace(column.Element("Description")?.Value))
        {
            report.Error("DT014", CoreText.Verification_DtNoColumnDescription, place);
        }

        DataTableType? type = TryReadNumber(column, "FieldType", out var fieldType) && fieldType <= MaxXmlFieldType
            ? DataTableTypes.FromFieldType(fieldType)
            : null;
        var sizeOk = TryReadNumber(column, "Size", out var size) && size is >= 1 and <= MaxValue;
        var elementsOk = TryReadNumber(column, "ElementsCount", out var elements) && elements is >= 1 and <= MaxValue;

        var consistent = type is { } known && sizeOk && elementsOk
            && (known == DataTableType.String
                ? elements == 1
                : DataTableTypes.ByteWidth(known, elements) == size);
        if (!consistent)
        {
            report.Error("DT015", CoreText.Verification_DtBadTypeOrSize, place);
            return;
        }

        // [WARNINGS AND CONSEQUENCES]
        // VisiLogic imports an array column without a message, but it cannot open the tables of that project afterwards.
        if (elements > 1)
        {
            report.Error("DT016", Msg.Format(CoreText.Verification_DtArrayColumn, elements), place);
        }
    }

    private static bool TryReadNumber(XElement parent, string name, out int value) =>
        int.TryParse(parent.Element(name)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out value);
}
