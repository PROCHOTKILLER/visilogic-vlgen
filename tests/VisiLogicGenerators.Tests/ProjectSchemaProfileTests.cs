using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Projects.Scaffold;
using VisiLogicGenerators.Core.Verification;
using static VisiLogicGenerators.Tests.ScaffoldTestData;

namespace VisiLogicGenerators.Tests;

public sealed class ProjectSchemaProfileTests
{
    // Legacy family schema excerpt (DatabaseVersion 28): without DownloadDLUs, RiseFallTbl, Trends and GUID columns.
    private static readonly (string Table, string Column)[] LegacyColumns =
    [
        ("LdrFunctions", "FuncID"),
        ("LdrFunctions", "FunctionType"),
        ("LdrStrips", "StripID"),
        ("Pages", "Id"),
        ("Pages", "Description"),
        ("HMI_Elements", "ID"),
        ("HMI_Elements", "DisplayID"),
        ("HMI_Operands", "ElementID"),
        ("ProjectTable", "ID"),
        ("ProjectTable", "LongField"),
    ];

    private static readonly (string Table, string Column)[] CurrentColumns =
    [
        .. LegacyColumns,
        ("LdrFunctions", "Guid"),
        ("LdrFunctions", "DataGuid"),
        ("Pages", "GUID"),
        ("HMI_Elements", "GUID"),
        ("DownloadDLUs", "Guid"),
        ("DownloadDLUs", "TopicType"),
        ("RiseFallTbl", "StripID"),
        ("Trends", "TrendID"),
        ("Curves", "CurveID"),
    ];

    [Theory]
    [InlineData(28, ProjectSchemaFamily.Legacy)]
    [InlineData(313, ProjectSchemaFamily.Compact)]
    [InlineData(154, ProjectSchemaFamily.Current)]
    [InlineData(156, ProjectSchemaFamily.Current)]
    [InlineData(200, ProjectSchemaFamily.Unknown)]
    [InlineData(null, ProjectSchemaFamily.Unknown)]
    public void Create_ClassifiesFamilyByDatabaseVersion(int? version, ProjectSchemaFamily expected)
    {
        Assert.Equal(expected, ProjectSchemaProfile.Create(version, CurrentColumns).Family);
    }

    [Fact]
    public void Create_LegacyColumns_HasNoRegistryNorGuids()
    {
        var profile = ProjectSchemaProfile.Create(28, LegacyColumns);

        Assert.False(profile.HasDluRegistry);
        Assert.False(profile.HasFunctionGuids);
        Assert.False(profile.HasPageGuids);
        Assert.False(profile.HasHmiElementGuids);
        Assert.False(profile.HasRiseFall);
        Assert.False(profile.HasTrends);
        Assert.True(profile.HasHmi);
        Assert.Equal("legacy (DatabaseVersion 28)", profile.Describe());
    }

    [Fact]
    public void Create_CurrentColumns_HasEveryFeature()
    {
        var profile = ProjectSchemaProfile.Create(156, CurrentColumns);

        Assert.True(profile.HasDluRegistry);
        Assert.True(profile.HasFunctionGuids);
        Assert.True(profile.HasPageGuids);
        Assert.True(profile.HasHmiElementGuids);
        Assert.True(profile.HasRiseFall);
        Assert.True(profile.HasTrends);
    }

    [Fact]
    public void HasColumn_IgnoresCase()
    {
        var profile = ProjectSchemaProfile.Create(156, CurrentColumns);

        Assert.True(profile.HasColumn("downloaddlus", "GUID"));
        Assert.True(profile.HasTable("PAGES"));
        Assert.False(profile.HasColumn("Pages", "PaletteID"));
        Assert.Empty(profile.ColumnsOf("Brak"));
    }

    [Fact]
    public void ScopeFromProfile_Legacy_IsLimited()
    {
        var scope = ProjectVerifyScope.FromProfile(ProjectSchemaProfile.Create(28, LegacyColumns));

        Assert.True(scope.IsLimited);
        Assert.False(scope.DluRegistry);
        Assert.Equal("legacy (DatabaseVersion 28)", scope.SchemaDescription);
    }

    [Fact]
    public void ScopeFromProfile_Current_IsFull()
    {
        Assert.False(ProjectVerifyScope.FromProfile(ProjectSchemaProfile.Create(156, CurrentColumns)).IsLimited);
    }

    [Fact]
    public void FindMissing_Profile_MatchesModelPackOverload()
    {
        var schema = FullRequirementsSchema();
        var profile = ProjectSchemaProfile.FromModelPack(schema, 156);

        Assert.Empty(ProjectSchemaRequirements.FindMissing(profile));
    }

    [Fact]
    public void FindMissing_LegacyProfile_UsesLegacyRequirements()
    {
        // [INTENT AND RATIONALE]
        // The legacy family has its own requirement list: the DLU registry, GUIDs, edges and trends are not required (the writer skips them,
        // the planner blocks them with PRJ042), but ladder columns from the legacy list are still reported when missing.
        var missing = ProjectSchemaRequirements.FindMissing(ProjectSchemaProfile.Create(28, LegacyColumns));

        Assert.DoesNotContain("DownloadDLUs", missing);
        Assert.DoesNotContain("RiseFallTbl", missing);
        Assert.DoesNotContain("LdrFunctions.Guid", missing);
        Assert.DoesNotContain("Pages.GUID", missing);
        Assert.Contains("LdrFunctions.FuncName", missing);
    }

    [Fact]
    public void FindMissing_LegacyColumnsWithoutLegacyVersion_ListsRegistryAndGuidColumns()
    {
        // [INTENT AND RATIONALE]
        // The same schema excerpt without a legacy family version is checked against the full list, so missing registry and GUIDs are reported.
        var missing = ProjectSchemaRequirements.FindMissing(ProjectSchemaProfile.Create(156, LegacyColumns));

        Assert.Contains("DownloadDLUs", missing);
        Assert.Contains("LdrFunctions.Guid", missing);
        Assert.Contains("Pages.GUID", missing);
    }
}
