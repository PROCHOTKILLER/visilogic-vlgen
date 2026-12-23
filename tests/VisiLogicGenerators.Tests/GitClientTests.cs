using VisiLogicGenerators.Core.Git;

namespace VisiLogicGenerators.Tests;

public sealed class GitClientTests
{
    private const string FilePath = "pod katalog/Projekt ąę.json";

    [Theory]
    [InlineData("")]
    [InlineData("-x")]
    [InlineData("--output=x")]
    [InlineData("HEAD:plik")]
    [InlineData("HEAD\nmain")]
    public void ValidateRef_Rejected(string reference)
    {
        var error = Assert.Throws<GitException>(() => GitClient.ValidateRef(reference));

        Assert.Equal(GitIssueCodes.UnknownRef, error.Code);
    }

    [Theory]
    [InlineData("HEAD")]
    [InlineData("HEAD~1")]
    [InlineData("feature/x")]
    public void ValidateRef_Accepted(string reference) => GitClient.ValidateRef(reference);

    [Fact]
    public void FindExecutable_IgnoresRelativeEntries()
    {
        using var folder = new GitTestRepository(initialize: false);
        var executable = folder.Write("bin/git.exe", string.Empty);
        var directory = Path.GetDirectoryName(executable)!;

        Assert.Equal(Path.Combine(directory, "git.exe"), GitClient.FindExecutable("relative;.;\"" + directory + "\""));
        Assert.Null(GitClient.FindExecutable("relative;.;bin"));
        Assert.Null(GitClient.FindExecutable(null));
    }

    [Fact]
    public void GitBaseFile_ReturnsCommittedContentAndCleansUp()
    {
        using var repository = new GitTestRepository();
        var original = "{\r\n  \"nazwa\": \"zażółć\"\r\n}\n"u8.ToArray();
        var file = repository.Write(FilePath, original);
        repository.Commit("one");
        repository.Write(FilePath, "{}\n");
        repository.Commit("two");

        string temporary;
        using (var baseFile = GitBaseFile.Open(GitClient.Create(), file, "HEAD~1"))
        {
            temporary = baseFile.TempPath;

            Assert.Equal(original, File.ReadAllBytes(temporary));
            Assert.Equal(FilePath, baseFile.RepoPath);
            Assert.Equal("HEAD~1:" + FilePath, baseFile.DisplayName);
            Assert.Equal(".json", Path.GetExtension(temporary));
        }

        Assert.False(Directory.Exists(Path.GetDirectoryName(temporary)));
    }

    [Fact]
    public void ResolveCommit_OutsideRepository_ReportsGit002()
    {
        using var folder = new GitTestRepository(initialize: false);

        var error = Assert.Throws<GitException>(() => GitClient.Create().ResolveCommit(folder.Root, "HEAD"));

        Assert.Equal(GitIssueCodes.NotARepository, error.Code);
    }

    [Fact]
    public void ResolveCommit_UnknownReference_ReportsGit003()
    {
        using var repository = new GitTestRepository();
        repository.Write("a.json", "{}\n");
        repository.Commit("one");

        var error = Assert.Throws<GitException>(() => GitClient.Create().ResolveCommit(repository.Root, "nie-ma"));

        Assert.Equal(GitIssueCodes.UnknownRef, error.Code);
    }

    [Fact]
    public void GitBaseFile_UntrackedFile_ReportsGit004()
    {
        using var repository = new GitTestRepository();
        repository.Write("a.json", "{}\n");
        repository.Commit("one");
        var untracked = repository.Write("b.json", "{}\n");

        var error = Assert.Throws<GitException>(() => GitBaseFile.Open(GitClient.Create(), untracked, "HEAD"));

        Assert.Equal(GitIssueCodes.FileNotInRef, error.Code);
    }
}
