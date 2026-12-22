using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Verification;

/// <summary>Verification of a Data Tables XML file: structure, column types and agreement of the CellsData size with the declaration.</summary>
public static class DataTableVerifier
{
    public static VerificationReport VerifyFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var report = new VerificationReport(path);
        if (!File.Exists(path))
        {
            report.Error("DT001", CoreText.Common_FileNotFound);
            return report;
        }

        return VerifyXml(File.ReadAllText(path), path);
    }

    // [WARNINGS AND CONSEQUENCES]
    // Parser with DtdProcessing.Prohibit and no resolver: the file comes from outside, so entities and DTDs are rejected (XXE).
    public static VerificationReport VerifyXml(string xml, string target = "datatables")
    {
        ArgumentNullException.ThrowIfNull(xml);
        var report = new VerificationReport(target);

        XDocument document;
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var stringReader = new StringReader(xml);
            using var reader = XmlReader.Create(stringReader, settings);
            document = XDocument.Load(reader);
        }
        catch (XmlException ex)
        {
            report.Error("DT002", Msg.Format(CoreText.Verification_DtInvalidXml, ex.Message));
            return report;
        }

        if (document.Root is not { Name.LocalName: "DataTables" } root)
        {
            report.Error("DT003", CoreText.Verification_DtRootElement);
            return report;
        }

        var tables = root.Elements("DataTable").ToList();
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
        var name = table.Element("Name")?.Value.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            report.Error("DT010", CoreText.Verification_DtNoTableName, place);
        }
        else if (!names.Add(name))
        {
            report.Warning("DT011", Msg.Format(CoreText.Verification_DtDuplicateTableName, name), place);
        }

        if (!int.TryParse(table.Element("NumOfRows")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var rows) || rows < 1)
        {
            report.Error("DT012", CoreText.Verification_DtNumOfRows, place);
            return;
        }

        var columns = table.Element("Columns")?.Elements("Column").ToList() ?? [];
        if (columns.Count == 0)
        {
            report.Error("DT013", CoreText.Verification_DtNoColumns, place);
            return;
        }

        long rowWidth = 0;
        var columnsValid = true;
        for (var c = 0; c < columns.Count; c++)
        {
            var columnPlace = Msg.Format(CoreText.Verification_DtColumnPlace, place, c + 1);
            if (string.IsNullOrWhiteSpace(columns[c].Element("Description")?.Value))
            {
                report.Error("DT014", CoreText.Verification_DtNoColumnDescription, columnPlace);
            }

            var typeOk = int.TryParse(columns[c].Element("DataType")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var typeCode)
                && DataTableTypes.IsKnown(typeCode);
            var sizeOk = int.TryParse(columns[c].Element("Size")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var size) && size >= 1;
            if (!typeOk || !sizeOk)
            {
                report.Error("DT015", CoreText.Verification_DtBadTypeOrSize, columnPlace);
                columnsValid = false;
                continue;
            }

            rowWidth += (long)DataTableTypes.ElementWidth((DataTableType)typeCode) * size;
        }

        if (!columnsValid)
        {
            return;
        }

        var cells = table.Element("CellsData")?.Value.Trim();
        if (string.IsNullOrEmpty(cells))
        {
            report.Error("DT016", CoreText.Verification_DtCellsDataEmpty, place);
        }
        else
        {
            var buffer = new byte[(cells.Length * 3 / 4) + 3];
            if (!Convert.TryFromBase64String(cells, buffer, out var written))
            {
                report.Error("DT017", CoreText.Verification_DtCellsDataNotBase64, place);
            }
            else if (written != rows * rowWidth)
            {
                report.Error("DT018", Msg.Format(CoreText.Verification_DtCellsDataSize, written, rows * rowWidth), place);
            }
        }

        var rowCount = table.Element("Rows")?.Elements("Row").Count() ?? 0;
        if (rowCount != rows)
        {
            report.Warning("DT019", Msg.Format(CoreText.Verification_DtRowCount, rowCount, rows), place);
        }
    }
}
