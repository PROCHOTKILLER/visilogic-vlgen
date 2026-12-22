using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Tests;

public sealed class ProjectVerifierHmiTests
{
    private const int FontCrc = 7;

    // Czcionka testowa: komórka 10 px, każdy znak 6 px szerokości.
    private static ProjectVerifySnapshot Snapshot(
        IReadOnlyList<VerifyHmiLayoutRow> layout,
        IReadOnlyList<VerifyHmiPurposeRow>? purposes = null,
        ProjectVerifyScope? scope = null,
        IReadOnlyList<VerifyFontRow>? fonts = null) => new()
        {
            HmiLayout = layout,
            HmiPurposes = purposes ?? [],
            Fonts = fonts ?? [new VerifyFontRow(FontCrc, HmiFontMetricsTests.Header(10, 6))],
            Signature = ProjectSignatureState.Verified,
            Scope = scope ?? ProjectVerifyScope.Full,
        };

    private static VerifyHmiLayoutRow Label(int id, int dx, int dy, string text, int flat3D = 0, int display = 1) =>
        new(id, display, HmiCodes.Label, 0, 0, 0, dx, dy, flat3D, FontCrc, -1, -1, null, text);

    private static VerifyHmiLayoutRow Button(int id, int dx, int dy, string text, int flat3D = 0) =>
        new(id, 1, HmiCodes.Button, 0, 0, 0, dx, dy, flat3D, FontCrc, -1, -1, null, text);

    private static VerifyHmiLayoutRow At(int id, int x, int y, int dx, int dy, int display = 1) =>
        new(id, display, HmiCodes.Label, 0, x, y, dx, dy);

    // ------------------------------------------------------------ PRJ133 / PRJ134

    [Fact]
    public void Verify_FlatLabelExactFit_NoOverflow()
    {
        // "ABCD" = 24 px; płaski typ 4 wymaga Dx >= 26 i Dy >= 10.
        var report = ProjectVerifier.Verify(Snapshot([Label(1, 26, 10, "ABCD")]));

        Assert.False(report.Has(ProjectIssueCodes.VerifyHmiTextOverflow));
    }

    [Fact]
    public void Verify_FlatLabelOnePixelTooNarrow_ReportsPrj133Warning()
    {
        var report = ProjectVerifier.Verify(Snapshot([Label(1, 25, 10, "ABCD")]));

        var issue = Assert.Single(report.Issues, i => i.Code == ProjectIssueCodes.VerifyHmiTextOverflow);
        Assert.Equal(VerificationSeverity.Warning, issue.Severity);
        Assert.Contains("25/required 26", issue.Message, StringComparison.Ordinal);
        Assert.True(report.IsValid);
    }

    [Fact]
    public void Verify_FlatButton_NeedsOnlyTextWidth()
    {
        var report = ProjectVerifier.Verify(Snapshot([Button(1, 24, 10, "ABCD")]));

        Assert.False(report.Has(ProjectIssueCodes.VerifyHmiTextOverflow));
    }

    [Fact]
    public void Verify_Flat3DButton_ThresholdsPlus8AndPlus7()
    {
        // 3D: Dx >= 24 + 8 = 32, Dy >= 10 + 7 = 17.
        Assert.False(ProjectVerifier.Verify(Snapshot([Button(1, 32, 17, "ABCD", flat3D: 1)])).Has(ProjectIssueCodes.VerifyHmiTextOverflow));
        Assert.True(ProjectVerifier.Verify(Snapshot([Button(1, 31, 17, "ABCD", flat3D: 1)])).Has(ProjectIssueCodes.VerifyHmiTextOverflow));
        Assert.True(ProjectVerifier.Verify(Snapshot([Button(1, 32, 16, "ABCD", flat3D: 1)])).Has(ProjectIssueCodes.VerifyHmiTextOverflow));
    }

    [Fact]
    public void Verify_TextTooTall_ReportsPrj133()
    {
        var report = ProjectVerifier.Verify(Snapshot([Button(1, 100, 9, "A")]));

        Assert.True(report.Has(ProjectIssueCodes.VerifyHmiTextOverflow));
    }

    [Fact]
    public void Verify_UnknownFont_ReportsPrj134WarningInsteadOfPrj133()
    {
        var report = ProjectVerifier.Verify(Snapshot([Label(1, 1, 1, "ABCD")], fonts: []));

        Assert.True(report.Has(ProjectIssueCodes.VerifyHmiFontUnknown));
        Assert.False(report.Has(ProjectIssueCodes.VerifyHmiTextOverflow));
        Assert.True(report.IsValid);
    }

    [Fact]
    public void Verify_BinaryTextVariable_UsesWiderStateAndBagFont()
    {
        var bag = HmiPropertyBag.BuildBinaryText("AB", 0, 0, "ABCDEF", 0, 0, FontCrc);
        var wide = new VerifyHmiLayoutRow(1, 1, HmiCodes.Variable, HmiCodes.VarBinaryText, 0, 0, 30, 10, 0, 0, -1, -1, bag, null);
        var fitting = wide with { Id = 2, Dx = 36 };

        var report = ProjectVerifier.Verify(Snapshot([wide, fitting]));

        // "ABCDEF" = 36 px: Dx 30 nie mieści tekstu, Dx 36 mieści.
        var issue = Assert.Single(report.Issues, i => i.Code == ProjectIssueCodes.VerifyHmiTextOverflow);
        Assert.Contains("30/required 36", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_OtherVariableTypeWithoutBag_IsSkipped()
    {
        var gauge = new VerifyHmiLayoutRow(1, 1, HmiCodes.Variable, HmiCodes.VarGauge, 0, 0, 1, 1, 0, FontCrc, -1, -1, null, null);

        var report = ProjectVerifier.Verify(Snapshot([gauge]));

        Assert.False(report.Has(ProjectIssueCodes.VerifyHmiTextOverflow));
        Assert.False(report.Has(ProjectIssueCodes.VerifyHmiFontUnknown));
    }

    // ------------------------------------------------------------ PRJ135

    [Fact]
    public void Verify_OverlappingElements_ReportsPrj135Warning()
    {
        var report = ProjectVerifier.Verify(Snapshot([At(1, 0, 0, 10, 10), At(2, 5, 5, 10, 10)]));

        var issue = Assert.Single(report.Issues, i => i.Code == ProjectIssueCodes.VerifyHmiOverlap);
        Assert.Equal(VerificationSeverity.Warning, issue.Severity);
        Assert.Contains("1/2", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_TouchingEdgesAndDifferentDisplays_AreNotOverlap()
    {
        var report = ProjectVerifier.Verify(Snapshot([At(1, 0, 0, 10, 10), At(2, 10, 0, 10, 10), At(3, 0, 0, 10, 10, display: 2)]));

        Assert.False(report.Has(ProjectIssueCodes.VerifyHmiOverlap));
    }

    [Fact]
    public void Verify_StackedElementsWithDifferentVisibility_AreNotOverlap()
    {
        // [INTENCJA I POWÓD DZIAŁANIA]
        // Komunikaty zamienne w jednym miejscu, każdy z własnym bitem widoczności (MB 460, MB 457), oraz para
        // tylko z kolumną lustrzaną VisibleOpAddr bez wiersza HMI_Operands.
        var layout = new[]
        {
            At(1, 0, 0, 10, 10) with { VisibleOpAddr = 460 },
            At(2, 0, 0, 10, 10) with { VisibleOpAddr = 457 },
            At(3, 0, 50, 10, 10) with { VisibleOpAddr = 1 },
            At(4, 0, 50, 10, 10) with { VisibleOpAddr = 416 },
        };
        var purposes = new[]
        {
            new VerifyHmiPurposeRow(1, 5, 0, 460),
            new VerifyHmiPurposeRow(2, 5, 0, 457),
        };

        var report = ProjectVerifier.Verify(Snapshot(layout, purposes));

        Assert.False(report.Has(ProjectIssueCodes.VerifyHmiOverlap));
    }

    [Fact]
    public void Verify_SameVisibilityOrOneSidedCondition_StillOverlap()
    {
        var layout = new[]
        {
            At(1, 0, 0, 10, 10) with { VisibleOpAddr = 460 },
            At(2, 0, 0, 10, 10) with { VisibleOpAddr = 460 },
            At(3, 0, 50, 10, 10) with { VisibleOpAddr = 461 },
            At(4, 0, 50, 10, 10),
        };

        var report = ProjectVerifier.Verify(Snapshot(layout));

        var issue = Assert.Single(report.Issues, i => i.Code == ProjectIssueCodes.VerifyHmiOverlap);
        Assert.Contains("1/2", issue.Message, StringComparison.Ordinal);
        Assert.Contains("3/4", issue.Message, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------ PRJ136

    private static VerifyHmiLayoutRow Mirror(int id, int touch, int visible, int display = 1) =>
        new(id, display, HmiCodes.Button, 0, 0, 0, 10, 10, 0, 0, touch, visible);

    [Fact]
    public void Verify_MirrorColumnsMatchOperands_NoMismatch()
    {
        var report = ProjectVerifier.Verify(Snapshot(
            [Mirror(1, 5, 9), Mirror(2, -2, -1), Mirror(3, -1, -1)],
            [new VerifyHmiPurposeRow(1, 2, 1, 5), new VerifyHmiPurposeRow(1, 5, 1, 9)]));

        Assert.False(report.Has(ProjectIssueCodes.VerifyHmiMirrorMismatch));
    }

    [Fact]
    public void Verify_TouchColumnDiffersFromOperand_ReportsPrj136Error()
    {
        var report = ProjectVerifier.Verify(Snapshot([Mirror(1, 6, -1)], [new VerifyHmiPurposeRow(1, 2, 1, 5)]));

        var issue = Assert.Single(report.Issues, i => i.Code == ProjectIssueCodes.VerifyHmiMirrorMismatch);
        Assert.Equal(VerificationSeverity.Error, issue.Severity);
        Assert.False(report.IsValid);
    }

    [Fact]
    public void Verify_TouchColumnWithoutOperandRow_ReportsPrj136()
    {
        var report = ProjectVerifier.Verify(Snapshot([Mirror(1, 7, -1)]));

        Assert.True(report.Has(ProjectIssueCodes.VerifyHmiMirrorMismatch));
    }

    [Fact]
    public void Verify_VisibleColumnDiffersFromOperand_ReportsPrj136()
    {
        var report = ProjectVerifier.Verify(Snapshot([Mirror(1, -1, 3)], [new VerifyHmiPurposeRow(1, 5, 1, 9)]));

        Assert.True(report.Has(ProjectIssueCodes.VerifyHmiMirrorMismatch));
    }

    // ------------------------------------------------------------ PRJ137

    [Fact]
    public void Verify_SameTouchOperandOnSameDisplay_ReportsPrj137Error()
    {
        var report = ProjectVerifier.Verify(Snapshot(
            [Mirror(1, 4, -1), Mirror(2, 4, -1)],
            [new VerifyHmiPurposeRow(1, 2, 1, 4), new VerifyHmiPurposeRow(2, 2, 1, 4)]));

        var issue = Assert.Single(report.Issues, i => i.Code == ProjectIssueCodes.VerifyHmiDuplicateTouch);
        Assert.Equal(VerificationSeverity.Error, issue.Severity);
        Assert.Contains("MB4", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_SameTouchOperandOnDifferentDisplays_IsAllowed()
    {
        var report = ProjectVerifier.Verify(Snapshot(
            [Mirror(1, 4, -1), Mirror(2, 4, -1, display: 2)],
            [new VerifyHmiPurposeRow(1, 2, 1, 4), new VerifyHmiPurposeRow(2, 2, 1, 4)]));

        Assert.False(report.Has(ProjectIssueCodes.VerifyHmiDuplicateTouch));
    }

    // ------------------------------------------------------------ zakres

    [Fact]
    public void Verify_ScopeWithoutHmiLayout_SkipsChecksAndReportsPrj126()
    {
        var report = ProjectVerifier.Verify(Snapshot(
            [At(1, 0, 0, 10, 10), At(2, 5, 5, 10, 10)],
            scope: new ProjectVerifyScope(HmiLayout: false)));

        Assert.False(report.Has(ProjectIssueCodes.VerifyHmiOverlap));
        var info = Assert.Single(report.Issues, i => i.Code == ProjectIssueCodes.VerifySchemaLimited);
        Assert.Contains(ProjectIssueCodes.VerifyHmiOverlap, info.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_FullScopeWithoutHmiData_HasNoHmiIssues()
    {
        var report = ProjectVerifier.Verify(Snapshot([]));

        Assert.False(report.Has(ProjectIssueCodes.VerifySchemaLimited));
        Assert.DoesNotContain(report.Issues, i => i.Code is
            ProjectIssueCodes.VerifyHmiTextOverflow or ProjectIssueCodes.VerifyHmiFontUnknown
            or ProjectIssueCodes.VerifyHmiOverlap or ProjectIssueCodes.VerifyHmiMirrorMismatch
            or ProjectIssueCodes.VerifyHmiDuplicateTouch);
    }
}
