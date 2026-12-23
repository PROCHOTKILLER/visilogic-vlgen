using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Diff;
using VisiLogicGenerators.Core.Git;
using VisiLogicGenerators.Core.Reporting;

namespace VisiLogicGenerators.Tests;

public sealed class GitDifferTests
{
    [Theory]
    [InlineData("a.vlp", FileDiffKind.Semantic)]
    [InlineData("a.VLX", FileDiffKind.Semantic)]
    [InlineData("a.vld", FileDiffKind.Semantic)]
    [InlineData("a.udb", FileDiffKind.Semantic)]
    [InlineData("a.json", FileDiffKind.Text)]
    [InlineData("a.Csv", FileDiffKind.Text)]
    [InlineData("a.xml", FileDiffKind.Text)]
    [InlineData("a.txt", FileDiffKind.Skipped)]
    public void KindOf_ByExtension(string path, FileDiffKind expected) => Assert.Equal(expected, GitDiffer.KindOf(path));

    [Fact]
    public void DiffTree_ReportsStatusKindAndCounts()
    {
        using var repository = new GitTestRepository();
        repository.Write("dane/a b.json", "1\n2\n");
        repository.Write("usuniety.csv", "x\n");
        repository.Write("notatka.txt", "x\n");
        repository.Commit("one");

        repository.Write("dane/a b.json", "1\ntrzy\n4\n");
        repository.Write("notatka.txt", "y\n");
        File.Delete(Path.Combine(repository.Root, "usuniety.csv"));
        repository.Write("nowy.xml", "<a/>\n");
        repository.Run("add", "nowy.xml");

        var diff = GitDiffer.DiffTree(GitClient.Create(), new VisiLogicDatabaseOptions(), repository.Root, "HEAD", DiffSections.All);

        Assert.Equal("HEAD", diff.Reference);
        Assert.Equal(4, diff.Files.Count);

        var changed = Assert.Single(diff.Files, f => f.Path == "dane/a b.json");
        Assert.Equal("modified", changed.Status);
        Assert.Equal("text", changed.Kind);
        Assert.Equal(2, changed.Counts!["linesAdded"]);
        Assert.Equal(1, changed.Counts["linesRemoved"]);
        Assert.Equal("HEAD:dane/a b.json", changed.TextDiff!.Base);
        Assert.Null(changed.Error);

        Assert.Equal("deleted", Assert.Single(diff.Files, f => f.Path == "usuniety.csv").Status);
        Assert.Equal("added", Assert.Single(diff.Files, f => f.Path == "nowy.xml").Status);
        Assert.Equal("skipped", Assert.Single(diff.Files, f => f.Path == "notatka.txt").Kind);

        var issue = Assert.Single(diff.Issues);
        Assert.Equal(GitIssueCodes.FileSkipped, issue.Code);
        Assert.Equal(ToolIssueSeverity.Info, issue.Severity);
    }

    [Fact]
    public void DiffTree_RenamedFile_ComparesWithOldPath()
    {
        using var repository = new GitTestRepository();
        repository.Write("stary.json", "1\n2\n3\n4\n5\n6\n7\n8\n");
        repository.Commit("one");
        repository.Run("mv", "stary.json", "nowy.json");

        var diff = GitDiffer.DiffTree(GitClient.Create(), new VisiLogicDatabaseOptions(), repository.Root, "HEAD", DiffSections.All);

        var file = Assert.Single(diff.Files);
        Assert.Equal("renamed", file.Status);
        Assert.Equal("stary.json", file.OldPath);
        Assert.Equal("nowy.json", file.Path);
        Assert.Equal(0, file.Counts!["linesAdded"]);
    }

    [Fact]
    public void DiffFile_Text_ComparesWithTheCommit()
    {
        using var repository = new GitTestRepository();
        var path = repository.Write("pod/a.csv", "a;1\n");
        repository.Commit("one");
        repository.Write("pod/a.csv", "a;2\n");

        var diff = GitDiffer.DiffFile(GitClient.Create(), new VisiLogicDatabaseOptions(), path, "HEAD", DiffSections.All);

        Assert.Equal(FileDiffKind.Text, diff.Kind);
        Assert.Null(diff.Diff);
        Assert.Equal("HEAD:pod/a.csv", diff.TextDiff!.Base);
        Assert.Equal(1, diff.TextDiff.LinesAdded);
        Assert.Equal(1, diff.TextDiff.LinesRemoved);
        Assert.Equal(40, diff.Commit.Length);
    }

    [Fact]
    public void DiffFile_UnsupportedType_Throws() =>
        Assert.Throws<InvalidDataException>(
            () => GitDiffer.DiffFile(GitClient.Create(), new VisiLogicDatabaseOptions(), "a.txt", "HEAD", DiffSections.All));
}
