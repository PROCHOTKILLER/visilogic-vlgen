using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Tests;

/// <summary>The <c>rungExpect</c> rung guard (stripId and fingerprint) in the ladder manifest and in the planner, without Jet.</summary>
public sealed class RungExpectTests
{
    private const string Rung1 = "{\"number\":1,\"comment\":\"Pompa\"}";

    private static readonly SnapshotElement[] FirstRungElements =
    [
        new SnapshotElement(100, 10, 200, 0, 4, 6, 1, 0),
        new SnapshotElement(101, 10, 100, 6, 4, 68, 1, 3),
        new SnapshotElement(102, 10, 204, 74, 4, 6, 1, 0),
    ];

    private static ProjectSnapshot Snapshot(int contactAddress = 20) => new()
    {
        WrittenOperands = new HashSet<(int Type, int Address)> { (1, 22) },
        MaxStripId = 100,
        MaxElementId = 500,
        MaxRiseFallId = 10,
        MaxFuncId = 7,
        MaxHmiElementId = 300,
        MaxPageId = 4,
        MaxTrendId = 2,
        MaxGuid = 1000,
        Pt58Length = 24,
        Functions = [new SnapshotFunction(1, "_Start", 1), new SnapshotFunction(3, "Sterowanie", 3)],
        Strips =
        [
            new SnapshotStrip(10, 3, 1, false, "Pompa", string.Empty, 1),
            new SnapshotStrip(12, 3, 2, true, string.Empty, string.Empty, 1),
        ],
        Elements = FirstRungElements,
        Bindings = [new SnapshotBinding(100, 1, contactAddress, 1, 0), new SnapshotBinding(102, 1, 22, 0, 1)],
    };

    private static string ActualFingerprint() => RungFingerprint.Compute(
    [
        new FingerprintElement(200, 0, 4, 6, 1, 0, [new FingerprintPin(1, 0, "1:20")]),
        new FingerprintElement(100, 6, 4, 68, 1, 3, []),
        new FingerprintElement(204, 74, 4, 6, 1, 0, [new FingerprintPin(0, 1, "1:22")]),
    ]);

    private static string Json(string rungExpect) =>
        "{\"ladder\":[{\"subroutine\":\"Sterowanie\",\"operations\":[{\"op\":\"comment\",\"rung\":" + Rung1
        + ",\"text\":\"Nowy\",\"rungExpect\":" + rungExpect + "}]}]}";

    private static ProjectPlan Plan(string rungExpect, ProjectSnapshot? snapshot = null) =>
        ProjectPlanner.Plan(ProjectManifest.Parse(Json(rungExpect)).Resolve(AppContext.BaseDirectory), snapshot ?? Snapshot());

    [Fact]
    public void Plan_MatchingStripIdAndFingerprint_AcceptsPlan()
    {
        var plan = Plan("{\"stripId\":10,\"fingerprint\":\"" + ActualFingerprint() + "\"}");

        Assert.False(plan.HasErrors);
        Assert.DoesNotContain(plan.Issues, i => i.Code == ProjectIssueCodes.RungExpectMismatch);
    }

    [Fact]
    public void Plan_OnlyStripId_IsEnough()
    {
        Assert.False(Plan("{\"stripId\":10}").HasErrors);
    }

    [Fact]
    public void Plan_WrongStripId_ReportsPrj043()
    {
        var plan = Plan("{\"stripId\":11}");

        Assert.True(plan.HasErrors);
        Assert.Contains(plan.Issues, i => i.Code == ProjectIssueCodes.RungExpectMismatch && i.Severity == ToolIssueSeverity.Error);
    }

    [Fact]
    public void Plan_FingerprintOfChangedRung_ReportsPrj043()
    {
        var plan = Plan("{\"fingerprint\":\"" + ActualFingerprint() + "\"}", Snapshot(contactAddress: 21));

        Assert.True(plan.HasErrors);
        Assert.Contains(plan.Issues, i => i.Code == ProjectIssueCodes.RungExpectMismatch);
    }

    [Fact]
    public void Plan_FingerprintUppercaseInManifest_IsNormalized()
    {
        var upper = "fp1:" + ActualFingerprint()[4..].ToUpperInvariant();

        Assert.False(Plan("{\"fingerprint\":\"" + upper + "\"}").HasErrors);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"stripId\":0}")]
    [InlineData("{\"fingerprint\":\"abc\"}")]
    [InlineData("{\"fingerprint\":\"fp1:xyz\"}")]
    public void Resolve_InvalidRungExpect_IsManifestError(string rungExpect)
    {
        Assert.Throws<DefinitionException>(() => ProjectManifest.Parse(Json(rungExpect)).Resolve(AppContext.BaseDirectory));
    }

    [Fact]
    public void Resolve_RungExpectOnInsert_IsManifestError()
    {
        var json = "{\"ladder\":[{\"subroutine\":\"Sterowanie\",\"operations\":[{\"op\":\"insert\",\"after\":" + Rung1
            + ",\"rungExpect\":{\"stripId\":10}}]}]}";

        Assert.Throws<DefinitionException>(() => ProjectManifest.Parse(json).Resolve(AppContext.BaseDirectory));
    }
}
