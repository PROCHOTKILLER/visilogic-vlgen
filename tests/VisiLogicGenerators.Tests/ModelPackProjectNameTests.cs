using VisiLogicGenerators.Core.Projects.Scaffold;

namespace VisiLogicGenerators.Tests;

public sealed class ModelPackProjectNameTests
{
    private static ModelPackData Data(params ModelPackTableData[] tables) => new(tables);

    [Fact]
    public void Clear_EmptiesProjectNameRowOnly()
    {
        var table = new ModelPackTableData(
            "ProjectTable",
            new[] { "ID", "Name", "StringField", "LongField" },
            new List<object?[]>
            {
                new object?[] { 1, "ePTR_Version", "", 156 },
                new object?[] { 24, "ePTR_ProjectName", @"C:\Users\someone\Desktop\empty.vlp", 0 },
            });

        var cleared = ModelPackProjectName.Clear(Data(table));

        var rows = Assert.Single(cleared.Tables).Rows;
        Assert.Equal(string.Empty, rows[1][2]);
        Assert.Equal("ePTR_ProjectName", rows[1][1]);
        Assert.Equal(156, rows[0][3]);
        Assert.Equal(@"C:\Users\someone\Desktop\empty.vlp", table.Rows[1][2]);
    }

    [Fact]
    public void Clear_OtherTablesAndMissingColumns_Unchanged()
    {
        var other = new ModelPackTableData("Pages", new[] { "ID", "StringField" }, new List<object?[]> { new object?[] { 24, "x" } });
        var noValue = new ModelPackTableData("ProjectTable", new[] { "ID", "LongField" }, new List<object?[]> { new object?[] { 24, 1 } });

        var cleared = ModelPackProjectName.Clear(Data(other, noValue));

        Assert.Same(other, cleared.Tables[0]);
        Assert.Same(noValue, cleared.Tables[1]);
    }
}
