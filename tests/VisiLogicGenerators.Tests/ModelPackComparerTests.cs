using VisiLogicGenerators.Core.Projects.Scaffold;
using static VisiLogicGenerators.Tests.ScaffoldTestData;

namespace VisiLogicGenerators.Tests;

public sealed class ModelPackComparerTests
{
    private static ModelPack Sample(long seed = 1, int secondValue = 20, bool extraRow = false, bool withDescription = true)
    {
        var table = new ModelPackTable(
            "Dane",
            [
                Column("Id", TypeInteger, nullable: false, autoincrement: true, seed: seed, increment: 1),
                Column("Wartosc", TypeInteger),
                Column("Opis", TypeVarWChar),
            ],
            [new ModelPackIndex("PrimaryKey", true, true, 0, [new ModelPackIndexColumn("Id", false)])],
            []);
        var schemaTable = withDescription ? table : table with { Columns = table.Columns.Take(2).ToList() };

        List<object?[]> rows = [[1, 10, "a"], [2, secondValue, "b"]];
        if (extraRow)
        {
            rows.Add([3, 30, "c"]);
        }

        var columns = schemaTable.Columns.Select(c => c.Name).ToList();
        var data = rows.Select(r => r.Take(columns.Count).ToArray()).ToList();
        return Pack(schema: Schema(schemaTable), data: new ModelPackData([new ModelPackTableData("Dane", columns, data)]));
    }

    [Fact]
    public void Compare_IdenticalPacks_ReturnsNoDifferences()
    {
        Assert.Empty(ModelPackComparer.Compare(Sample(), Sample()));
    }

    [Fact]
    public void Compare_IgnoresHeaderDifferences()
    {
        var other = Sample() with { SourceFileName = "inny.vlp", ImportedAtUtc = DateTime.UtcNow, VlgenVersion = "x" };

        Assert.Empty(ModelPackComparer.Compare(Sample(), other));
    }

    [Fact]
    public void Compare_DifferentCellValue_ReportsRowAndColumn()
    {
        var differences = ModelPackComparer.Compare(Sample(), Sample(secondValue: 99));

        var single = Assert.Single(differences);
        Assert.Contains("Dane", single, StringComparison.Ordinal);
        Assert.Contains("Wartosc", single, StringComparison.Ordinal);
    }

    [Fact]
    public void Compare_DifferentSeed_ReportsSchemaDifference()
    {
        var differences = ModelPackComparer.Compare(Sample(seed: 1), Sample(seed: 500));

        Assert.Contains(differences, d => d.Contains("Seed", StringComparison.Ordinal));
    }

    [Fact]
    public void Compare_MissingColumn_ReportsColumnAndDataDifference()
    {
        var differences = ModelPackComparer.Compare(Sample(), Sample(withDescription: false));

        Assert.Contains(differences, d => d.Contains("Opis", StringComparison.Ordinal));
        Assert.Contains(differences, d => d.StartsWith("dane:", StringComparison.Ordinal));
    }

    [Fact]
    public void Compare_DifferentRowCount_ReportsRowCount()
    {
        var differences = ModelPackComparer.Compare(Sample(), Sample(extraRow: true));

        Assert.Contains(differences, d => d.Contains("liczba wierszy", StringComparison.Ordinal));
    }

    [Fact]
    public void Compare_RowOrderDoesNotMatter()
    {
        var reversed = Sample();
        var table = reversed.Data.Tables[0];
        reversed = reversed with { Data = new ModelPackData([table with { Rows = table.Rows.Reverse().ToList() }]) };

        Assert.Empty(ModelPackComparer.Compare(Sample(), reversed));
    }

    [Fact]
    public void Compare_LimitsReportedDifferences()
    {
        var left = Pack(schema: Schema(Table("A", "X")), data: new ModelPackData([new ModelPackTableData("A", ["X"], Enumerable.Range(0, 50).Select(i => new object?[] { i }).ToList())]));
        var right = Pack(schema: Schema(Table("A", "X")), data: new ModelPackData([new ModelPackTableData("A", ["X"], Enumerable.Range(0, 50).Select(i => new object?[] { i + 1000 }).ToList())]));

        var differences = ModelPackComparer.Compare(left, right, maxDifferences: 5);

        Assert.True(differences.Count <= 6);
        Assert.NotEmpty(differences);
    }
}
