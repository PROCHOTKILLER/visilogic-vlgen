using System.Buffers.Binary;
using System.Text;
using System.Xml.Linq;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Tests;

public sealed class DataTableTests
{
    private const string SingleColumnTemplate =
        """{"tables":[{"name":"T","rows":1,"columns":[{"name":"A","type":"__TYPE__","size":__SIZE__}],"data":[[__CELL__]]}]}""";

    static DataTableTests()
    {
        // [INTENCJA I POWÓD DZIAŁANIA]
        // Dekodowanie tekstu Windows-1250 w testach wymaga zarejestrowanego dostawcy stron kodowych.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    private static readonly DataTableColumnSpec[] AllTypeColumns =
    [
        new("Bajt", DataTableType.Byte, 1),
        new("Calkowita", DataTableType.Integer, 1),
        new("Bez znaku 16", DataTableType.UInt16, 1),
        new("Dluga", DataTableType.Long, 1),
        new("Bez znaku 32", DataTableType.UInt32, 1),
        new("Zmiennoprzecinkowa", DataTableType.Float, 1),
        new("Logiczna", DataTableType.Boolean, 1),
        new("Tekst", DataTableType.String, 8),
        new("Zegar", DataTableType.Timer, 1),
        new("Tablica", DataTableType.Integer, 3),
    ];

    private static DataTableSpec AllTypesSpec() => new(
        "Rec&Test",
        2,
        PartOfProject: true,
        ReadOnly: false,
        AllTypeColumns,
        [["200", "-1234", "65535", "-100000", "4000000000", "1.5", "true", "Zażółć", "123456", "1;2;3"]]);

    private static string SingleColumnJson(string type, int size, string cell) =>
        SingleColumnTemplate
            .Replace("__TYPE__", type, StringComparison.Ordinal)
            .Replace("__SIZE__", size.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("__CELL__", cell, StringComparison.Ordinal);

    private static byte[] DecodeCells(string xml, int tableIndex = 0)
    {
        var table = XDocument.Parse(xml).Root!.Elements("DataTable").ElementAt(tableIndex);
        return Convert.FromBase64String(table.Element("CellsData")!.Value);
    }

    private static string ReplaceCells(string xml, string newValue)
    {
        var document = XDocument.Parse(xml);
        document.Descendants("CellsData").First().Value = newValue;
        return document.ToString();
    }

    [Fact]
    public void ExampleFile_LoadsResolvesAndEncodesRecipes()
    {
        var tables = DataTableDefinition.Load(ExampleFiles.Path("datatable.json")).Resolve();

        var table = Assert.Single(tables);
        Assert.Equal("ReceptyPompy", table.Name);
        Assert.Equal(4, table.NumOfRows);
        Assert.True(table.PartOfProject);
        Assert.Equal(4, table.Columns.Count);
        Assert.Equal(16 + 2 + 4 + 2, table.RowByteSize);

        var cells = table.BuildCellsData();
        Assert.Equal(4 * table.RowByteSize, cells.Length);
        Assert.Equal("Pompa 1", Encoding.GetEncoding(1250).GetString(cells, 0, 16).TrimEnd());
        Assert.Equal(10, BinaryPrimitives.ReadInt16LittleEndian(cells.AsSpan(16)));
        Assert.Equal(3600, BinaryPrimitives.ReadInt32LittleEndian(cells.AsSpan(18)));
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(cells.AsSpan(22)));
        Assert.Equal(0, BinaryPrimitives.ReadInt16LittleEndian(cells.AsSpan(table.RowByteSize + 22)));
        Assert.Equal(1800, BinaryPrimitives.ReadInt32LittleEndian(cells.AsSpan(table.RowByteSize + 18)));
    }

    [Fact]
    public void Resolve_ReportsStructuralErrorsTogether()
    {
        const string json = """
            {"tables":[
              {"name":"A","rows":1,"columns":[{"name":"X","type":"Bogus"}],"data":[]},
              {"name":"A","rows":1,"columns":[{"name":"X","type":"Integer"},{"name":"x","type":"Integer"}],"data":[[1],[2]]}
            ]}
            """;

        var ex = Assert.Throws<DefinitionException>(() => DataTableDefinition.Parse(json).Resolve());

        Assert.Contains("invalid type 'Bogus'", ex.Message, StringComparison.Ordinal);
        Assert.Contains("name 'A' is repeated", ex.Message, StringComparison.Ordinal);
        Assert.Contains("column name 'x' is repeated", ex.Message, StringComparison.Ordinal);
        Assert.Contains("2 data rows were given", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Resolve_RejectsMissingTables()
    {
        var ex = Assert.Throws<DefinitionException>(() => DataTableDefinition.Parse("""{"tables":[]}""").Resolve());

        Assert.Contains("no tables", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Byte", 1, "256", "is outside the range")]
    [InlineData("Byte", 1, "-1", "is outside the range")]
    [InlineData("Integer", 1, "40000", "is outside the range")]
    [InlineData("UInt16", 1, "-5", "is outside the range")]
    [InlineData("Long", 1, "3000000000", "is outside the range")]
    [InlineData("UInt32", 1, "4294967296", "is outside the range")]
    [InlineData("Timer", 1, "-1", "is outside the range")]
    [InlineData("Integer", 1, "1.5", "is not an integer")]
    [InlineData("Float", 1, "\"abc\"", "is not a floating-point number")]
    [InlineData("Boolean", 1, "\"maybe\"", "is not a Boolean value")]
    [InlineData("Integer", 2, "[1,2,3]", "3 values were given")]
    [InlineData("String", 4, "\"abcde\"", "the text has 5 characters")]
    [InlineData("String", 8, "\"Привет\"", "outside the Windows-1250 code page")]
    public void Resolve_RejectsInvalidCellValues(string type, int size, string cell, string expectedFragment)
    {
        var ex = Assert.Throws<DefinitionException>(() => DataTableDefinition.Parse(SingleColumnJson(type, size, cell)).Resolve());

        Assert.Contains(expectedFragment, ex.Message, StringComparison.Ordinal);
        Assert.Contains("row 1", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Byte", 1, "255")]
    [InlineData("Integer", 1, "-32768")]
    [InlineData("UInt16", 1, "65535")]
    [InlineData("Long", 1, "-2147483648")]
    [InlineData("UInt32", 1, "4294967295")]
    [InlineData("String", 4, "\"abcd\"")]
    [InlineData("Boolean", 1, "false")]
    public void Resolve_AcceptsValuesAtRangeBoundaries(string type, int size, string cell)
    {
        var tables = DataTableDefinition.Parse(SingleColumnJson(type, size, cell)).Resolve();

        Assert.Single(tables);
    }

    [Theory]
    [InlineData("Byte", DataTableType.Byte)]
    [InlineData("integer", DataTableType.Integer)]
    [InlineData("UINT16", DataTableType.UInt16)]
    [InlineData("4", DataTableType.Long)]
    [InlineData("5", DataTableType.UInt32)]
    [InlineData("6", DataTableType.Float)]
    [InlineData(" boolean ", DataTableType.Boolean)]
    [InlineData("8", DataTableType.String)]
    [InlineData("Timer", DataTableType.Timer)]
    public void Types_TryParseAcceptsNamesAndNumbers(string text, DataTableType expected)
    {
        Assert.True(DataTableTypes.TryParse(text, out var type));
        Assert.Equal(expected, type);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("10")]
    [InlineData("Bogus")]
    [InlineData("-1")]
    public void Types_TryParseRejectsUnknownValues(string? text)
    {
        Assert.False(DataTableTypes.TryParse(text, out _));
    }

    [Theory]
    [InlineData(DataTableType.Byte, 1)]
    [InlineData(DataTableType.Integer, 2)]
    [InlineData(DataTableType.UInt16, 2)]
    [InlineData(DataTableType.Long, 4)]
    [InlineData(DataTableType.UInt32, 4)]
    [InlineData(DataTableType.Float, 4)]
    [InlineData(DataTableType.Boolean, 2)]
    [InlineData(DataTableType.String, 1)]
    [InlineData(DataTableType.Timer, 4)]
    public void Types_ElementWidthMatchesVisiLogicLayout(DataTableType type, int width)
    {
        Assert.Equal(width, DataTableTypes.ElementWidth(type));
    }

    [Fact]
    public void XmlWriter_BuildsExpectedStructure()
    {
        var xml = DataTableXmlWriter.Build([AllTypesSpec()]);

        var root = XDocument.Parse(xml).Root!;
        Assert.Equal("DataTables", root.Name.LocalName);
        Assert.Equal("1.0.0", root.Attribute("Version")?.Value);

        var table = Assert.Single(root.Elements("DataTable"));
        Assert.Equal("Rec&Test", table.Element("Name")!.Value);
        Assert.Equal("2", table.Element("NumOfRows")!.Value);
        Assert.Equal("1", table.Element("PartOfProject")!.Value);
        Assert.Equal("0", table.Element("ReadOnly")!.Value);
        Assert.Equal("0", table.Element("CreateOperands")!.Value);

        var columns = table.Element("Columns")!.Elements("Column").ToList();
        Assert.Equal(10, columns.Count);
        Assert.Equal(
            new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "2" },
            columns.Select(c => c.Element("DataType")!.Value).ToArray());
        Assert.Equal("8", columns[7].Element("Size")!.Value);
        Assert.Equal("3", columns[9].Element("Size")!.Value);

        var rows = table.Element("Rows")!.Elements("Row").ToList();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Equal(10, row.Elements("Cell").Count()));
        Assert.Equal("200", rows[0].Elements("Cell").First().Value);
        Assert.Equal("0", rows[1].Elements("Cell").First().Value);
        Assert.Equal(string.Empty, rows[1].Elements("Cell").ElementAt(7).Value);
    }

    [Fact]
    public void XmlWriter_CellsDataRoundtripsEveryFieldType()
    {
        var bytes = DecodeCells(DataTableXmlWriter.Build([AllTypesSpec()]));

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Wiersz = 1+2+2+4+4+4+2+8+4+3*2 = 37 B; dwa wiersze pokrywają całą zadeklarowaną macierz.
        Assert.Equal(74, bytes.Length);
        Assert.Equal(200, bytes[0]);
        Assert.Equal(-1234, BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(1)));
        Assert.Equal(65535, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(3)));
        Assert.Equal(-100000, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(5)));
        Assert.Equal(4000000000u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(9)));
        Assert.Equal(1.5f, BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(13)));
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(17)));
        Assert.Equal("Zażółć", Encoding.GetEncoding(1250).GetString(bytes, 19, 8).TrimEnd());
        Assert.Equal(123456u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(27)));
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(31)));
        Assert.Equal(2, BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(33)));
        Assert.Equal(3, BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(35)));
    }

    [Fact]
    public void XmlWriter_FillsMissingRowsWithZerosAndSpaces()
    {
        var bytes = DecodeCells(DataTableXmlWriter.Build([AllTypesSpec()]));

        var second = bytes.AsSpan(37, 37).ToArray();

        Assert.All(second.Take(19), b => Assert.Equal(0, b));
        Assert.All(second.Skip(19).Take(8), b => Assert.Equal((byte)' ', b));
        Assert.All(second.Skip(27), b => Assert.Equal(0, b));
    }

    [Fact]
    public void XmlWriter_RejectsEmptyTableList()
    {
        Assert.Throws<InvalidDataException>(() => DataTableXmlWriter.Build([]));
    }

    [Fact]
    public void XmlWriter_SavesFileWithoutBomAndVerifierAcceptsIt()
    {
        var directory = Path.Combine(Path.GetTempPath(), "vlgen-tests-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "tables.xml");
        try
        {
            DataTableXmlWriter.Save(path, [AllTypesSpec()]);

            var raw = File.ReadAllBytes(path);
            Assert.Equal((byte)'<', raw[0]);
            Assert.True(DataTableVerifier.VerifyFile(path).IsValid);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void Verifier_AcceptsGeneratedXml()
    {
        var report = DataTableVerifier.VerifyXml(DataTableXmlWriter.Build([AllTypesSpec()]));

        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Issues));
        Assert.True(report.Has("DT000"));
        Assert.Equal(0, report.WarningCount);
    }

    [Fact]
    public void Verifier_AcceptsExampleFileOutput()
    {
        var tables = DataTableDefinition.Load(ExampleFiles.Path("datatable.json")).Resolve();

        var report = DataTableVerifier.VerifyXml(DataTableXmlWriter.Build(tables));

        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Issues));
    }

    [Fact]
    public void Verifier_FlagsCorruptedBase64()
    {
        var xml = ReplaceCells(DataTableXmlWriter.Build([AllTypesSpec()]), "!!to-nie-jest-base64!!");

        var report = DataTableVerifier.VerifyXml(xml);

        Assert.False(report.IsValid);
        Assert.True(report.Has("DT017"));
    }

    [Fact]
    public void Verifier_FlagsWrongCellsDataLengthAndEmptyCells()
    {
        var generated = DataTableXmlWriter.Build([AllTypesSpec()]);

        var shortReport = DataTableVerifier.VerifyXml(ReplaceCells(generated, Convert.ToBase64String(new byte[10])));
        var emptyReport = DataTableVerifier.VerifyXml(ReplaceCells(generated, string.Empty));

        Assert.True(shortReport.Has("DT018"));
        Assert.True(emptyReport.Has("DT016"));
    }

    [Fact]
    public void Verifier_FlagsStructuralProblems()
    {
        Assert.True(DataTableVerifier.VerifyXml("to nie jest xml").Has("DT002"));
        Assert.True(DataTableVerifier.VerifyXml("<Inne/>").Has("DT003"));
        Assert.True(DataTableVerifier.VerifyXml("<DataTables/>").Has("DT004"));

        var badType = XDocument.Parse(DataTableXmlWriter.Build([AllTypesSpec()]));
        badType.Descendants("DataType").First().Value = "42";
        Assert.True(DataTableVerifier.VerifyXml(badType.ToString()).Has("DT015"));

        var noRows = XDocument.Parse(DataTableXmlWriter.Build([AllTypesSpec()]));
        noRows.Descendants("NumOfRows").First().Value = "0";
        Assert.True(DataTableVerifier.VerifyXml(noRows.ToString()).Has("DT012"));
    }

    [Fact]
    public void Verifier_RejectsDtdDeclarations()
    {
        const string xml = """
            <?xml version="1.0"?>
            <!DOCTYPE DataTables [<!ENTITY x "y">]>
            <DataTables />
            """;

        Assert.True(DataTableVerifier.VerifyXml(xml).Has("DT002"));
    }

    [Fact]
    public void Verifier_ReportsMissingFile()
    {
        var path = Path.Combine(Path.GetTempPath(), "vlgen-nieistniejacy-" + Guid.NewGuid().ToString("N") + ".xml");

        Assert.True(DataTableVerifier.VerifyFile(path).Has("DT001"));
    }

    [Fact]
    public void Csv_ReadsExplicitTypesAndValues()
    {
        const string csv = "Name:string:10;Level:integer;Time:long\r\nPompa;12;3600\r\nZawor;-5;7200\r\n";

        var spec = DataTableCsvImporter.Parse(csv, " Receptury ", 0, partOfProject: true, readOnly: false);

        Assert.Equal("Receptury", spec.Name);
        Assert.Equal(2, spec.NumOfRows);
        Assert.Equal(
            new[]
            {
                new DataTableColumnSpec("Name", DataTableType.String, 10),
                new DataTableColumnSpec("Level", DataTableType.Integer, 1),
                new DataTableColumnSpec("Time", DataTableType.Long, 1),
            },
            spec.Columns.ToArray());
        Assert.Equal("-5", spec.Rows[1][1]);

        var cells = spec.BuildCellsData();
        Assert.Equal(2 * 16, cells.Length);
        Assert.Equal(12, BinaryPrimitives.ReadInt16LittleEndian(cells.AsSpan(10)));
        Assert.Equal(7200, BinaryPrimitives.ReadInt32LittleEndian(cells.AsSpan(16 + 12)));
    }

    [Fact]
    public void Csv_InfersTypesFromHeaderKeywords()
    {
        var spec = DataTableCsvImporter.Parse("Name,Flag,Time,Level\r\nA,1,100,7\r\n", "T", 5, partOfProject: false, readOnly: true);

        Assert.Equal(
            new[] { DataTableType.String, DataTableType.Boolean, DataTableType.Long, DataTableType.Integer },
            spec.Columns.Select(c => c.Type).ToArray());
        Assert.Equal(DataTableCsvImporter.DefaultStringSize, spec.Columns[0].Size);
        Assert.Equal(5, spec.NumOfRows);
        Assert.True(spec.ReadOnly);
    }

    [Fact]
    public void Csv_HandlesQuotedDelimitersAndDoubledQuotes()
    {
        var withSemicolon = DataTableCsvImporter.Parse("Name:string:20;Level:integer\r\n\"Pompa, 1\";5\r\n", "T", 1, false, false);
        var withComma = DataTableCsvImporter.Parse("Name:string:20,Level:integer\r\n\"Say \"\"hi\"\"\",1\r\n", "T", 1, false, false);

        Assert.Equal("Pompa, 1", withSemicolon.Rows[0][0]);
        Assert.Equal("Say \"hi\"", withComma.Rows[0][0]);
    }

    [Theory]
    [InlineData("", "is empty")]
    [InlineData("A:foo\r\n1", "invalid type 'foo'")]
    [InlineData("A:string:x\r\nabc", "invalid size 'x'")]
    [InlineData("Level:integer\r\n99999", "is outside the range")]
    [InlineData("Name:string:3\r\nabcd", "the text has 4 characters")]
    [InlineData("A:integer,B:integer\r\n1,2,3", "cells for 2 columns")]
    [InlineData("A:integer\r\nabc", "is not an integer")]
    [InlineData("Name:string:10\r\nПривет", "outside the Windows-1250 code page")]
    public void Csv_ReportsErrors(string csv, string expectedFragment)
    {
        var ex = Assert.Throws<DefinitionException>(() => DataTableCsvImporter.Parse(csv, "T", 1, false, false));

        Assert.Contains(expectedFragment, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Csv_OutputPassesXmlVerifier()
    {
        const string csv = "Name:string:10;Level:integer;Active:boolean\r\nPompa;12;1\r\nZawor;-5;0\r\n";

        var spec = DataTableCsvImporter.Parse(csv, "Z_CSV", 4, partOfProject: true, readOnly: false);
        var report = DataTableVerifier.VerifyXml(DataTableXmlWriter.Build([spec]));

        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Issues));
        Assert.Equal(4, spec.NumOfRows);
    }
}
