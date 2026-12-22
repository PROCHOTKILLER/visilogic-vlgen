using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Tests;

/// <summary>Tests of the <c>HW Cfg\*.ini</c> file parser and the hardware catalog (<c>vlgen hardware</c>).</summary>
public sealed class HardwareCatalogTests : IDisposable
{
    // [INTENT AND RATIONALE]
    // The sample mirrors traits of vendor files: tab-indented sections, ; comments, a space after '=', Description with commas,
    // operands in the HSI section and an analog output (OperandsCount = 1 without an operand section).
    private static readonly string RichSample = string.Join(
        "\r\n",
        "[Details of Element]",
        "\tVesionNumber=7",
        "\tGeneralType=2",
        "\tElementModel= V350-35-RA22 ",
        "\tExpansionsPort=0",
        "\tDigitalOutputsPNPStatus= 8X5",
        "\tDescription=12 pnp/npn digital inputs,1 high-speed counter, 2 analog outputs",
        "\tMemoryLinkedIOsCount=3",
        "\tCompileIOType=&H75",
        "\tNeedsUnits=1",
        "\tPanelFamily=5",
        "\tCaption=V350-35-RA22",
        "\tValidImmediateInputs=000F",
        string.Empty,
        ";*********** HSI **************",
        "\t[Details of Memory Linked IO 1]",
        "\t;HSI counter",
        "\t\tIOGeneralIndex=1",
        "\t\tGeneralType=5",
        "\t\tIOIndexForType=0",
        "\t\tAvailableOptions=5,19,20,3,4",
        "\t\tOperandsCount=1",
        "\t\tDestOperand=0",
        string.Empty,
        "\t\t[Details of Operand 1 1]",
        "\t\t\tOperandType=3",
        "\t\t\tOperandEnableTypes=3,5,16",
        "\t\t\tOperandCaptionType=0",
        "\t[Details of Memory Linked IO 2]",
        "\t\tIOGeneralIndex=2",
        "\t\tGeneralType=3",
        "\t\tIOIndexForType=2",
        "\t\tAvailableOptions=12, 13,14",
        "\t\tOperandsCount=1",
        "\t\tDestOperand=-1",
        "\t[Details of Memory Linked IO 3]",
        "\t;AO",
        "\t\tIOGeneralIndex=3",
        "\t\tGeneralType=4",
        "\t\tIOIndexForType=0",
        "\t\tAvailableOptions=42,17",
        "\t\tOperandsCount=1",
        "\t\tDestOperand=-1");

    private readonly string _root = Path.Combine(Path.GetTempPath(), "vlgen-hw-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Parse_IndentedSectionsAndComments_ReadsAllFields()
    {
        var result = HardwareIniReader.Parse(RichSample, "V350-35-RA22.ini");

        Assert.Empty(result.Problems);
        var element = Assert.IsType<HardwareElement>(result.Element);
        Assert.Equal("V350-35-RA22.ini", element.SourceFile);
        Assert.Equal("V350-35-RA22", element.ElementModel);
        Assert.Equal(7, element.VersionNumber);
        Assert.Equal(2, element.GeneralType);
        Assert.Equal(HardwareElementKind.IoConfiguration, element.Kind);
        Assert.Equal("8X5", element.DigitalOutputsPnpStatus);
        Assert.Equal("12 pnp/npn digital inputs,1 high-speed counter, 2 analog outputs", element.Description);
        Assert.Equal("&H75", element.CompileIoType);
        Assert.True(element.NeedsUnits);
        Assert.False(element.NeedsFilter);
        Assert.Equal(5, element.PanelFamily);
        Assert.Equal("000F", element.ValidImmediateInputs);
        Assert.Equal(3, element.MemoryLinkedIosCount);
        Assert.Equal(3, element.MemoryLinkedIos.Count);

        var first = element.MemoryLinkedIos[0];
        Assert.Equal(HardwareIoKind.HighSpeedInput, first.Kind);
        Assert.Equal(5, first.GeneralType);
        Assert.Equal(new[] { 5, 19, 20, 3, 4 }, first.AvailableOptions);
        var slot = Assert.Single(first.Operands);
        Assert.Equal(1, slot.Index);
        Assert.Equal(3, slot.OperandType);
        Assert.Equal(new[] { 3, 5, 16 }, slot.EnableTypes);

        var second = element.MemoryLinkedIos[1];
        Assert.Equal(HardwareIoKind.AnalogInput, second.Kind);
        Assert.Equal(2, second.IoIndexForType);
        Assert.Equal(new[] { 12, 13, 14 }, second.AvailableOptions);
        Assert.Equal(-1, second.DestOperand);
    }

    [Fact]
    public void Parse_AnalogOutputWithoutOperandSections_IsNotAnError()
    {
        var result = HardwareIniReader.Parse(RichSample, "x.ini");

        var element = Assert.IsType<HardwareElement>(result.Element);
        var output = element.MemoryLinkedIos[2];
        Assert.Equal(HardwareIoKind.AnalogOutput, output.Kind);
        Assert.Equal(1, output.OperandsCount);
        Assert.Empty(output.Operands);
        Assert.Empty(result.Problems);
    }

    [Fact]
    public void Parse_KeysAndSectionNamesAreCaseInsensitive()
    {
        var text = string.Join("\n", "[details of element]", "generaltype=1", "ELEMENTMODEL=V-TEST", "panelfamily=4");

        var element = Assert.IsType<HardwareElement>(HardwareIniReader.Parse(text, "t.ini").Element);

        Assert.Equal("V-TEST", element.ElementModel);
        Assert.Equal(HardwareElementKind.Unit, element.Kind);
        Assert.Equal(4, element.PanelFamily);
    }

    [Fact]
    public void Parse_UnparsableNumber_ReportsProblemAndKeepsElement()
    {
        var text = string.Join(
            "\r\n",
            "[Details of Element]",
            "GeneralType=3",
            "ElementModel=IO-BAD",
            "ExpansionsPort=abc",
            "[Details of Memory Linked IO 1]",
            "GeneralType=3",
            "AvailableOptions=1,x,3");

        var result = HardwareIniReader.Parse(text, "IO-BAD.ini");

        var element = Assert.IsType<HardwareElement>(result.Element);
        Assert.Equal(0, element.ExpansionsPort);
        Assert.Equal(new[] { 1, 3 }, element.MemoryLinkedIos[0].AvailableOptions);
        Assert.Equal(2, result.Problems.Count);
        Assert.All(result.Problems, p =>
        {
            Assert.Equal(HardwareIssueCodes.FileUnreadable, p.Code);
            Assert.Equal(ToolIssueSeverity.Warning, p.Severity);
            Assert.Equal("IO-BAD.ini", p.File);
        });
    }

    [Fact]
    public void Parse_MissingElementModel_ReturnsNullElementWithProblem()
    {
        var result = HardwareIniReader.Parse("[Details of Element]\r\nGeneralType=1", "bez-modelu.ini");

        Assert.Null(result.Element);
        var problem = Assert.Single(result.Problems);
        Assert.Equal(HardwareIssueCodes.FileUnreadable, problem.Code);
    }

    [Fact]
    public void Parse_HeaderWithoutClosingBracket_IsAcceptedWithWarning()
    {
        var text = string.Join(
            "\r\n",
            "[Details of Element]",
            "GeneralType=2",
            "ElementModel=TR20",
            "MemoryLinkedIOsCount=2",
            "[Details of Memory Linked IO 1]",
            "IOGeneralIndex=1",
            "GeneralType=8",
            "[Details of Memory Linked IO 2",
            "IOGeneralIndex=2",
            "GeneralType=11");

        var result = HardwareIniReader.Parse(text, "TR20.ini");

        var element = Assert.IsType<HardwareElement>(result.Element);
        Assert.Equal(2, element.MemoryLinkedIos.Count);
        Assert.Equal(1, element.MemoryLinkedIos[0].IoGeneralIndex);
        Assert.Equal(2, element.MemoryLinkedIos[1].IoGeneralIndex);
        Assert.Equal(HardwareIoKind.FastOutput, element.MemoryLinkedIos[1].Kind);
        var problem = Assert.Single(result.Problems);
        Assert.Equal(ToolIssueSeverity.Info, problem.Severity);
    }

    [Theory]
    [InlineData(1, HardwareElementKind.Unit)]
    [InlineData(2, HardwareElementKind.IoConfiguration)]
    [InlineData(3, HardwareElementKind.ExpansionModule)]
    [InlineData(5, HardwareElementKind.IntegratedUnit)]
    [InlineData(7, HardwareElementKind.Umi)]
    [InlineData(4, HardwareElementKind.Unknown)]
    [InlineData(99, HardwareElementKind.Unknown)]
    public void ElementKindOf_MapsGeneralType(int generalType, HardwareElementKind expected) =>
        Assert.Equal(expected, HardwareIniReader.ElementKindOf(generalType));

    [Theory]
    [InlineData(3, HardwareIoKind.AnalogInput)]
    [InlineData(4, HardwareIoKind.AnalogOutput)]
    [InlineData(5, HardwareIoKind.HighSpeedInput)]
    [InlineData(6, HardwareIoKind.Temperature)]
    [InlineData(7, HardwareIoKind.CounterReload)]
    [InlineData(8, HardwareIoKind.Pwm)]
    [InlineData(9, HardwareIoKind.LoadCell)]
    [InlineData(11, HardwareIoKind.FastOutput)]
    [InlineData(10, HardwareIoKind.Unknown)]
    public void IoKindOf_MapsGeneralType(int generalType, HardwareIoKind expected) =>
        Assert.Equal(expected, HardwareIniReader.IoKindOf(generalType));

    [Fact]
    public void Load_MissingDirectory_ReportsHwc001()
    {
        var catalog = HardwareCatalog.Load(Path.Combine(_root, "nie-ma"));

        Assert.Empty(catalog.Elements);
        var problem = Assert.Single(catalog.Problems);
        Assert.Equal(HardwareIssueCodes.CatalogMissing, problem.Code);
        Assert.Equal(ToolIssueSeverity.Error, problem.Severity);
    }

    [Fact]
    public void CompatibleWith_UsesPanelFamilyAndExpansionsPort()
    {
        WriteIni("UNIT-A.ini", "UNIT-A", generalType: 1, family: 5, expansions: 1);
        WriteIni("UNIT-B.ini", "UNIT-B", generalType: 1, family: 5, expansions: 0);
        WriteIni("UNIT-C.ini", "UNIT-C", generalType: 1, family: 4, expansions: 1);
        WriteIni("IO-A.ini", "IO-A", generalType: 2, family: 5, expansions: 0);
        WriteIni("IO-C.ini", "IO-C", generalType: 2, family: 4, expansions: 0);
        WriteIni("IO-X.ini", "IO-X", generalType: 2, family: 0, expansions: 0);
        WriteIni("MOD-1.ini", "MOD-1", generalType: 3, family: 0, expansions: 1);
        WriteIni("UMI.ini", "UMI", generalType: 7, family: 0, expansions: 0);

        var catalog = HardwareCatalog.Load(_root);

        Assert.Empty(catalog.Problems);
        Assert.Equal(8, catalog.Elements.Count);
        Assert.Equal(new[] { "IO-A", "MOD-1" }, Models(catalog.CompatibleWith("UNIT-A")));
        Assert.Equal(new[] { "IO-A" }, Models(catalog.CompatibleWith("UNIT-B")));
        Assert.Equal(new[] { "IO-C", "MOD-1" }, Models(catalog.CompatibleWith("unit-c")));
        Assert.Equal(new[] { "UNIT-A", "UNIT-B" }, Models(catalog.CompatibleWith("IO-A")));
        Assert.Empty(catalog.CompatibleWith("IO-X"));
        Assert.Empty(catalog.CompatibleWith("MOD-1"));
        Assert.Empty(catalog.CompatibleWith("UMI"));
        Assert.Empty(catalog.CompatibleWith("NIE-MA"));
    }

    [Fact]
    public void Find_IgnoresCaseAndFallsBackToFileName()
    {
        WriteIni("plik-inny.ini", "MODEL-1", generalType: 3, family: 0, expansions: 1);

        var catalog = HardwareCatalog.Load(_root);

        Assert.Equal("MODEL-1", catalog.Find("model-1")?.ElementModel);
        Assert.Equal("MODEL-1", catalog.Find(" MODEL-1 ")?.ElementModel);
        Assert.Equal("MODEL-1", catalog.Find("PLIK-INNY")?.ElementModel);
        Assert.Equal("MODEL-1", catalog.Find("plik-inny.INI")?.ElementModel);
        Assert.Null(catalog.Find("brak"));
        Assert.Null(catalog.Find(string.Empty));
    }

    [Fact]
    public void Load_DuplicateElementModel_ReportsHwc003AndKeepsFirstFile()
    {
        WriteIni("A.ini", "SAME", generalType: 1, family: 1, expansions: 1);
        WriteIni("B.ini", "same", generalType: 3, family: 0, expansions: 1);

        var catalog = HardwareCatalog.Load(_root);

        var element = Assert.Single(catalog.Elements);
        Assert.Equal("A.ini", element.SourceFile);
        var problem = Assert.Single(catalog.Problems);
        Assert.Equal(HardwareIssueCodes.DuplicateModel, problem.Code);
        Assert.Equal("B.ini", problem.File);
    }

    [Fact]
    public void Load_MemoryLinkedCountMismatch_ReportsHwc004()
    {
        WriteIni("M.ini", "M-1", generalType: 3, family: 0, expansions: 1, declared: 3, sections: 2);

        var catalog = HardwareCatalog.Load(_root);

        Assert.Single(catalog.Elements);
        var problem = Assert.Single(catalog.Problems);
        Assert.Equal(HardwareIssueCodes.MemoryLinkedCountMismatch, problem.Code);
        Assert.Equal(ToolIssueSeverity.Warning, problem.Severity);
        Assert.Equal("M.ini", problem.File);
    }

    [Fact]
    public void Load_IgnoresFilesWithoutIniExtension()
    {
        WriteIni("A.ini", "A", generalType: 1, family: 1, expansions: 0);
        WriteIni("B.txt", "B", generalType: 1, family: 1, expansions: 0);

        var catalog = HardwareCatalog.Load(_root);

        Assert.Equal("A", Assert.Single(catalog.Elements).ElementModel);
    }

    [Fact]
    public void RepositoryCatalog_HasExpectedElementsAndOnlyKnownVendorProblems()
    {
        var catalog = HardwareCatalog.Load(RepositoryCatalogDirectory());

        Assert.Equal(125, catalog.Elements.Count);
        Assert.Equal(21, catalog.Elements.Count(e => e.Kind == HardwareElementKind.Unit));
        Assert.Equal(80, catalog.Elements.Count(e => e.Kind == HardwareElementKind.IoConfiguration));
        Assert.Equal(22, catalog.Elements.Count(e => e.Kind == HardwareElementKind.ExpansionModule));
        Assert.Single(catalog.Elements, e => e.Kind == HardwareElementKind.IntegratedUnit);
        Assert.Single(catalog.Elements, e => e.Kind == HardwareElementKind.Umi);
        Assert.DoesNotContain(catalog.Elements, e => e.Kind == HardwareElementKind.Unknown);

        // [WARNINGS AND CONSEQUENCES]
        // Two vendor files (V130-33-TR20, V350-35-TR20) have the header '[Details of Memory Linked IO 16' without ']';
        // the parser tolerates it with HWC002 (Info), so the section count matches MemoryLinkedIOsCount (no HWC004).
        Assert.All(catalog.Problems, p =>
        {
            Assert.Equal(HardwareIssueCodes.FileUnreadable, p.Code);
            Assert.Equal(ToolIssueSeverity.Info, p.Severity);
        });
        var files = catalog.Problems.Select(p => p.File ?? string.Empty).Distinct().Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "V130-33-TR20.ini", "V350-35-TR20.ini" }, files);
    }

    [Fact]
    public void RepositoryCatalog_V35035Ra22_HasTenMemoryLinkedIos()
    {
        var catalog = HardwareCatalog.Load(RepositoryCatalogDirectory());

        var element = Assert.IsType<HardwareElement>(catalog.Find("V350-35-RA22"));

        Assert.Equal(HardwareElementKind.IoConfiguration, element.Kind);
        Assert.Equal(10, element.MemoryLinkedIosCount);
        Assert.Equal(10, element.MemoryLinkedIos.Count);
        var fifth = Assert.Single(element.MemoryLinkedIos, io => io.SectionIndex == 5);
        Assert.Equal(new[] { 12, 13, 14 }, fifth.AvailableOptions);
        Assert.Equal(5, element.PanelFamily);
    }

    [Fact]
    public void RepositoryCatalog_CompatibleWithV35035_ListsConfigurationsAndModules()
    {
        var catalog = HardwareCatalog.Load(RepositoryCatalogDirectory());

        var models = Models(catalog.CompatibleWith("V350-35"));

        Assert.Contains("V350-35-RA22", models);
        Assert.Contains("V350-35-TA24", models);
        Assert.Contains("IO-AI4-AO2", models);
        Assert.DoesNotContain("V130-33-RA22", models);
    }

    [Fact]
    public void RepositoryCatalog_V570Integrated_IsIntegratedUnit()
    {
        var catalog = HardwareCatalog.Load(RepositoryCatalogDirectory());

        var element = Assert.IsType<HardwareElement>(catalog.Find("V570-57-T34"));

        Assert.Equal(HardwareElementKind.IntegratedUnit, element.Kind);
        Assert.Equal(5, element.GeneralType);
        Assert.Equal(12, element.MemoryLinkedIos.Count);
    }

    private static string[] Models(IReadOnlyList<HardwareElement> elements) =>
        [.. elements.Select(e => e.ElementModel)];

    // [INTENT AND RATIONALE]
    // The template directory is not copied to the test output; it is searched for up the tree, as ExampleFiles searches for examples/.
    private static string RepositoryCatalogDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "VisiLogicGenerators.Cli", "templates", "hwcfg");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(
            $"src/VisiLogicGenerators.Cli/templates/hwcfg not found above {AppContext.BaseDirectory}.");
    }

    private void WriteIni(string fileName, string model, int generalType, int family, int expansions, int declared = 0, int sections = 0)
    {
        var lines = new List<string>
        {
            "[Details of Element]",
            $"\tGeneralType={generalType}",
            $"\tElementModel={model}",
            $"\tExpansionsPort={expansions}",
            $"\tMemoryLinkedIOsCount={declared}",
            $"\tPanelFamily={family}",
            $"\tCaption={model}",
        };
        for (var i = 1; i <= sections; i++)
        {
            lines.Add($"\t[Details of Memory Linked IO {i}]");
            lines.Add($"\t\tIOGeneralIndex={i}");
            lines.Add("\t\tGeneralType=3");
        }

        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, fileName), string.Join("\r\n", lines));
    }
}
