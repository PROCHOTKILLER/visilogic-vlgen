using VisiLogicGenerators.Core.Projects.Scaffold;
using static VisiLogicGenerators.Tests.ScaffoldTestData;

namespace VisiLogicGenerators.Tests;

public sealed class ProjectSchemaRequirementsTests
{
    [Fact]
    public void FindMissing_FullSchema_ReturnsEmpty()
    {
        Assert.Empty(ProjectSchemaRequirements.FindMissing(FullRequirementsSchema()));
    }

    [Fact]
    public void FindMissing_EmptySchema_ListsEveryRequiredTable()
    {
        var missing = ProjectSchemaRequirements.FindMissing(Schema());

        Assert.Contains("LdrFunctions", missing);
        Assert.Contains("ProjectTable", missing);
        Assert.DoesNotContain(missing, m => m.Contains('.', StringComparison.Ordinal));
    }

    [Fact]
    public void FindMissing_MissingColumn_IsReportedAsTableDotColumn()
    {
        var schema = FullRequirementsSchema();
        var tables = schema.Tables
            .Select(t => t.Name == "LdrFunctions"
                ? t with { Columns = t.Columns.Where(c => c.Name != "VscrlPos").ToList() }
                : t)
            .ToList();

        var missing = ProjectSchemaRequirements.FindMissing(new ModelPackSchema(tables, []));

        Assert.Equal(new[] { "LdrFunctions.VscrlPos" }, missing);
    }

    [Fact]
    public void FindMissing_IgnoresCaseOfNames()
    {
        var schema = FullRequirementsSchema();
        var tables = schema.Tables
            .Select(t => t with { Name = t.Name.ToUpperInvariant(), Columns = t.Columns.Select(c => c with { Name = c.Name.ToLowerInvariant() }).ToList() })
            .ToList();

        Assert.Empty(ProjectSchemaRequirements.FindMissing(new ModelPackSchema(tables, [])));
    }
}
