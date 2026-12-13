using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Projects.Scaffold;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Tests;

public sealed class EmptyProjectReportTests
{
    private static VerificationReport NoDatabase()
    {
        var report = new VerificationReport("x.vlp");
        report.Error(ProjectIssueCodes.VerifyNoDatabase, "Nie udało się odczytać bazy projektu.");
        return report;
    }

    [Fact]
    public void Adapt_IncompleteSchemaAndNoDatabase_ReplacesErrorWithWarning()
    {
        var adapted = ProjectSchemaRequirements.AdaptEmptyProjectReport(NoDatabase(), new[] { "Trends", "Curves" }, "V120-22-R2C");

        Assert.True(adapted.IsValid);
        var issue = Assert.Single(adapted.Issues);
        Assert.Equal(VerificationSeverity.Warning, issue.Severity);
        Assert.Equal(ProjectIssueCodes.VerificationUnavailable, issue.Code);
        Assert.Contains("V120-22-R2C", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Adapt_CompleteSchema_KeepsError()
    {
        var report = NoDatabase();
        var adapted = ProjectSchemaRequirements.AdaptEmptyProjectReport(report, Array.Empty<string>(), "V350-35-R34");

        Assert.Same(report, adapted);
        Assert.False(adapted.IsValid);
    }

    [Fact]
    public void Adapt_OtherErrors_KeepsReport()
    {
        var report = NoDatabase();
        report.Error(ProjectIssueCodes.VerifyOrphans, "Osierocone wiersze.");
        var adapted = ProjectSchemaRequirements.AdaptEmptyProjectReport(report, new[] { "Trends" }, "V120-22-R2C");

        Assert.Same(report, adapted);
        Assert.Equal(2, adapted.ErrorCount);
    }

    [Fact]
    public void Adapt_ValidReport_KeepsReport()
    {
        var report = new VerificationReport("x.vlp");
        report.Info(ProjectIssueCodes.VerifySummary, "OK");
        var adapted = ProjectSchemaRequirements.AdaptEmptyProjectReport(report, new[] { "Trends" }, "V130-33-RA22");

        Assert.Same(report, adapted);
    }
}
