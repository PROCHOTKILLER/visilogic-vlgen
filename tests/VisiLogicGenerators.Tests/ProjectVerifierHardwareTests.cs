using VisiLogicGenerators.Core.Hardware;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Tests;

// [ARCHITECTURE AND ADR]
// Hardware check tests PRJ127-PRJ132 run on an in-memory snapshot (without Jet) and on the real ini catalog from the repository;
// I/O configuration channels are picked from the catalog by kind, not by number, so the tests do not depend on a single ini file.
public sealed class ProjectVerifierHardwareTests
{
    private const int UnitId = 1;
    private const int ConfigurationId = 2;
    private const string UnitModel = "V350-35";

    /// <summary>RailIndex and ElementPosition of the unit and I/O configuration in files saved by VisiLogic.</summary>
    private const int MainRow = -1;

    private static ProjectVerifySnapshot Snapshot(
        IReadOnlyList<VerifyHwElementRow> elements,
        IReadOnlyList<VerifyHwOperandRow> operands,
        IReadOnlyList<VerifyBindingRow>? bindings = null,
        bool hasHardware = true) => new()
    {
        Functions = [new VerifyFunctionRow(1, 0, 1)],
        Strips = [new VerifyStripRow(10, 1, 1, false), new VerifyStripRow(11, 1, 2, true)],
        Elements = [new VerifyLdrElementRow(100, 10, 1)],
        Bindings = bindings ?? [new VerifyBindingRow(100, 1, 5)],
        RiseFallStripIds = [],
        Operands = new HashSet<(int, int)> { (1, 5), (1, 6), (9, 5) },
        Pages = [new VerifyPageRow(1, 2)],
        HmiElements = [new VerifyHmiElementRow(1, 1, 3)],
        HmiOperands = [new VerifyHmiOperandRow(1, 1, 6)],
        Dlus = [(0, 0), (1, 0), (2, 3), (3, 8)],
        Trends = [new VerifyTrendRow(1, 100, 2)],
        Signature = ProjectSignatureState.Verified,
        HasHardware = hasHardware,
        HwElements = elements,
        HwOperands = operands,
    };

    // [INTENT AND RATIONALE]
    // The unit is picked from the catalog as compatible with the I/O configuration so the valid hardware test gets no incompatibility warning.
    private static VerifyHwElementRow[] BasicElements(HardwareElement configuration)
    {
        var catalog = HardwareTestCatalog.Catalog;
        var unit = catalog.Elements.First(e => e.Kind == HardwareElementKind.Unit && HardwareRules.IsCompatible(catalog, e, configuration));
        return
        [
            new(UnitId, 1, unit.ElementModel, MainRow, MainRow),
            new(ConfigurationId, 2, configuration.ElementModel, MainRow, MainRow),
        ];
    }

    // [INTENT AND RATIONALE]
    // Rows of a valid channel assignment matching its ini description: mode from the channel options, as many operands as the channel needs,
    // operand type from those allowed for the slot.
    private static List<VerifyHwOperandRow> ChannelRows(int elementId, int ioId, HardwareMemoryLinkedIo channel, int firstAddress, int ioType)
    {
        var rows = new List<VerifyHwOperandRow>();
        for (var k = 1; k <= channel.OperandsCount; k++)
        {
            var type = HardwareRules.EnableTypes(channel, k)[0];
            rows.Add(new VerifyHwOperandRow(elementId, ioId, channel.GeneralType, ioType, channel.IoGeneralIndex, k, type, firstAddress + k - 1, 0, 0));
        }

        return rows;
    }

    private static VerificationReport Verify(ProjectVerifySnapshot snapshot, bool withCatalog = true) =>
        ProjectVerifier.Verify(snapshot, "test", withCatalog ? new ProjectVerifyOptions(Hardware: HardwareTestCatalog.Catalog) : new ProjectVerifyOptions());

    private static VerificationSeverity SeverityOf(VerificationReport report, string code) =>
        report.Issues.First(i => i.Code == code).Severity;

    [Fact]
    public void Verify_ValidHardware_HasNoHardwareFindings()
    {
        var (element, first, _) = HardwareTestCatalog.FindIndependentPair();
        var rows = ChannelRows(ConfigurationId, 0, first, 40, first.AvailableOptions[0]);

        var report = Verify(Snapshot(BasicElements(element), rows));

        Assert.False(report.Has(ProjectIssueCodes.VerifyHardwareIoConflict));
        Assert.False(report.Has(ProjectIssueCodes.VerifyHardwareOperandShared));
        Assert.False(report.Has(ProjectIssueCodes.VerifyHardwareChannelInvalid));
        Assert.False(report.Has(ProjectIssueCodes.VerifyHardwareLayout));
        Assert.False(report.Has(ProjectIssueCodes.VerifyHardwareUnchecked));
    }

    [Fact]
    public void Verify_ChannelsSharingPhysicalPoint_ReportsPrj127Error()
    {
        var (element, first, second) = HardwareTestCatalog.FindSharedPointPair();
        List<VerifyHwOperandRow> rows =
        [
            .. ChannelRows(ConfigurationId, 0, first, 40, first.AvailableOptions[0]),
            .. ChannelRows(ConfigurationId, 1, second, 60, second.AvailableOptions[0]),
        ];

        var report = Verify(Snapshot(BasicElements(element), rows));

        Assert.True(report.Has(ProjectIssueCodes.VerifyHardwareIoConflict));
        Assert.Equal(VerificationSeverity.Error, SeverityOf(report, ProjectIssueCodes.VerifyHardwareIoConflict));
        Assert.False(report.IsValid);
    }

    [Fact]
    public void Verify_SameChannelAssignedTwice_ReportsPrj127Error()
    {
        var (element, first, _) = HardwareTestCatalog.FindIndependentPair();
        List<VerifyHwOperandRow> rows =
        [
            .. ChannelRows(ConfigurationId, 0, first, 40, first.AvailableOptions[0]),
            .. ChannelRows(ConfigurationId, 1, first, 60, first.AvailableOptions[0]),
        ];

        var report = Verify(Snapshot(BasicElements(element), rows));

        Assert.True(report.Has(ProjectIssueCodes.VerifyHardwareIoConflict));
    }

    [Fact]
    public void Verify_ConflictWithoutCatalog_IsSkippedWithPrj132Info()
    {
        var (element, first, second) = HardwareTestCatalog.FindSharedPointPair();
        List<VerifyHwOperandRow> rows =
        [
            .. ChannelRows(ConfigurationId, 0, first, 40, first.AvailableOptions[0]),
            .. ChannelRows(ConfigurationId, 1, second, 60, second.AvailableOptions[0]),
        ];

        var report = Verify(Snapshot(BasicElements(element), rows), withCatalog: false);

        Assert.False(report.Has(ProjectIssueCodes.VerifyHardwareIoConflict));
        Assert.True(report.Has(ProjectIssueCodes.VerifyHardwareUnchecked));
        Assert.Equal(VerificationSeverity.Info, SeverityOf(report, ProjectIssueCodes.VerifyHardwareUnchecked));
    }

    [Fact]
    public void Verify_ModelOutsideCatalog_ReportsPrj132Info()
    {
        VerifyHwElementRow[] elements =
        [
            new(UnitId, 1, UnitModel, MainRow, MainRow),
            new(ConfigurationId, 2, "NIEZNANY-MODEL-XYZ", MainRow, MainRow),
        ];

        var report = Verify(Snapshot(elements, []));

        Assert.True(report.Has(ProjectIssueCodes.VerifyHardwareUnchecked));
        Assert.Equal(VerificationSeverity.Info, SeverityOf(report, ProjectIssueCodes.VerifyHardwareUnchecked));
    }

    [Fact]
    public void Verify_PhysicalInputUsedWithoutHardwareRow_ReportsPrj128Warning()
    {
        var (element, _, _) = HardwareTestCatalog.FindIndependentPair();
        var snapshot = Snapshot(BasicElements(element), [], [new VerifyBindingRow(100, 9, 5)]);

        var report = Verify(snapshot);

        Assert.True(report.Has(ProjectIssueCodes.VerifyIoWithoutHardware));
        Assert.Equal(VerificationSeverity.Warning, SeverityOf(report, ProjectIssueCodes.VerifyIoWithoutHardware));
    }

    [Fact]
    public void Verify_PhysicalInputWithHardwareRow_HasNoPrj128()
    {
        var (element, _, _) = HardwareTestCatalog.FindIndependentPair();
        VerifyHwOperandRow[] rows = [new(ConfigurationId, -1, 0, 0, 0, 1, 9, 5, 0, 0)];
        var snapshot = Snapshot(BasicElements(element), rows, [new VerifyBindingRow(100, 9, 5)]);

        var report = Verify(snapshot);

        Assert.False(report.Has(ProjectIssueCodes.VerifyIoWithoutHardware));
    }

    [Fact]
    public void Verify_ProjectWithoutHardwareTables_SkipsHardwareChecks()
    {
        var snapshot = Snapshot([], [], [new VerifyBindingRow(100, 9, 5)], hasHardware: false);

        var report = Verify(snapshot);

        Assert.False(report.Has(ProjectIssueCodes.VerifyIoWithoutHardware));
        Assert.False(report.Has(ProjectIssueCodes.VerifyHardwareUnchecked));
    }

    [Fact]
    public void Verify_SharedOperandBetweenChannels_ReportsPrj129Warning()
    {
        var (element, first, second) = HardwareTestCatalog.FindIndependentPair();
        List<VerifyHwOperandRow> rows =
        [
            .. ChannelRows(ConfigurationId, 0, first, 40, first.AvailableOptions[0]),
            .. ChannelRows(ConfigurationId, 1, second, 40, second.AvailableOptions[0]),
        ];

        var report = Verify(Snapshot(BasicElements(element), rows));

        Assert.True(report.Has(ProjectIssueCodes.VerifyHardwareOperandShared));
        Assert.Equal(VerificationSeverity.Warning, SeverityOf(report, ProjectIssueCodes.VerifyHardwareOperandShared));
        Assert.False(report.Has(ProjectIssueCodes.VerifyHardwareIoConflict));
    }

    [Fact]
    public void Verify_ModeOutsideChannelOptions_ReportsPrj130Error()
    {
        var (element, first, _) = HardwareTestCatalog.FindIndependentPair();
        var rows = ChannelRows(ConfigurationId, 0, first, 40, 9999);

        var report = Verify(Snapshot(BasicElements(element), rows));

        Assert.True(report.Has(ProjectIssueCodes.VerifyHardwareChannelInvalid));
        Assert.Equal(VerificationSeverity.Error, SeverityOf(report, ProjectIssueCodes.VerifyHardwareChannelInvalid));
    }

    [Fact]
    public void Verify_UnknownChannel_ReportsPrj130Error()
    {
        var (element, _, _) = HardwareTestCatalog.FindIndependentPair();
        VerifyHwOperandRow[] rows = [new(ConfigurationId, 0, 3, 14, 9999, 1, 3, 40, 0, 0)];

        var report = Verify(Snapshot(BasicElements(element), rows));

        Assert.True(report.Has(ProjectIssueCodes.VerifyHardwareChannelInvalid));
    }

    [Fact]
    public void Verify_TwoModulesInOnePosition_ReportsPrj131Error()
    {
        VerifyHwElementRow[] elements =
        [
            new(UnitId, 1, UnitModel, MainRow, MainRow),
            new(3, 3, "IO-DI8-TO8", 1, 1),
            new(4, 3, "IO-DI8-TO8", 1, 1),
        ];

        var report = Verify(Snapshot(elements, []));

        Assert.True(report.Has(ProjectIssueCodes.VerifyHardwareLayout));
        Assert.Equal(VerificationSeverity.Error, SeverityOf(report, ProjectIssueCodes.VerifyHardwareLayout));
    }

    [Fact]
    public void Verify_ModulePositionOutOfRange_ReportsPrj131Error()
    {
        VerifyHwElementRow[] elements =
        [
            new(UnitId, 1, UnitModel, MainRow, MainRow),
            new(3, 3, "IO-DI8-TO8", 1, 9),
        ];

        var report = Verify(Snapshot(elements, []), withCatalog: false);

        Assert.True(report.Has(ProjectIssueCodes.VerifyHardwareLayout));
    }

    [Fact]
    public void Verify_OperandRowOfMissingElement_ReportsPrj131()
    {
        VerifyHwOperandRow[] rows = [new(77, -1, 0, 0, 0, 1, 9, 5, 0, 0)];

        var report = Verify(Snapshot([new VerifyHwElementRow(UnitId, 1, UnitModel, MainRow, MainRow)], rows), withCatalog: false);

        Assert.True(report.Has(ProjectIssueCodes.VerifyHardwareLayout));
    }

    [Fact]
    public void Verify_RemoteAdapterUnitOutsideMainRow_IsNotCountedAsSecondUnit()
    {
        VerifyHwElementRow[] elements =
        [
            new(UnitId, 1, UnitModel, MainRow, MainRow),
            new(5, 1, "EX-RC1", 2, 0),
        ];

        var report = Verify(Snapshot(elements, []), withCatalog: false);

        Assert.False(report.Has(ProjectIssueCodes.VerifyHardwareLayout));
    }

    [Fact]
    public void Verify_TwoMainUnits_ReportsPrj131Error()
    {
        VerifyHwElementRow[] elements =
        [
            new(UnitId, 1, UnitModel, MainRow, MainRow),
            new(5, 1, UnitModel, MainRow, MainRow),
        ];

        var report = Verify(Snapshot(elements, []), withCatalog: false);

        Assert.True(report.Has(ProjectIssueCodes.VerifyHardwareLayout));
        Assert.Equal(VerificationSeverity.Error, SeverityOf(report, ProjectIssueCodes.VerifyHardwareLayout));
    }
}
