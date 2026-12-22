using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.Inspection;

namespace VisiLogicGenerators.Tests;

/// <summary>Tests of the hardware section in <c>inspect</c> (I/O ranges, Memory Linked IO, fallback) without Jet, on an in-memory snapshot.</summary>
public sealed class HardwareInspectionTests
{
    private static readonly ExtractedDatabase RawSource = new("x.udb", VisiLogicFileKind.Database, null);

    private static HardwareInfo BuildHardware(IReadOnlyList<HwElementRow> elements, IReadOnlyList<HwOperandRow> operands)
    {
        var snapshot = new InspectionSnapshot { HwElements = elements, HwOperands = operands };
        var result = InspectionBuilder.Build("p.vlp", RawSource, snapshot, InspectSections.Hardware);
        return result.Report.Hardware!;
    }

    private static HwOperandRow Simple(int elementId, int type, int address) =>
        new(type, address)
        {
            ElementId = elementId,
            IoId = -1,
            IoGeneralType = type == OperandTypeCodes.Input ? 1 : 2,
            IoType = 0,
            IoGeneralIndex = 0,
            OperandIndex = 0,
            NetworkId = 0,
            FilterType = 0,
            Units = 0,
        };

    private static HwOperandRow Linked(int elementId, int ioId, int ioGeneralType, int ioType, int ioIndex, int operandIndex, int type, int address) =>
        new(type, address)
        {
            ElementId = elementId,
            IoId = ioId,
            IoGeneralType = ioGeneralType,
            IoType = ioType,
            IoGeneralIndex = ioIndex,
            OperandIndex = operandIndex,
            NetworkId = 0,
            FilterType = 0,
            Units = 0,
        };

    private static HwElementRow Io(int elementId) =>
        new(2, "V350-35-RA22", 0, -1) { ElementId = elementId, InputsPnp = "12X1", OutputsPnp = "8X5" };

    [Fact]
    public void Build_SimpleIo_CollapsesAddressesToRanges()
    {
        var operands = Enumerable.Range(0, 12).Select(i => Simple(2, OperandTypeCodes.Input, i))
            .Concat(Enumerable.Range(0, 8).Select(i => Simple(2, OperandTypeCodes.Output, i)))
            .ToList();

        var element = BuildHardware([Io(2)], operands).Elements.Single();

        Assert.Equal(2, element.ElementId);
        Assert.Equal("12X1", element.InputsPnp);
        Assert.Equal("8X5", element.OutputsPnp);
        Assert.Equal(new[] { new HardwareAddressRange(0, 11) }, element.Inputs!.ToArray());
        Assert.Equal(new[] { new HardwareAddressRange(0, 7) }, element.Outputs!.ToArray());
        Assert.Null(element.MemoryLinked);
    }

    [Fact]
    public void Build_GapInAddresses_ProducesTwoRanges()
    {
        var operands = new[] { 0, 1, 2, 5, 6 }.Select(i => Simple(2, OperandTypeCodes.Input, i)).ToList();

        var element = BuildHardware([Io(2)], operands).Elements.Single();

        Assert.Equal(new[] { new HardwareAddressRange(0, 2), new HardwareAddressRange(5, 6) }, element.Inputs!.ToArray());
        Assert.Null(element.Outputs);
    }

    [Fact]
    public void Build_AnalogInput_ResolvesModeFilterAndFast()
    {
        var row = Linked(3, 4, 3, 14, 5, 1, OperandTypeCodes.Mi, 10) with { FilterType = 2, Units = 1 };

        var linked = BuildHardware([new HwElementRow(3, "IO-AI4", 1, 1) { ElementId = 3 }], [row])
            .Elements.Single().MemoryLinked!.Single();

        Assert.Equal(4, linked.IoId);
        Assert.Equal("AnalogInput", linked.Kind);
        Assert.Equal("4-20mA", linked.Mode);
        Assert.Equal(5, linked.IoGeneralIndex);
        Assert.Equal(2, linked.FilterType);
        Assert.Equal("medium", linked.Filter);
        Assert.True(linked.Fast);
        var operand = Assert.Single(linked.Operands);
        Assert.Equal("MI", operand.Type);
        Assert.Equal(10, operand.Address);
        Assert.Null(operand.NetworkId);
    }

    [Fact]
    public void Build_AnalogOutput_DoesNotSetFilterOrFast()
    {
        var row = Linked(3, 2, 4, 42, 9, 1, OperandTypeCodes.Mi, 12);

        var linked = BuildHardware([new HwElementRow(3, "IO-AO6", 1, 1) { ElementId = 3 }], [row])
            .Elements.Single().MemoryLinked!.Single();

        Assert.Equal("0-10V", linked.Mode);
        Assert.Null(linked.Filter);
        Assert.Null(linked.FilterType);
        Assert.Null(linked.Fast);
    }

    [Fact]
    public void Build_Reload_KeepsOperandIndexOrder()
    {
        var rows = new[]
        {
            Linked(3, 10, 7, 5, 7, 3, OperandTypeCodes.Mb, 40),
            Linked(3, 10, 7, 5, 7, 1, OperandTypeCodes.Mi, 30),
            Linked(3, 10, 7, 5, 7, 4, OperandTypeCodes.Mb, 41),
            Linked(3, 10, 7, 5, 7, 2, OperandTypeCodes.Mi, 31),
        };

        var linked = BuildHardware([new HwElementRow(3, "IO-X", 1, 1) { ElementId = 3 }], rows)
            .Elements.Single().MemoryLinked!.Single();

        Assert.Equal("CounterReload", linked.Kind);
        Assert.Equal(new[] { "MI 30", "MI 31", "MB 40", "MB 41" }, linked.Operands.Select(o => $"{o.Type} {o.Address}").ToArray());
        Assert.Equal(new[] { 1, 2, 3, 4 }, linked.Operands.Select(o => o.OperandIndex).ToArray());
    }

    [Fact]
    public void Build_MemoryLinked_OrdersGroupsByIoId()
    {
        var rows = new[]
        {
            Linked(3, 8, 5, 5, 1, 1, OperandTypeCodes.Mi, 30),
            Linked(3, 2, 4, 42, 9, 1, OperandTypeCodes.Mi, 12),
        };

        var linked = BuildHardware([new HwElementRow(3, "IO-X", 1, 1) { ElementId = 3 }], rows)
            .Elements.Single().MemoryLinked!;

        Assert.Equal(new[] { 2, 8 }, linked.Select(l => l.IoId).ToArray());
        Assert.Equal("Counter", linked[1].Mode);
    }

    [Fact]
    public void Build_UnknownOptionAndOperandType_GiveNullModeAndHashCode()
    {
        var row = Linked(3, 1, 3, 99, 2, 1, 99, 7) with { NetworkId = 4 };

        var linked = BuildHardware([new HwElementRow(3, "IO-X", 1, 1) { ElementId = 3 }], [row])
            .Elements.Single().MemoryLinked!.Single();

        Assert.Null(linked.Mode);
        Assert.Equal(99, linked.IoType);
        var operand = Assert.Single(linked.Operands);
        Assert.Equal("#99", operand.Type);
        Assert.Equal(4, operand.NetworkId);
    }

    [Fact]
    public void Build_RowsWithoutElementId_LeaveListsNullAndKeepIoAssignments()
    {
        var hardware = BuildHardware(
            [new HwElementRow(2, "V350-35-RA22", 0, -1)],
            [new HwOperandRow(OperandTypeCodes.Input, 0), new HwOperandRow(OperandTypeCodes.Output, 0)]);

        var element = hardware.Elements.Single();
        Assert.Null(element.ElementId);
        Assert.Null(element.Inputs);
        Assert.Null(element.Outputs);
        Assert.Null(element.MemoryLinked);
        Assert.Equal(2, hardware.IoAssignments);
    }

    [Fact]
    public void Build_InvalidRows_AreSkippedWithoutException()
    {
        var rows = new[]
        {
            Simple(2, 5, 3) with { IoId = -1 },
            Linked(2, 3, 0, 14, 1, 1, OperandTypeCodes.Mi, 10),
        };

        var element = BuildHardware([Io(2)], rows).Elements.Single();

        Assert.Null(element.Inputs);
        Assert.Null(element.Outputs);
        Assert.Null(element.MemoryLinked);
    }

    [Fact]
    public void Build_MemoryLinkedWithIoIdZero_IsIncluded()
    {
        var rows = new[]
        {
            Linked(4, 0, 8, 21, 11, 1, OperandTypeCodes.Mi, 50),
            Linked(4, 1, 11, 22, 16, 1, OperandTypeCodes.Mi, 55),
        };

        var linked = BuildHardware([Io(4)], rows).Elements.Single().MemoryLinked!;

        Assert.Equal(new[] { 0, 1 }, linked.Select(l => l.IoId).ToArray());
        Assert.Equal(50, linked[0].Operands.Single().Address);
    }

    [Theory]
    [InlineData(3, 12, "0-10V")]
    [InlineData(3, 14, "4-20mA")]
    [InlineData(4, 42, "0-10V")]
    [InlineData(4, 17, "4-20mA")]
    [InlineData(3, 39, "PT100")]
    [InlineData(3, 32, "TC-J")]
    [InlineData(5, 5, "Counter")]
    [InlineData(5, 9, "Frequency")]
    [InlineData(3, 1, null)]
    [InlineData(8, 5, null)]
    public void ModeName_ReturnsKnownPairsOnly(int ioGeneralType, int ioType, string? expected) =>
        Assert.Equal(expected, HardwareOptionCodes.ModeName(ioGeneralType, ioType));

    [Theory]
    [InlineData(2, "medium")]
    [InlineData(0, null)]
    [InlineData(7, null)]
    public void FilterName_ReturnsMediumOnlyForTwo(int filterType, string? expected) =>
        Assert.Equal(expected, HardwareOptionCodes.FilterName(filterType));

    [Fact]
    public void Json_OmitsNewFieldsWhenNoData()
    {
        var snapshot = new InspectionSnapshot { HwElements = [new HwElementRow(2, "V350-35-RA22", 0, -1)] };
        var report = InspectionBuilder.Build("p.vlp", RawSource, snapshot, InspectSections.Hardware).Report;

        var element = InspectionJson.ToJson(report)["hardware"]!["elements"]![0]!.AsObject();

        Assert.False(element.ContainsKey("elementId"));
        Assert.False(element.ContainsKey("inputs"));
        Assert.False(element.ContainsKey("memoryLinked"));
        Assert.True(element.ContainsKey("model"));
    }
}
