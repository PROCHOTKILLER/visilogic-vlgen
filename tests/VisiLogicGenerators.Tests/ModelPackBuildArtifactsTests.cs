using VisiLogicGenerators.Core.Projects.Scaffold;

namespace VisiLogicGenerators.Tests;

public sealed class ModelPackBuildArtifactsTests
{
    private static ModelPackData Data(params ModelPackTableData[] tables) => new(tables);

    private static ModelPackTableData Dlus(params object?[][] rows) =>
        new("DownloadDLUs", new[] { "Guid", "TopicType", "DLU_Data", "TemplateGuid" }, rows.ToList());

    [Fact]
    public void Strip_RemovesEventsAndNonTemplateDlus()
    {
        var events = new ModelPackTableData(
            "Events",
            new[] { "ID", "Source", "Msg", "EventDate" },
            new List<object?[]>
            {
                new object?[] { 1, 1, "Compiling Module: ! Main Module, Subroutine _Start ...", "2026-12-13T15:50:21" },
                new object?[] { 2, 1, "Compiling Module: ! Main Module, Subroutine ! Main Routine ...", "2026-12-13T15:50:21" },
            });
        var dlus = Dlus(
            new object?[] { 0, 1, "AAA=", true },
            new object?[] { 14, -1, null, true },
            new object?[] { 15, 21, "AAA=", false },
            new object?[] { 16, 34, "AAA=", false });

        var result = ModelPackBuildArtifacts.Strip(Data(events, dlus));

        Assert.Equal(2, result.RemovedEvents);
        Assert.Equal(2, result.RemovedDlus);
        Assert.Empty(result.Data.Tables[0].Rows);
        Assert.Equal(new object?[] { 0, 14 }, result.Data.Tables[1].Rows.Select(r => r[0]).ToArray());
        Assert.Equal(4, dlus.Rows.Count);
    }

    [Fact]
    public void Strip_TemplateOnlyData_IsUnchanged()
    {
        var dlus = Dlus(new object?[] { 0, -1, null, true }, new object?[] { 1, -1, null, true });
        var events = new ModelPackTableData("Events", new[] { "ID", "Msg" }, new List<object?[]>());
        var other = new ModelPackTableData("Pages", new[] { "ID", "GUID" }, new List<object?[]> { new object?[] { 1, 2 } });

        var result = ModelPackBuildArtifacts.Strip(Data(dlus, events, other));

        Assert.Equal(0, result.RemovedEvents);
        Assert.Equal(0, result.RemovedDlus);
        Assert.Same(dlus, result.Data.Tables[0]);
        Assert.Same(events, result.Data.Tables[1]);
        Assert.Same(other, result.Data.Tables[2]);
    }

    [Fact]
    public void Strip_KeepsRowsWithoutExplicitFalse()
    {
        var dlus = Dlus(new object?[] { 0, 1, null, null }, new object?[] { 1, 1, null, 0 }, new object?[] { 2, 1, null, "x" });
        var noFlag = new ModelPackTableData("DownloadDLUs", new[] { "Guid", "TopicType" }, new List<object?[]> { new object?[] { 15, 21 } });

        var withFlag = ModelPackBuildArtifacts.Strip(Data(dlus));
        var withoutFlag = ModelPackBuildArtifacts.Strip(Data(noFlag));

        Assert.Equal(new object?[] { 0, 2 }, withFlag.Data.Tables[0].Rows.Select(r => r[0]).ToArray());
        Assert.Same(noFlag, withoutFlag.Data.Tables[0]);
    }

    [Fact]
    public void Strip_IsIdempotent()
    {
        var dlus = Dlus(new object?[] { 0, 1, "AAA=", true }, new object?[] { 15, 21, "AAA=", false });

        var once = ModelPackBuildArtifacts.Strip(Data(dlus)).Data;
        var twice = ModelPackBuildArtifacts.Strip(once);

        Assert.Equal(0, twice.RemovedDlus);
        Assert.Same(once.Tables[0], twice.Data.Tables[0]);
    }
}
