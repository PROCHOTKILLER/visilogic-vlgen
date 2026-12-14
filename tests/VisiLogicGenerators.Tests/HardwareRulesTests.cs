using VisiLogicGenerators.Core.Hardware;

namespace VisiLogicGenerators.Tests;

public sealed class HardwareRulesTests
{
    [Theory]
    [InlineData(HardwareIoKind.HighSpeedInput, HardwareIoDirection.Input)]
    [InlineData(HardwareIoKind.CounterReload, HardwareIoDirection.Input)]
    [InlineData(HardwareIoKind.Pwm, HardwareIoDirection.Output)]
    [InlineData(HardwareIoKind.FastOutput, HardwareIoDirection.Output)]
    public void PhysicalDirection_FastKinds_ReturnsDirection(HardwareIoKind kind, HardwareIoDirection expected)
    {
        Assert.Equal(expected, HardwareRules.PhysicalDirection(kind));
    }

    [Theory]
    [InlineData(HardwareIoKind.AnalogInput)]
    [InlineData(HardwareIoKind.AnalogOutput)]
    [InlineData(HardwareIoKind.Temperature)]
    [InlineData(HardwareIoKind.LoadCell)]
    public void PhysicalDirection_NonFastKinds_ReturnsNull(HardwareIoKind kind)
    {
        Assert.Null(HardwareRules.PhysicalDirection(kind));
    }

    [Fact]
    public void DirectionName_ReturnsPolishNames()
    {
        Assert.Equal("wejście", HardwareRules.DirectionName(HardwareIoDirection.Input));
        Assert.Equal("wyjście", HardwareRules.DirectionName(HardwareIoDirection.Output));
    }

    [Fact]
    public void DefaultEnableTypes_AreMiMlMdw()
    {
        Assert.Equal(new[] { 3, 5, 16 }, HardwareRules.DefaultEnableTypes);
        Assert.Equal(3, HardwareRules.DefaultOperandType);
    }

    [Fact]
    public void EnableTypes_SlotOutsideIni_ReturnsDefaults()
    {
        var pair = HardwareTestCatalog.FindIndependentPair();

        var types = HardwareRules.EnableTypes(pair.First, 99);

        Assert.Equal(HardwareRules.DefaultEnableTypes, types);
    }

    [Fact]
    public void IsCompatible_RepositoryCatalog_MatchesCompatibleWith()
    {
        var catalog = HardwareTestCatalog.Catalog;
        var unit = Assert.IsType<HardwareElement>(catalog.Find("V350-35"));
        var configuration = Assert.IsType<HardwareElement>(catalog.Find("V350-35-RA22"));

        Assert.True(HardwareRules.IsCompatible(catalog, unit, configuration));
    }

    [Fact]
    public void FindIoConflicts_DuplicatedChannel_ReportsDuplicate()
    {
        var pair = HardwareTestCatalog.FindIndependentPair();
        var element = pair.Element;
        var channel = pair.First.IoGeneralIndex;
        HardwareAssignment[] assignments =
        [
            new(2, 0, channel, false),
            new(2, 1, channel, true),
        ];

        var conflicts = HardwareRules.FindIoConflicts(assignments, id => id == 2 ? element : null);

        var conflict = Assert.Single(conflicts);
        Assert.Equal(HardwareIoConflictKind.DuplicateChannel, conflict.Kind);
        Assert.Equal(channel, conflict.IoGeneralIndex);
        Assert.Equal(2, conflict.AssignmentCount);
        Assert.True(conflict.TouchesNew);
    }

    [Fact]
    public void FindIoConflicts_ChannelsSharingPhysicalPoint_ReportsSharedPoint()
    {
        var (element, first, second) = HardwareTestCatalog.FindSharedPointPair();
        HardwareAssignment[] assignments =
        [
            new(2, 0, first.IoGeneralIndex, false),
            new(2, 1, second.IoGeneralIndex, false),
        ];

        var conflicts = HardwareRules.FindIoConflicts(assignments, _ => element);

        var conflict = Assert.Single(conflicts);
        Assert.Equal(HardwareIoConflictKind.SharedPhysicalPoint, conflict.Kind);
        Assert.Equal(first.DestOperand, conflict.DestOperand);
        Assert.Equal(HardwareRules.PhysicalDirection(first.Kind), conflict.Direction);
        Assert.Equal(2, conflict.Channels.Count);
        Assert.False(conflict.TouchesNew);
    }

    [Fact]
    public void FindIoConflicts_ChannelsOnDifferentPoints_ReportsNothing()
    {
        var (element, first, second) = HardwareTestCatalog.FindIndependentPair();
        HardwareAssignment[] assignments =
        [
            new(2, 0, first.IoGeneralIndex, false),
            new(2, 1, second.IoGeneralIndex, false),
        ];

        var conflicts = HardwareRules.FindIoConflicts(assignments, _ => element);

        Assert.Empty(conflicts);
    }

    [Fact]
    public void FindIoConflicts_ElementWithoutCatalog_IsSkipped()
    {
        HardwareAssignment[] assignments =
        [
            new(2, 0, 1, false),
            new(2, 1, 1, false),
        ];

        var conflicts = HardwareRules.FindIoConflicts(assignments, _ => null);

        Assert.Empty(conflicts);
    }
}
