using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Subroutines;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Tests;

public sealed class ProjectVerifierTests
{
    private static ProjectVerifySnapshot Good() => new()
    {
        Functions = [new VerifyFunctionRow(1, 0, 1)],
        Strips = [new VerifyStripRow(10, 1, 1, false), new VerifyStripRow(11, 1, 2, true)],
        Elements = [new VerifyLdrElementRow(100, 10, 1)],
        Bindings = [new VerifyBindingRow(100, 1, 5)],
        RiseFallStripIds = [],
        Operands = new HashSet<(int, int)> { (1, 5), (1, 6) },
        Pages = [new VerifyPageRow(1, 2)],
        HmiElements = [new VerifyHmiElementRow(1, 1, 3)],
        HmiOperands = [new VerifyHmiOperandRow(1, 1, 6)],
        Dlus = [(0, 0), (1, 0), (2, 3), (3, 8)],
        Trends = [new VerifyTrendRow(1, 100, 2)],
        Signature = ProjectSignatureState.Verified,
    };

    [Fact]
    public void Verify_ConsistentProject_IsValidWithSummary()
    {
        var report = ProjectVerifier.Verify(Good());

        Assert.True(report.IsValid);
        Assert.True(report.Has(ProjectIssueCodes.VerifySummary));
    }

    private static ProjectVerifySnapshot WithElements(params VerifyLdrElementRow[] elements) => new()
    {
        Functions = Good().Functions,
        Strips = Good().Strips,
        Elements = elements,
        Bindings = [],
        Operands = Good().Operands,
        Dlus = Good().Dlus,
        Signature = ProjectSignatureState.Verified,
    };

    [Fact]
    public void Verify_TwoElementsInSameCell_ReportsPrj124()
    {
        var report = ProjectVerifier.Verify(WithElements(
            new VerifyLdrElementRow(100, 10, 200, 0, 4),
            new VerifyLdrElementRow(101, 10, 201, 0, 4)));

        Assert.True(report.Has(ProjectIssueCodes.VerifyElementOverlap));
        Assert.False(report.IsValid);
    }

    [Fact]
    public void Verify_WireOverlappingElementOrSameCellInOtherStrip_IsNotOverlap()
    {
        var report = ProjectVerifier.Verify(WithElements(
            new VerifyLdrElementRow(100, 10, 200, 0, 4),
            new VerifyLdrElementRow(101, 10, 100, 0, 4),
            new VerifyLdrElementRow(102, 11, 200, 0, 4),
            new VerifyLdrElementRow(103, 10, 200, -1, -1),
            new VerifyLdrElementRow(104, 10, 200, -1, -1)));

        Assert.False(report.Has(ProjectIssueCodes.VerifyElementOverlap));
    }

    private const int ContactNo = (int)VlxOpcode.ContactNo;
    private const int WireH = (int)VlxOpcode.WireHorizontal;
    private const int WireV = (int)VlxOpcode.WireVertical;

    [Fact]
    public void Verify_OrJunctionWithTightVerticalLine_HasNoPrj125()
    {
        // [INTENT AND RATIONALE]
        // Layout as in K9 and in the vlgen plan: two contacts one below the other, line 101 in the contact column (6) between rows 4 and 11.
        var report = ProjectVerifier.Verify(WithElements(
            new VerifyLdrElementRow(100, 10, ContactNo, 0, 4, 0, 0),
            new VerifyLdrElementRow(101, 10, ContactNo, 0, 11, 0, 0),
            new VerifyLdrElementRow(102, 10, WireV, 6, 4, 0, 7),
            new VerifyLdrElementRow(103, 10, WireH, 6, 4, 68, 0)));

        Assert.False(report.Has(ProjectIssueCodes.VerifyJunctionGap));
        Assert.False(report.Has(ProjectIssueCodes.VerifyElementOverlap));
        Assert.True(report.IsValid);
    }

    [Fact]
    public void Verify_VerticalLineThatTouchesNothing_ReportsPrj125AsWarning()
    {
        var report = ProjectVerifier.Verify(WithElements(
            new VerifyLdrElementRow(100, 10, ContactNo, 0, 4, 0, 0),
            new VerifyLdrElementRow(101, 10, ContactNo, 0, 11, 0, 0),
            new VerifyLdrElementRow(102, 10, WireV, 9, 4, 0, 7),
            new VerifyLdrElementRow(103, 10, WireH, 6, 4, 68, 0)));

        Assert.True(report.Has(ProjectIssueCodes.VerifyJunctionGap));
        Assert.True(report.IsValid);
        Assert.True(report.WarningCount > 0);
    }

    [Fact]
    public void Verify_StripWithoutVerticalLines_IsNotCheckedForJunctions()
    {
        var report = ProjectVerifier.Verify(WithElements(
            new VerifyLdrElementRow(100, 10, ContactNo, 0, 4, 0, 0),
            new VerifyLdrElementRow(103, 10, WireH, 6, 4, 68, 0)));

        Assert.False(report.Has(ProjectIssueCodes.VerifyJunctionGap));
    }

    [Fact]
    public void Verify_OrphanStrip_ReportsPrj110()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            Functions = Good().Functions,
            Strips = [.. Good().Strips, new VerifyStripRow(12, 99, 1, true)],
            Dlus = Good().Dlus,
            Signature = ProjectSignatureState.Verified,
        };

        var report = ProjectVerifier.Verify(snapshot);

        Assert.True(report.Has(ProjectIssueCodes.VerifyOrphans));
        Assert.False(report.IsValid);
    }

    [Fact]
    public void Verify_SequenceGap_ReportsPrj111()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            Functions = Good().Functions,
            Strips = [new VerifyStripRow(10, 1, 1, false), new VerifyStripRow(11, 1, 5, true)],
            Dlus = Good().Dlus,
            Signature = ProjectSignatureState.Verified,
        };

        Assert.True(ProjectVerifier.Verify(snapshot).Has(ProjectIssueCodes.VerifySequence));
    }

    [Fact]
    public void Verify_ReturnStripNotLast_ReportsPrj112()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            Functions = Good().Functions,
            Strips = [new VerifyStripRow(10, 1, 1, true), new VerifyStripRow(11, 1, 2, false)],
            Dlus = Good().Dlus,
            Signature = ProjectSignatureState.Verified,
        };

        Assert.True(ProjectVerifier.Verify(snapshot).Has(ProjectIssueCodes.VerifyReturnStrip));
    }

    [Fact]
    public void Verify_ModuleStartWithoutReturnStrip_IsValid()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            Functions = [.. Good().Functions, new VerifyFunctionRow(2, 2, 3, VerifyFunctionRow.ModuleStartType)],
            Strips = [.. Good().Strips, new VerifyStripRow(20, 2, 1, false), new VerifyStripRow(21, 2, 2, false)],
            Dlus = Good().Dlus,
            Signature = ProjectSignatureState.Verified,
        };

        Assert.False(ProjectVerifier.Verify(snapshot).Has(ProjectIssueCodes.VerifyReturnStrip));
    }

    [Fact]
    public void Verify_ModuleStartWithReturnStrip_ReportsPrj112()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            Functions = [.. Good().Functions, new VerifyFunctionRow(2, 2, 3, VerifyFunctionRow.ModuleStartType)],
            Strips = [.. Good().Strips, new VerifyStripRow(20, 2, 1, false), new VerifyStripRow(21, 2, 2, true)],
            Dlus = Good().Dlus,
            Signature = ProjectSignatureState.Verified,
        };

        Assert.True(ProjectVerifier.Verify(snapshot).Has(ProjectIssueCodes.VerifyReturnStrip));
    }

    [Fact]
    public void Verify_BindingWithoutOperand_ReportsPrj113()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            Functions = Good().Functions,
            Strips = Good().Strips,
            Elements = Good().Elements,
            Bindings = [new VerifyBindingRow(100, 1, 999)],
            Dlus = Good().Dlus,
            Signature = ProjectSignatureState.Verified,
        };

        Assert.True(ProjectVerifier.Verify(snapshot).Has(ProjectIssueCodes.VerifyOperandMissing));
    }

    [Fact]
    public void Verify_PageWithoutDlu_ReportsPrj114()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            Pages = [new VerifyPageRow(1, 50)],
            Dlus = [(0, 0)],
            Signature = ProjectSignatureState.Verified,
        };

        Assert.True(ProjectVerifier.Verify(snapshot).Has(ProjectIssueCodes.VerifyPageDlu));
    }

    [Fact]
    public void Verify_EmptyPageWithUncompiledDlu_DoesNotReportPrj114()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            Pages = [new VerifyPageRow(1, 2)],
            Dlus = [(0, 0), (1, 0), (2, -1)],
            Signature = ProjectSignatureState.Verified,
        };

        Assert.False(ProjectVerifier.Verify(snapshot).Has(ProjectIssueCodes.VerifyPageDlu));
    }

    [Fact]
    public void Verify_PageWithHmiElementAndUncompiledDlu_ReportsPrj114()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            Pages = [new VerifyPageRow(1, 2)],
            HmiElements = [new VerifyHmiElementRow(1, 1, 3)],
            Dlus = [(0, 0), (1, 0), (2, -1), (3, 8)],
            Signature = ProjectSignatureState.Verified,
        };

        var report = ProjectVerifier.Verify(snapshot);

        Assert.True(report.Has(ProjectIssueCodes.VerifyPageDlu));
        Assert.False(report.IsValid);
    }

    [Fact]
    public void Verify_HmiElementOnMissingPage_ReportsPrj115()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            HmiElements = [new VerifyHmiElementRow(1, 77, 3)],
            Dlus = [(0, 0), (1, 0), (2, 0), (3, 8)],
            Signature = ProjectSignatureState.Verified,
        };

        Assert.True(ProjectVerifier.Verify(snapshot).Has(ProjectIssueCodes.VerifyElementPage));
    }

    [Fact]
    public void Verify_HmiElementWithoutDlu_ReportsPrj116()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            Pages = [new VerifyPageRow(1, 2)],
            HmiElements = [new VerifyHmiElementRow(1, 1, 40)],
            Dlus = [(0, 0), (1, 0), (2, 3)],
            Signature = ProjectSignatureState.Verified,
        };

        Assert.True(ProjectVerifier.Verify(snapshot).Has(ProjectIssueCodes.VerifyElementDlu));
    }

    [Fact]
    public void Verify_DluCountMismatch_IsWarningOnly()
    {
        var snapshot = new ProjectVerifySnapshot { Dlus = [(0, 0), (5, 0)], Signature = ProjectSignatureState.Verified };

        var report = ProjectVerifier.Verify(snapshot);

        Assert.True(report.Has(ProjectIssueCodes.VerifyDluCount));
        Assert.True(report.IsValid);
        Assert.Equal(1, report.WarningCount);
    }

    [Fact]
    public void Verify_DuplicateGuid_ReportsPrj118()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            Pages = [new VerifyPageRow(1, 2)],
            HmiElements = [new VerifyHmiElementRow(1, 1, 2)],
            Dlus = [(0, 0), (1, 0), (2, 3)],
            Signature = ProjectSignatureState.Verified,
        };

        Assert.True(ProjectVerifier.Verify(snapshot).Has(ProjectIssueCodes.VerifyGuidDuplicate));
    }

    [Fact]
    public void Verify_FunctionWithoutDlu_ReportsPrj119()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            Functions = [new VerifyFunctionRow(1, 10, 11)],
            Dlus = [(0, 0)],
            Signature = ProjectSignatureState.Verified,
        };

        Assert.True(ProjectVerifier.Verify(snapshot).Has(ProjectIssueCodes.VerifyFunctionDlu));
    }

    [Fact]
    public void Verify_CallToMissingFunction_ReportsPrj120()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            Functions = Good().Functions,
            Strips = Good().Strips,
            Elements = [new VerifyLdrElementRow(100, 10, (int)VlxOpcode.CallSub)],
            Bindings = [new VerifyBindingRow(100, VlxOperandTypes.SubroutineCall, 99)],
            Operands = new HashSet<(int, int)> { (VlxOperandTypes.SubroutineCall, 99) },
            Dlus = Good().Dlus,
            Signature = ProjectSignatureState.Verified,
        };

        Assert.True(ProjectVerifier.Verify(snapshot).Has(ProjectIssueCodes.VerifyCallTarget));
    }

    [Fact]
    public void Verify_TrendHistoryOverLimit_IsWarning()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            Trends = [new VerifyTrendRow(1, 6000, 2)],
            Dlus = [(0, 0)],
            Signature = ProjectSignatureState.Verified,
        };

        var report = ProjectVerifier.Verify(snapshot);

        Assert.True(report.Has(ProjectIssueCodes.VerifyTrendHistory));
        Assert.True(report.IsValid);
    }

    [Fact]
    public void Verify_CustomTrendLimit_IsRespected()
    {
        var snapshot = new ProjectVerifySnapshot { Trends = [new VerifyTrendRow(1, 100, 2)], Signature = ProjectSignatureState.Verified };

        var report = ProjectVerifier.Verify(snapshot, "vlp", new ProjectVerifyOptions(TrendHistoryLimit: 150));

        Assert.True(report.Has(ProjectIssueCodes.VerifyTrendHistory));
    }

    private static ProjectVerifySnapshot TrendWithRunBit(int? runBit, params int[] settableBits) => new()
    {
        Trends = [new VerifyTrendRow(1, 100, 2, runBit)],
        SettableBits = new HashSet<int>(settableBits),
        Dlus = [(0, 0)],
        Signature = ProjectSignatureState.Verified,
    };

    [Fact]
    public void Verify_TrendRunBitNeverSet_ReportsPrj139AsWarning()
    {
        var report = ProjectVerifier.Verify(TrendWithRunBit(120, 121));

        Assert.True(report.Has(ProjectIssueCodes.VerifyTrendNeverRuns));
        Assert.True(report.IsValid);
    }

    [Fact]
    public void Verify_TrendRunBitSettable_HasNoPrj139()
    {
        var report = ProjectVerifier.Verify(TrendWithRunBit(120, 120));

        Assert.False(report.Has(ProjectIssueCodes.VerifyTrendNeverRuns));
    }

    [Fact]
    public void Verify_TrendWithoutRunBitData_SkipsPrj139()
    {
        var report = ProjectVerifier.Verify(TrendWithRunBit(null));

        Assert.False(report.Has(ProjectIssueCodes.VerifyTrendNeverRuns));
    }

    [Theory]
    [InlineData(ProjectSignatureState.Missing)]
    [InlineData(ProjectSignatureState.BadTimestamp)]
    [InlineData(ProjectSignatureState.Malformed)]
    [InlineData(ProjectSignatureState.CrcMismatch)]
    public void Verify_BadSignature_ReportsPrj122(ProjectSignatureState state)
    {
        var report = ProjectVerifier.Verify(new ProjectVerifySnapshot { Signature = state });

        Assert.True(report.Has(ProjectIssueCodes.VerifySignature));
        Assert.False(report.IsValid);
    }

    [Fact]
    public void Verify_ConsistentSignatureWithoutCrc_IsValidWithPrj123()
    {
        var report = ProjectVerifier.Verify(new ProjectVerifySnapshot { Signature = ProjectSignatureState.Consistent });

        Assert.True(report.IsValid);
        Assert.True(report.Has(ProjectIssueCodes.VerifySignatureUnchecked));
        Assert.False(report.Has(ProjectIssueCodes.VerifySignature));
    }

    private static readonly ProjectVerifyScope LegacyScope = new(
        DluRegistry: false,
        FunctionGuids: false,
        PageGuids: false,
        HmiElementGuids: false,
        SchemaDescription: "legacy (DatabaseVersion 28)");

    // Layout of an empty legacy project (V530): _Start with 5 rungs and no Return Strip, Main with a Return Strip at the end, one screen,
    // no DownloadDLUs and no GUID columns (value -1 as in the reader).
    private static ProjectVerifySnapshot Legacy() => new()
    {
        Functions = [new VerifyFunctionRow(1, -1, -1, VerifyFunctionRow.ModuleStartType), new VerifyFunctionRow(2, -1, -1, 2)],
        Strips =
        [
            new VerifyStripRow(1, 1, 1, false),
            new VerifyStripRow(2, 1, 2, false),
            new VerifyStripRow(21, 2, 1, false),
            new VerifyStripRow(22, 2, 2, true),
        ],
        Elements = [new VerifyLdrElementRow(1, 22, 602, 0, 5)],
        Operands = new HashSet<(int, int)>(),
        Pages = [new VerifyPageRow(1, -1)],
        HmiElements = [new VerifyHmiElementRow(1, 1, -1), new VerifyHmiElementRow(2, 1, -1)],
        Signature = ProjectSignatureState.Verified,
        Scope = LegacyScope,
    };

    [Fact]
    public void Verify_LegacySchema_IsValidAndReportsPrj126()
    {
        var report = ProjectVerifier.Verify(Legacy());

        Assert.True(report.IsValid);
        Assert.True(report.Has(ProjectIssueCodes.VerifySchemaLimited));
        Assert.True(report.Has(ProjectIssueCodes.VerifySummary));
        Assert.False(report.Has(ProjectIssueCodes.VerifyPageDlu));
        Assert.False(report.Has(ProjectIssueCodes.VerifyElementDlu));
        Assert.False(report.Has(ProjectIssueCodes.VerifyDluCount));
        Assert.False(report.Has(ProjectIssueCodes.VerifyGuidDuplicate));
        Assert.False(report.Has(ProjectIssueCodes.VerifyFunctionDlu));
    }

    [Fact]
    public void Verify_LegacySchema_StillChecksReturnStrip()
    {
        var snapshot = Legacy();
        snapshot = new ProjectVerifySnapshot
        {
            Functions = snapshot.Functions,
            Strips = [new VerifyStripRow(21, 2, 1, true), new VerifyStripRow(22, 2, 2, false)],
            Operands = snapshot.Operands,
            Signature = ProjectSignatureState.Verified,
            Scope = LegacyScope,
        };

        var report = ProjectVerifier.Verify(snapshot);

        Assert.True(report.Has(ProjectIssueCodes.VerifyReturnStrip));
        Assert.True(report.Has(ProjectIssueCodes.VerifySchemaLimited));
    }

    [Fact]
    public void Verify_LegacySchema_StillChecksElementPage()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            Pages = [new VerifyPageRow(1, -1)],
            HmiElements = [new VerifyHmiElementRow(1, 7, -1)],
            Signature = ProjectSignatureState.Verified,
            Scope = LegacyScope,
        };

        Assert.True(ProjectVerifier.Verify(snapshot).Has(ProjectIssueCodes.VerifyElementPage));
    }

    [Fact]
    public void Verify_DluRegistryWithoutFunctionGuids_SkipsOnlyPrj119()
    {
        var snapshot = new ProjectVerifySnapshot
        {
            Functions = [new VerifyFunctionRow(1, -1, -1)],
            Pages = [new VerifyPageRow(1, 9)],
            Dlus = [(0, 0)],
            Signature = ProjectSignatureState.Verified,
            Scope = new ProjectVerifyScope(FunctionGuids: false),
        };

        var report = ProjectVerifier.Verify(snapshot);

        Assert.False(report.Has(ProjectIssueCodes.VerifyFunctionDlu));
        Assert.True(report.Has(ProjectIssueCodes.VerifyPageDlu));
        Assert.True(report.Has(ProjectIssueCodes.VerifySchemaLimited));
    }

    [Fact]
    public void Verify_FullScope_HasNoPrj126()
    {
        Assert.False(ProjectVerifier.Verify(Good()).Has(ProjectIssueCodes.VerifySchemaLimited));
    }
}
