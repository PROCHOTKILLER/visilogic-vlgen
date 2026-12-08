using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using VisiLogicGenerators.Core.DataTables;

namespace VisiLogicGenerators.Core.Verification;

/// <summary>Weryfikacja pliku XML Data Tables: struktura, typy kolumn i zgodność rozmiaru CellsData z deklaracją.</summary>
public static class DataTableVerifier
{
    public static VerificationReport VerifyFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var report = new VerificationReport(path);
        if (!File.Exists(path))
        {
            report.Error("DT001", "Plik nie istnieje.");
            return report;
        }

        return VerifyXml(File.ReadAllText(path), path);
    }

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Parser z DtdProcessing.Prohibit i bez resolvera: plik pochodzi z zewnątrz, więc encje i DTD są odrzucane (XXE).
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
            report.Error("DT002", $"Niepoprawny XML: {ex.Message}");
            return report;
        }

        if (document.Root is not { Name.LocalName: "DataTables" } root)
        {
            report.Error("DT003", "Elementem głównym musi być <DataTables>.");
            return report;
        }

        var tables = root.Elements("DataTable").ToList();
        if (tables.Count == 0)
        {
            report.Error("DT004", "Brak elementów <DataTable>.");
            return report;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var t = 0; t < tables.Count; t++)
        {
            VerifyTable(tables[t], $"tabela {t + 1}", names, report);
        }

        if (report.IsValid)
        {
            report.Info("DT000", $"Zweryfikowano tabel: {tables.Count}.");
        }

        return report;
    }

    private static void VerifyTable(XElement table, string place, HashSet<string> names, VerificationReport report)
    {
        var name = table.Element("Name")?.Value.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            report.Error("DT010", "Brak nazwy tabeli.", place);
        }
        else if (!names.Add(name))
        {
            report.Warning("DT011", $"Nazwa tabeli '{name}' powtarza się.", place);
        }

        if (!int.TryParse(table.Element("NumOfRows")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var rows) || rows < 1)
        {
            report.Error("DT012", "NumOfRows musi być liczbą dodatnią.", place);
            return;
        }

        var columns = table.Element("Columns")?.Elements("Column").ToList() ?? [];
        if (columns.Count == 0)
        {
            report.Error("DT013", "Tabela nie ma kolumn.", place);
            return;
        }

        long rowWidth = 0;
        var columnsValid = true;
        for (var c = 0; c < columns.Count; c++)
        {
            var columnPlace = $"{place}, kolumna {c + 1}";
            if (string.IsNullOrWhiteSpace(columns[c].Element("Description")?.Value))
            {
                report.Error("DT014", "Brak opisu kolumny.", columnPlace);
            }

            var typeOk = int.TryParse(columns[c].Element("DataType")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var typeCode)
                && DataTableTypes.IsKnown(typeCode);
            var sizeOk = int.TryParse(columns[c].Element("Size")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var size) && size >= 1;
            if (!typeOk || !sizeOk)
            {
                report.Error("DT015", "DataType (1..9) lub Size (>= 1) niepoprawne.", columnPlace);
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
            report.Error("DT016", "CellsData jest puste.", place);
        }
        else
        {
            var buffer = new byte[(cells.Length * 3 / 4) + 3];
            if (!Convert.TryFromBase64String(cells, buffer, out var written))
            {
                report.Error("DT017", "CellsData nie jest poprawnym Base64.", place);
            }
            else if (written != rows * rowWidth)
            {
                report.Error("DT018", $"CellsData ma {written} B, oczekiwano {rows * rowWidth} B (wiersze x szerokość wiersza).", place);
            }
        }

        var rowCount = table.Element("Rows")?.Elements("Row").Count() ?? 0;
        if (rowCount != rows)
        {
            report.Warning("DT019", $"Liczba <Row> ({rowCount}) różni się od NumOfRows ({rows}).", place);
        }
    }
}
