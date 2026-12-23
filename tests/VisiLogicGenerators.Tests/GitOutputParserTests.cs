using VisiLogicGenerators.Core.Git;

namespace VisiLogicGenerators.Tests;

public sealed class GitOutputParserTests
{
    [Fact]
    public void ParseTree_ReadsPathsWithSpacesAndPolishLetters()
    {
        var entries = GitOutputParser.ParseTree(
            "100644 blob 0123456789012345678901234567890123456789      12\tpod katalog/Zażółć.vlp\0"
            + "160000 commit 0123456789012345678901234567890123456789       -\tmodul\0");

        Assert.Equal(2, entries.Count);
        Assert.Equal(new GitTreeEntry("pod katalog/Zażółć.vlp", "blob", 12), entries[0]);
        Assert.Equal(new GitTreeEntry("modul", "commit", null), entries[1]);
    }

    [Theory]
    [InlineData("100644 blob abc 12 bez tabulatora\0")]
    [InlineData("100644 blob abc\tplik\0")]
    [InlineData("100644 blob abc x\tplik\0")]
    [InlineData("100644 blob abc 1\t\0")]
    public void ParseTree_CorruptRecord_Throws(string output)
    {
        var error = Assert.Throws<GitException>(() => GitOutputParser.ParseTree(output));

        Assert.Equal(GitIssueCodes.GitFailed, error.Code);
    }

    [Fact]
    public void ParseNameStatus_ReadsRenamesAndCopies()
    {
        var changes = GitOutputParser.ParseNameStatus(
            "M\0a b.vlp\0R087\0stary.vlp\0nowy ą.vlp\0C100\0x.json\0y.json\0D\0z.csv\0A\0n.xml\0");

        Assert.Equal(
            new[]
            {
                new GitFileChange(GitChangeKind.Modified, "a b.vlp", null),
                new GitFileChange(GitChangeKind.Renamed, "nowy ą.vlp", "stary.vlp"),
                new GitFileChange(GitChangeKind.Copied, "y.json", "x.json"),
                new GitFileChange(GitChangeKind.Deleted, "z.csv", null),
                new GitFileChange(GitChangeKind.Added, "n.xml", null),
            },
            changes);
    }

    [Fact]
    public void ParseNameStatus_Empty_ReturnsNothing() => Assert.Empty(GitOutputParser.ParseNameStatus(string.Empty));

    [Theory]
    [InlineData("M\0a.vlp")]
    [InlineData("M\0")]
    [InlineData("R087\0a.vlp\0")]
    [InlineData("Q\0a.vlp\0")]
    [InlineData("\0a.vlp\0")]
    public void ParseNameStatus_Corrupt_Throws(string output)
    {
        var error = Assert.Throws<GitException>(() => GitOutputParser.ParseNameStatus(output));

        Assert.Equal(GitIssueCodes.GitFailed, error.Code);
    }
}
