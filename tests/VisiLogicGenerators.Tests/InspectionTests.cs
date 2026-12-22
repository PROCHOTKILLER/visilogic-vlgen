using System.IO.Compression;
using System.Text.Json.Nodes;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Tests;

/// <summary>Tests of the inspect command without Jet: container detection, database extraction, snapshot aggregation and JSON.</summary>
public sealed class InspectionTests
{
    private static readonly byte[] ZipHeader = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] JetHeader = [0x00, 0x01, 0x00, 0x00];
    private static readonly byte[] UnknownHeader = [0x01, 0x02, 0x03, 0x04];
    private static readonly byte[] ShortHeader = [0x50, 0x4B];
    private static readonly byte[] FakeDatabase = [0x00, 0x01, 0x00, 0x00, 0x09, 0x08, 0x07];

    private static readonly string[] ProjectEntries = ["readme.txt", "Other.udb", "current_oplc.UDB", "Current_OPLC.udb"];
    private static readonly string[] DisplayEntries = ["Current_OPLC.udb", "HMIBufferColorPages.udb"];
    private static readonly string[] FallbackEntries = ["readme.txt", "Data.udb"];
    private static readonly string[] PathEntries = ["Data/Current_OPLC.udb", "Data\\Other.udb", "folder/"];
    private static readonly string[] NoDatabaseEntries = ["readme.txt"];
    private static readonly int[] SequenceAddresses = [0, 1, 2, 3, 7, 10, 11, 12];
    private static readonly int[] MessyAddresses = [12, 0, 7, 1, 1, 3, 2, 11, 10, 7];
    private static readonly int[] SingleAddresses = [5];

    private static readonly string[] ExpectedOperandTypes = ["MB", "MI", "I"];
    private static readonly string[] ExpectedHardwareOrder = ["Panel", "V350-35-R34", "EX-B", "EX-A"];
    private static readonly string[] ExpectedTableOrder = ["A", "a", "b"];

    private static readonly ExtractedDatabase RawSource = new("x.udb", VisiLogicFileKind.Database, null);

    // --- Detect ---

    [Theory]
    [InlineData("a.vlp", VisiLogicFileKind.Project)]
    [InlineData("a.vld", VisiLogicFileKind.Displays)]
    [InlineData("A.VLD", VisiLogicFileKind.Displays)]
    public void Detect_ZipHeader_ReturnsKindByExtension(string path, VisiLogicFileKind expected) =>
        Assert.Equal(expected, VisiLogicContainer.Detect(path, ZipHeader));

    [Theory]
    [InlineData("a.vlx", VisiLogicFileKind.Subroutine)]
    [InlineData("a.udb", VisiLogicFileKind.Database)]
    [InlineData("a.mdb", VisiLogicFileKind.Database)]
    public void Detect_JetHeader_ReturnsKindByExtension(string path, VisiLogicFileKind expected) =>
        Assert.Equal(expected, VisiLogicContainer.Detect(path, JetHeader));

    [Fact]
    public void Detect_UnknownHeader_ThrowsInvalidData() =>
        Assert.Throws<InvalidDataException>(() => VisiLogicContainer.Detect("a.vlp", UnknownHeader));

    [Fact]
    public void Detect_TooShortHeader_ThrowsInvalidData() =>
        Assert.Throws<InvalidDataException>(() => VisiLogicContainer.Detect("a.vlp", ShortHeader));

    // --- SelectEntryName ---

    [Fact]
    public void SelectEntryName_Project_PrefersCurrentOplc() =>
        Assert.Equal("Current_OPLC.udb", VisiLogicContainer.SelectEntryName(ProjectEntries, VisiLogicFileKind.Project));

    [Fact]
    public void SelectEntryName_Displays_PrefersHmiBuffer() =>
        Assert.Equal("HMIBufferColorPages.udb", VisiLogicContainer.SelectEntryName(DisplayEntries, VisiLogicFileKind.Displays));

    [Fact]
    public void SelectEntryName_NoPreferred_FallsBackToFirstUdb() =>
        Assert.Equal("Data.udb", VisiLogicContainer.SelectEntryName(FallbackEntries, VisiLogicFileKind.Project));

    [Fact]
    public void SelectEntryName_EntriesWithPath_AreIgnored() =>
        Assert.Null(VisiLogicContainer.SelectEntryName(PathEntries, VisiLogicFileKind.Project));

    [Fact]
    public void SelectEntryName_NoDatabase_ReturnsNull() =>
        Assert.Null(VisiLogicContainer.SelectEntryName(NoDatabaseEntries, VisiLogicFileKind.Project));

    // --- Extract ---

    [Fact]
    public void Extract_ZipProject_CopiesDatabaseAndLeavesSourceUntouched()
    {
        var dir = NewTempDirectory();
        try
        {
            var zipPath = Path.Combine(dir, "projekt.vlp");
            CreateZip(zipPath, "Current_OPLC.udb", FakeDatabase);
            var before = File.ReadAllBytes(zipPath);
            var work = Path.Combine(dir, "work");

            var result = VisiLogicContainer.Extract(zipPath, work);

            Assert.Equal(VisiLogicFileKind.Project, result.Kind);
            Assert.Equal("Current_OPLC.udb", result.EntryName);
            Assert.Equal(Path.Combine(work, VisiLogicContainer.WorkDatabaseName), result.DatabasePath);
            Assert.Equal(FakeDatabase, File.ReadAllBytes(result.DatabasePath));
            Assert.Equal(before, File.ReadAllBytes(zipPath));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Extract_ZipWithoutDatabase_ThrowsInvalidData()
    {
        var dir = NewTempDirectory();
        try
        {
            var zipPath = Path.Combine(dir, "pusty.vlp");
            CreateZip(zipPath, "readme.txt", FakeDatabase);

            Assert.Throws<InvalidDataException>(() => VisiLogicContainer.Extract(zipPath, Path.Combine(dir, "work")));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Extract_RawJetFile_CopiesBytes()
    {
        var dir = NewTempDirectory();
        try
        {
            var path = Path.Combine(dir, "podprogram.vlx");
            File.WriteAllBytes(path, FakeDatabase);
            var work = Path.Combine(dir, "work");

            var result = VisiLogicContainer.Extract(path, work);

            Assert.Equal(VisiLogicFileKind.Subroutine, result.Kind);
            Assert.Null(result.EntryName);
            Assert.Equal(FakeDatabase, File.ReadAllBytes(result.DatabasePath));
            Assert.Equal(FakeDatabase, File.ReadAllBytes(path));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Extract_UnknownFile_ThrowsInvalidData()
    {
        var dir = NewTempDirectory();
        try
        {
            var path = Path.Combine(dir, "zly.vlp");
            File.WriteAllBytes(path, UnknownHeader);

            Assert.Throws<InvalidDataException>(() => VisiLogicContainer.Extract(path, Path.Combine(dir, "work")));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    // --- FormatRanges ---

    [Fact]
    public void FormatRanges_Empty_ReturnsEmptyString() =>
        Assert.Equal(string.Empty, InspectionBuilder.FormatRanges([]));

    [Fact]
    public void FormatRanges_Sequence_ReturnsCompactForm() =>
        Assert.Equal("0-3,7,10-12", InspectionBuilder.FormatRanges(SequenceAddresses));

    [Fact]
    public void FormatRanges_UnsortedWithDuplicates_ReturnsCompactForm() =>
        Assert.Equal("0-3,7,10-12", InspectionBuilder.FormatRanges(MessyAddresses));

    [Fact]
    public void FormatRanges_SingleAddress_ReturnsNumber() =>
        Assert.Equal("5", InspectionBuilder.FormatRanges(SingleAddresses));

    // --- InspectSections ---

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("all")]
    [InlineData("ALL")]
    public void Parse_AllOrEmpty_ReturnsAll(string? value) =>
        Assert.Equal(InspectSections.All, InspectSectionsParser.Parse(value));

    [Fact]
    public void Parse_ListWithMixedCase_ReturnsFlags() =>
        Assert.Equal(
            InspectSections.Hardware | InspectSections.Operands,
            InspectSectionsParser.Parse(" Hardware , OPERANDS "));

    [Fact]
    public void Parse_UnknownName_ThrowsArgumentExceptionWithAllowedList()
    {
        var ex = Assert.Throws<ArgumentException>(() => InspectSectionsParser.Parse("hardware,foo"));
        Assert.Contains("foo", ex.Message, StringComparison.Ordinal);
        Assert.Contains("subroutines", ex.Message, StringComparison.Ordinal);
    }

    // --- Build ---

    [Fact]
    public void Build_Operands_AggregatesFourSourcesAndCleansDescription()
    {
        var snapshot = new InspectionSnapshot
        {
            Operands =
            [
                new OperandRow(1, 5, "Pompa\0smieci", null, false),
                new OperandRow(3, 10, "   ", null, false),
                new OperandRow(37, 1, "stala", "5", true),
                new OperandRow(3, 11, "Limit", "250", true),
                new OperandRow(3, 12, "Bez power-up", "9", false),
            ],
            ElementOperands = [new ElementOperandRow(1, 1, 5), new ElementOperandRow(2, 1, 5), new ElementOperandRow(3, 3, 10)],
            HmiOperands = [new HmiOperandRow(1, 1, 5, 2)],
            HwOperands = [new HwOperandRow(9, 0), new HwOperandRow(9, 1), new HwOperandRow(1, 5)],
        };

        var result = InspectionBuilder.Build("p.vlp", RawSource, snapshot, InspectSections.Operands);

        var operands = Assert.IsAssignableFrom<IReadOnlyList<OperandTypeInfo>>(result.Report.Operands);
        Assert.Equal(ExpectedOperandTypes, operands.Select(o => o.Type).ToArray());

        var mb = operands[0].Items[0];
        Assert.Equal(5, mb.Address);
        Assert.Equal("Pompa", mb.Description);
        Assert.Equal(2, mb.LadderRefs);
        Assert.Equal(1, mb.HmiRefs);
        Assert.True(mb.HardwareIo);

        var mi = operands[1];
        Assert.Equal(3, mi.Count);
        Assert.Equal("10-12", mi.Ranges);
        Assert.Null(mi.Items[0].Description);
        Assert.Equal(1, mi.Items[0].LadderRefs);
        Assert.Equal("250", mi.Items[1].PowerUp);
        Assert.Null(mi.Items[2].PowerUp);

        var inputs = operands[2];
        Assert.Equal("0-1", inputs.Ranges);
        Assert.All(inputs.Items, i => Assert.True(i.HardwareIo));
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Build_UnknownOperandCode_ReportsSingleIns003()
    {
        var snapshot = new InspectionSnapshot
        {
            ElementOperands =
            [
                new ElementOperandRow(1, 99, 1),
                new ElementOperandRow(2, 98, 2),
                new ElementOperandRow(3, 99, 3),
                new ElementOperandRow(4, 31, 1),
                new ElementOperandRow(5, 30, 1),
                new ElementOperandRow(6, 37, 1),
            ],
        };

        var result = InspectionBuilder.Build("p.vlp", RawSource, snapshot, InspectSections.Operands);

        var issue = Assert.Single(result.Issues);
        Assert.Equal(InspectionIssueCodes.UnknownOperandTypes, issue.Code);
        Assert.Equal(ToolIssueSeverity.Warning, issue.Severity);
        Assert.Contains("98, 99", issue.Message, StringComparison.Ordinal);
        Assert.Empty(result.Report.Operands!);
    }

    [Fact]
    public void Build_Subroutines_CountsRungsElementsAndReportsOrphans()
    {
        var snapshot = new InspectionSnapshot
        {
            Functions = [new FunctionRow(1, "Main"), new FunctionRow(2, "Pusty")],
            Strips = [new StripRow(10, 1, false), new StripRow(11, 1, true), new StripRow(12, 7, false)],
            Elements = [new ElementRow(100, 10), new ElementRow(101, 10), new ElementRow(102, 11), new ElementRow(103, 55)],
        };

        var result = InspectionBuilder.Build("p.vlp", RawSource, snapshot, InspectSections.Subroutines);

        var subroutines = result.Report.Subroutines!;
        Assert.Equal(new SubroutineInfo(1, "Main", 2, 3, true), subroutines[0]);
        Assert.Equal(new SubroutineInfo(2, "Pusty", 0, 0, false), subroutines[1]);
        Assert.Equal(2, result.Issues.Count(i => i.Code == InspectionIssueCodes.Orphans));
    }

    [Fact]
    public void Build_Hardware_TakesPlcModelFromGeneralType2AndSortsElements()
    {
        var snapshot = new InspectionSnapshot
        {
            HwElements =
            [
                new HwElementRow(3, "EX-A", 1, 2),
                new HwElementRow(1, "Panel", 0, 0),
                new HwElementRow(2, "V350-35-R34", 0, -1),
                new HwElementRow(3, "EX-B", 1, 1),
            ],
            HwOperands = [new HwOperandRow(9, 0), new HwOperandRow(10, 0)],
        };

        var result = InspectionBuilder.Build("p.vlp", RawSource, snapshot, InspectSections.Hardware);

        var hardware = result.Report.Hardware!;
        Assert.Equal("V350-35-R34", hardware.PlcModel);
        Assert.Equal(2, hardware.IoAssignments);
        Assert.Equal(ExpectedHardwareOrder, hardware.Elements.Select(e => e.Model).ToArray());
    }

    [Fact]
    public void Build_HardwareWithoutCpu_FallsBackToPanelModel()
    {
        var snapshot = new InspectionSnapshot { HwElements = [new HwElementRow(1, "Panel-X", 0, 0)] };

        var result = InspectionBuilder.Build("p.vlp", RawSource, snapshot, InspectSections.Hardware);

        Assert.Equal("Panel-X", result.Report.Hardware!.PlcModel);
    }

    [Fact]
    public void Build_NoHwElements_HardwareIsNull()
    {
        var result = InspectionBuilder.Build("p.vlx", RawSource, new InspectionSnapshot(), InspectSections.All);

        Assert.Null(result.Report.Hardware);
    }

    [Fact]
    public void Build_MissingTablesAndReadErrors_BecomeIssues()
    {
        var snapshot = new InspectionSnapshot
        {
            MissingTables = ["HW_Elements"],
            ReadErrors = ["Tabela Trends: blad"],
        };

        var result = InspectionBuilder.Build("p.vlx", RawSource, snapshot, InspectSections.All);

        var info = Assert.Single(result.Issues, i => i.Code == InspectionIssueCodes.MissingTable);
        Assert.Equal(ToolIssueSeverity.Info, info.Severity);
        Assert.Contains("HW_Elements", info.Message, StringComparison.Ordinal);
        var warning = Assert.Single(result.Issues, i => i.Code == InspectionIssueCodes.ReadError);
        Assert.Equal(ToolIssueSeverity.Warning, warning.Severity);
    }

    [Fact]
    public void Build_SectionFilter_LeavesOtherSectionsNull()
    {
        var snapshot = new InspectionSnapshot { HwElements = [new HwElementRow(2, "CPU", 0, -1)] };

        var result = InspectionBuilder.Build("p.vlp", RawSource, snapshot, InspectSections.Hardware);

        Assert.NotNull(result.Report.Hardware);
        Assert.Null(result.Report.Subroutines);
        Assert.Null(result.Report.Operands);
        Assert.Null(result.Report.Displays);
        Assert.Null(result.Report.Trends);
        Assert.Null(result.Report.Tables);
    }

    [Fact]
    public void Build_Trends_CountsCurvesInTrendRange()
    {
        var snapshot = new InspectionSnapshot
        {
            Trends = [new TrendRow(1, "T1", 300, 100), new TrendRow(2, "T2\0", 300, 2880)],
            Curves = [new CurveRow(1), new CurveRow(8), new CurveRow(9), new CurveRow(10), new CurveRow(16), new CurveRow(17)],
        };

        var result = InspectionBuilder.Build("p.vlp", RawSource, snapshot, InspectSections.Trends);

        var trends = result.Report.Trends!;
        Assert.Equal(2, trends[0].Curves);
        Assert.Equal(3, trends[1].Curves);
        Assert.Equal("T2", trends[1].Name);
    }

    [Fact]
    public void Build_DisplaysAndTables_CountElementsJumpsAndSortTables()
    {
        var snapshot = new InspectionSnapshot
        {
            Pages = [new PageRow(1, "Start"), new PageRow(2, null)],
            HmiElements = [new HmiElementRow(1, 1), new HmiElementRow(2, 1), new HmiElementRow(3, 2)],
            HmiJumps = [new HmiJumpRow(1)],
            Tables = [new DatabaseTableInfo("b", 2), new DatabaseTableInfo("A", 1), new DatabaseTableInfo("a", 3)],
        };

        var result = InspectionBuilder.Build(
            "p.vld",
            RawSource,
            snapshot,
            InspectSections.Displays | InspectSections.Tables);

        Assert.Equal(new DisplayInfo(1, "Start", 2, 1), result.Report.Displays![0]);
        Assert.Equal(new DisplayInfo(2, null, 1, 0), result.Report.Displays[1]);
        Assert.Equal(ExpectedTableOrder, result.Report.Tables!.Select(t => t.Name).ToArray());
    }

    // --- JSON ---

    [Fact]
    public void ToJson_OmitsNullFieldsAndUsesCamelCase()
    {
        var snapshot = new InspectionSnapshot
        {
            HwElements = [new HwElementRow(2, "V350-35-R34", 0, -1)],
            Functions = [new FunctionRow(1, "Main")],
            Strips = [new StripRow(10, 1, true)],
            Operands = [new OperandRow(1, 5, null, null, false)],
        };

        var result = InspectionBuilder.Build(
            "p.vlp",
            RawSource,
            snapshot,
            InspectSections.Hardware | InspectSections.Subroutines | InspectSections.Operands);
        var json = Assert.IsType<JsonObject>(InspectionJson.ToJson(result.Report));

        Assert.False(json.ContainsKey("displays"));
        Assert.False(json.ContainsKey("trends"));
        Assert.False(json.ContainsKey("tables"));
        Assert.False(json.ContainsKey("databaseEntry"));
        Assert.Equal("udb", (string?)json["kind"]);

        var hardware = Assert.IsType<JsonObject>(json["hardware"]);
        Assert.Equal("V350-35-R34", (string?)hardware["plcModel"]);
        Assert.True(hardware.ContainsKey("ioAssignments"));

        var subroutine = Assert.IsType<JsonObject>(Assert.IsType<JsonArray>(json["subroutines"])[0]);
        Assert.True((bool?)subroutine["hasReturnStrip"]);

        var operandType = Assert.IsType<JsonObject>(Assert.IsType<JsonArray>(json["operands"])[0]);
        var item = Assert.IsType<JsonObject>(Assert.IsType<JsonArray>(operandType["items"])[0]);
        Assert.False(item.ContainsKey("description"));
        Assert.False(item.ContainsKey("powerUp"));
        Assert.True(item.ContainsKey("ladderRefs"));
    }

    // --- Ladder ---

    [Fact]
    public void Parse_Ladder_IsSeparateFromAll()
    {
        Assert.Equal(InspectSections.Ladder, InspectSectionsParser.Parse("ladder"));
        Assert.False(InspectSections.All.HasFlag(InspectSections.Ladder));
    }

    private static InspectionSnapshot LadderSnapshot() => new()
    {
        LadderFunctions = [new LadderFunctionRow(3, "Sterowanie", 3), new LadderFunctionRow(4, "Pomocnicza", 3)],
        LadderStrips =
        [
            new LadderStripRow(11, 3, 2, true, null, null, 14),
            new LadderStripRow(10, 3, 1, false, "Zalaczenie\0", "L1", 14),
            new LadderStripRow(20, 4, 1, true, null, null, 14),
        ],
        LadderElements =
        [
            new LadderElementRow(102, 10, 204, 74, 4, 0, 0, 0),
            new LadderElementRow(101, 10, 100, 6, 4, 68, 0, 3),
            new LadderElementRow(100, 10, 200, 0, 4, 0, 0, 0),
            new LadderElementRow(103, 10, 1400, 0, 11, 0, 0, 0),
        ],
        LadderBindings =
        [
            new LadderBindingRow(100, 1, 20, 1, 0),
            new LadderBindingRow(102, 1, 22, 0, 1),
            new LadderBindingRow(103, 37, 5, 2, 0),
            new LadderBindingRow(103, 31, 4, 1, 0),
        ],
        Operands = [new OperandRow(37, 5, null, "100\0", true)],
    };

    [Fact]
    public void Build_Ladder_ListsRungsElementsAndOperandsInOrder()
    {
        var result = InspectionBuilder.Build("p.vlp", RawSource, LadderSnapshot(), InspectSections.Ladder, "sterowanie");

        var sub = Assert.Single(result.Report.Ladder!);
        Assert.Equal("Sterowanie", sub.Name);
        Assert.Equal(2, sub.Rungs.Count);

        var first = sub.Rungs[0];
        Assert.Equal(1, first.Number);
        Assert.Equal("Zalaczenie", first.Comment);
        Assert.Equal("L1", first.Label);
        Assert.False(first.IsReturn);
        Assert.True(sub.Rungs[1].IsReturn);

        Assert.Equal(4, first.Elements.Count);
        Assert.Equal("contact-no", first.Elements[0].Type);
        Assert.Equal(0, first.Elements[0].X);
        Assert.Null(first.Elements[0].Dx);
        Assert.Equal(new LadderOperandInfo("in1", "MB 20"), Assert.Single(first.Elements[0].Operands));
        Assert.Equal("wire-h", first.Elements[1].Type);
        Assert.Equal(68, first.Elements[1].Dx);
        Assert.Equal(3, first.Elements[1].Flow);
        Assert.Equal("coil-direct", first.Elements[2].Type);
        Assert.Equal("out1", first.Elements[2].Operands[0].Pin);
        Assert.Equal("fb-1400", first.Elements[3].Type);
    }

    [Fact]
    public void Build_Ladder_FormatsConstantsAndCalls()
    {
        var snapshot = LadderSnapshot();
        var result = InspectionBuilder.Build("p.vlp", RawSource, snapshot, InspectSections.Ladder, "Sterowanie");

        var block = result.Report.Ladder![0].Rungs[0].Elements.Single(e => e.Type == "fb-1400");
        Assert.Contains(block.Operands, o => o.Pin == "in2" && o.Operand == "#100");
        Assert.Contains(block.Operands, o => o.Pin == "in1" && o.Operand == "call:Pomocnicza");
    }

    [Fact]
    public void Build_Ladder_UnknownSubroutine_ReportsWarning()
    {
        var result = InspectionBuilder.Build("p.vlp", RawSource, LadderSnapshot(), InspectSections.Ladder, "Brak");

        Assert.Empty(result.Report.Ladder!);
        Assert.Contains(result.Issues, i => i.Code == InspectionIssueCodes.ReadError);
    }

    [Fact]
    public void Build_WithoutLadderSection_LeavesLadderNull()
    {
        var result = InspectionBuilder.Build("p.vlp", RawSource, LadderSnapshot(), InspectSections.All);

        Assert.Null(result.Report.Ladder);
    }

    // --- Helpers ---

    private static string NewTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"vlgen_inspect_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static void CreateZip(string path, string entryName, byte[] content)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        var entry = archive.CreateEntry(entryName);
        using var entryStream = entry.Open();
        entryStream.Write(content, 0, content.Length);
    }
}
