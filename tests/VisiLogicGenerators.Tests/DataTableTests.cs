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
        // [INTENT AND RATIONALE]
        // Decoding Windows-1250 text in tests requires a registered code page provider.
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

    // [INTENT AND RATIONALE]
    // Only the columns the VisiLogic XML import supports (no UInt16, Float or Timer, no arrays).
    private static DataTableSpec XmlSpec() => new(
        "Rec&Test",
        2,
        PartOfProject: true,
        ReadOnly: false,
        [
            new("Bajt", DataTableType.Byte, 1),
            new("Calkowita", DataTableType.Integer, 1),
            new("Dluga", DataTableType.Long, 1),
            new("Bez znaku 32", DataTableType.UInt32, 1),
            new("Logiczna", DataTableType.Boolean, 1),
            new("Tekst", DataTableType.String, 8),
        ],
        []);

    private static string SingleColumnJson(string type, int size, string cell) =>
        SingleColumnTemplate
            .Replace("__TYPE__", type, StringComparison.Ordinal)
            .Replace("__SIZE__", size.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("__CELL__", cell, StringComparison.Ordinal);

    private static string MutateFirst(string xml, string element, string value)
    {
        var document = XDocument.Parse(xml);
        document.Descendants(element).First().Value = value;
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
        Assert.Equal(16 + 2 + 4 + 1, table.RowByteSize);

        var cells = table.BuildCellsData();
        Assert.Equal(4 * table.RowByteSize, cells.Length);
        Assert.Equal("Pompa 1", Encoding.GetEncoding(1250).GetString(cells, 0, 16).TrimEnd('\0'));
        Assert.Equal(10, BinaryPrimitives.ReadInt16LittleEndian(cells.AsSpan(16)));
        Assert.Equal(3600, BinaryPrimitives.ReadInt32LittleEndian(cells.AsSpan(18)));
        Assert.Equal(1, cells[22]);
        Assert.Equal(0, cells[table.RowByteSize + 22]);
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

    [Fact]
    public void Resolve_DefaultsFormatToOneAndRejectsOutOfRangeFormat()
    {
        var column = Assert.Single(Assert.Single(DataTableDefinition.Parse(SingleColumnJson("Integer", 1, "1")).Resolve()).Columns);
        Assert.Equal(1, column.Format);

        const string json = """{"tables":[{"name":"T","rows":1,"columns":[{"name":"A","type":"Integer","format":70000}],"data":[]}]}""";
        var ex = Assert.Throws<DefinitionException>(() => DataTableDefinition.Parse(json).Resolve());

        Assert.Contains("outside the range 0..65535", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Byte", 1, "256", "is outside the range")]
    [InlineData("Byte", 1, "-1", "is outside the range")]
    [InlineData("Integer", 1, "40000", "is outside the range")]
    [InlineData("UInt16", 1, "-5", "is outside the range")]
    [InlineData("Long", 1, "3000000000", "is outside the range")]
    [InlineData("UInt32", 1, "4294967296", "is outside the range")]
    [InlineData("Timer", 1, "-1", "is outside the range")]
    [InlineData("Timer", 1, "36000000", "is outside the range")]
    [InlineData("Timer", 1, "\"100:00:00\"", "is not a Timer value")]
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
    [InlineData("Timer", 1, "35999999")]
    [InlineData("Timer", 1, "\"99:59:59.99\"")]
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
    [InlineData(DataTableType.Boolean, 1)]
    [InlineData(DataTableType.String, 1)]
    [InlineData(DataTableType.Timer, 12)]
    public void Types_ByteWidthMatchesVisiLogicLayout(DataTableType type, int width)
    {
        Assert.Equal(width, DataTableTypes.ByteWidth(type, 1));
    }

    [Theory]
    [InlineData(DataTableType.Boolean, 1)]
    [InlineData(DataTableType.Integer, 2)]
    [InlineData(DataTableType.Long, 3)]
    [InlineData(DataTableType.UInt32, 4)]
    [InlineData(DataTableType.Byte, 5)]
    [InlineData(DataTableType.String, 6)]
    [InlineData(DataTableType.Timer, 18)]
    [InlineData(DataTableType.Float, 19)]
    public void Types_FieldTypeRoundtrips(DataTableType type, int fieldType)
    {
        Assert.Equal(fieldType, DataTableTypes.FieldType(type));
        Assert.Equal(type, DataTableTypes.FromFieldType(fieldType));
    }

    [Fact]
    public void Types_UInt16HasNoFieldType()
    {
        Assert.Null(DataTableTypes.FieldType(DataTableType.UInt16));
        Assert.Null(DataTableTypes.FromFieldType(7));
    }

    [Fact]
    public void Encoder_CellsRoundtripEveryFieldType()
    {
        var bytes = AllTypesSpec().BuildCellsData();

        // [INTENT AND RATIONALE]
        // Row = 1+2+2+4+4+4+1+8+12+3*2 = 44 B; two rows cover the whole declared matrix.
        Assert.Equal(88, bytes.Length);
        Assert.Equal(200, bytes[0]);
        Assert.Equal(-1234, BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(1)));
        Assert.Equal(65535, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(3)));
        Assert.Equal(-100000, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(5)));
        Assert.Equal(4000000000u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(9)));
        Assert.Equal(new byte[] { 0xC0, 0x3F, 0x00, 0x00 }, bytes[13..17]);
        Assert.Equal(1, bytes[17]);
        Assert.Equal("Zażółć", Encoding.GetEncoding(1250).GetString(bytes, 18, 8).TrimEnd('\0'));
        Assert.Equal(123456u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(28)));
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(38)));
        Assert.Equal(2, BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(40)));
        Assert.Equal(3, BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(42)));

        // The second row has no data: everything is zero, including the text.
        Assert.All(bytes[44..], b => Assert.Equal(0, b));
    }

    [Theory]
    [InlineData(DataTableType.Float, "1.5", "C03F0000")]
    [InlineData(DataTableType.Timer, "5", "000005000000000000000000")]
    [InlineData(DataTableType.Timer, "00:00:00.05", "000005000000000000000000")]
    [InlineData(DataTableType.Long, "123123123", "B3B55607")]
    public void Encoder_MatchesReferenceVectors(DataTableType type, string text, string hex)
    {
        Assert.Equal(hex, Convert.ToHexString(DataTableEncoder.Encode(new("A", type, 1), text)));
    }

    [Fact]
    public void Encoder_PacksBooleanArraysIntoBits()
    {
        Assert.Equal(new byte[] { 0x05 }, DataTableEncoder.Encode(new("A", DataTableType.Boolean, 4), "1;0;1;0"));
    }

    [Fact]
    public void XmlWriter_BuildsExpectedStructure()
    {
        var xml = DataTableXmlWriter.Build([XmlSpec()]);

        var root = XDocument.Parse(xml).Root!;
        Assert.Equal("PLC_DB", root.Name.LocalName);

        var table = Assert.Single(root.Elements("Table"));
        Assert.Equal("1", table.Attribute("TABLE_ID")?.Value);
        Assert.Equal("6", table.Element("FieldsCount")!.Value);
        Assert.Equal("2", table.Element("RowsCount")!.Value);
        Assert.Equal("Rec&Test", table.Element("Description")!.Value);

        var columns = table.Elements("Column").ToList();
        Assert.Equal(new[] { "5", "2", "3", "4", "1", "6" }, columns.Select(c => c.Element("FieldType")!.Value).ToArray());
        Assert.Equal(new[] { "1", "2", "4", "4", "1", "8" }, columns.Select(c => c.Element("Size")!.Value).ToArray());
        Assert.Equal("Bajt", columns[0].Attribute("COL_ID")?.Value);
        Assert.All(columns, c => Assert.Equal("1", c.Element("ElementsCount")!.Value));
        Assert.All(columns, c => Assert.Equal(string.Empty, c.Element("ElementsDescriptions")!.Value));
        Assert.Equal("8", columns[5].Element("StringLength")!.Value);
        Assert.All(columns, c => Assert.Equal("True", c.Element("ReadOnly")!.Value));
        Assert.All(columns, c => Assert.Equal("True", c.Element("PartOfProject")!.Value));
    }

    [Fact]
    public void XmlWriter_RejectsTypesTheImportDoesNotAccept()
    {
        Assert.Throws<DefinitionException>(() => DataTableXmlWriter.Build([AllTypesSpec()]));
    }

    [Fact]
    public void XmlWriter_RejectsArrayColumns()
    {
        var spec = XmlSpec() with { Columns = [new("Values", DataTableType.Integer, 3)] };

        var ex = Assert.Throws<DefinitionException>(() => DataTableXmlWriter.Build([spec]));

        Assert.Contains("Rec&Test.Values", ex.Message, StringComparison.Ordinal);
        Assert.Contains("array column", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void XmlWriter_DetectsCellDataAndNonAsciiNames()
    {
        Assert.False(DataTableXmlWriter.HasCellData([XmlSpec()]));
        Assert.True(DataTableXmlWriter.HasCellData([AllTypesSpec()]));
        Assert.False(DataTableXmlWriter.HasNonAsciiNames([XmlSpec()]));
        Assert.True(DataTableXmlWriter.HasNonAsciiNames([XmlSpec() with { Name = "Zażółć" }]));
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
            DataTableXmlWriter.Save(path, [XmlSpec()]);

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
        var report = DataTableVerifier.VerifyXml(DataTableXmlWriter.Build([XmlSpec()]));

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
    public void Verifier_FlagsStructuralProblems()
    {
        Assert.True(DataTableVerifier.VerifyXml("to nie jest xml").Has("DT002"));
        Assert.True(DataTableVerifier.VerifyXml("<Inne/>").Has("DT003"));
        Assert.True(DataTableVerifier.VerifyXml("<DataTables/>").Has("DT003"));
        Assert.True(DataTableVerifier.VerifyXml("<PLC_DB/>").Has("DT004"));

        var xml = DataTableXmlWriter.Build([XmlSpec()]);
        Assert.True(DataTableVerifier.VerifyXml(MutateFirst(xml, "FieldType", "19")).Has("DT015"));
        Assert.True(DataTableVerifier.VerifyXml(MutateFirst(xml, "RowsCount", "0")).Has("DT012"));
        Assert.True(DataTableVerifier.VerifyXml(MutateFirst(xml, "FieldsCount", "2")).Has("DT013"));
        Assert.True(DataTableVerifier.VerifyXml(MutateFirst(MutateFirst(xml, "ElementsCount", "2"), "Size", "2")).Has("DT016"));
    }

    [Fact]
    public void Verifier_RejectsDtdDeclarations()
    {
        const string xml = """
            <?xml version="1.0"?>
            <!DOCTYPE PLC_DB [<!ENTITY x "y">]>
            <PLC_DB />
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
