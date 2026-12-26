using System.Globalization;
using System.Text;
using Polyfills;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Operands;

namespace VisiLogicGenerators.Tests;

/// <summary>Parts written for .NET Framework 4.8: they must behave like the originals of .NET 10.</summary>
public sealed class CompatibilityLayerTests
{
    // Expected texts: ToString(CultureInfo.InvariantCulture) of .NET 10.
    [Theory]
    [InlineData(0f, "0")]
    [InlineData(-0f, "-0")]
    [InlineData(12.3f, "12.3")]
    [InlineData(1f / 3f, "0.33333334")]
    [InlineData(1364332.25f, "1364332.2")]
    [InlineData(1e8f, "100000000")]
    [InlineData(1e9f, "1E+09")]
    [InlineData(1.5e-5f, "1.5E-05")]
    [InlineData(float.NaN, "NaN")]
    [InlineData(float.MaxValue, "3.4028235E+38")]
    [InlineData(float.Epsilon, "1E-45")]
    public void RoundTripText_Float_HasFewestDigitsThatKeepTheValue(float value, string expected)
    {
        var text = RoundTripText.Format(value);

        Assert.Equal(expected, text);
        Assert.Equal(value, float.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(0d, "0")]
    [InlineData(-0d, "-0")]
    [InlineData(12.3d, "12.3")]
    [InlineData(-0.1d, "-0.1")]
    [InlineData(1d / 3d, "0.3333333333333333")]
    [InlineData(0.1d + 0.2d, "0.30000000000000004")]
    [InlineData(123456789012345680d, "1.2345678901234568E+17")]
    [InlineData(1e16d, "10000000000000000")]
    [InlineData(1e17d, "1E+17")]
    [InlineData(1.5e-4d, "0.00015")]
    [InlineData(1.5e-5d, "1.5E-05")]
    [InlineData(double.NegativeInfinity, "-Infinity")]
    [InlineData(double.MaxValue, "1.7976931348623157E+308")]
    [InlineData(double.Epsilon, "5E-324")]
    public void RoundTripText_Double_HasFewestDigitsThatKeepTheValue(double value, string expected)
    {
        var text = RoundTripText.Format(value);

        Assert.Equal(expected, text);
        Assert.Equal(value, double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void StringCreate_UsesTheGivenCulture()
    {
        var german = CultureInfo.GetCultureInfo("de-DE");

        Assert.Equal("1,5 [  7]", string.Create(german, $"{1.5} [{7,3}]"));
        Assert.Equal("1.50", string.Create(CultureInfo.InvariantCulture, $"{1.5:F2}"));
    }

    [Fact]
    public void AppendLine_UsesTheGivenCulture()
    {
        var text = new StringBuilder();

        text.AppendLine(CultureInfo.GetCultureInfo("de-DE"), $"{1.5}").AppendLine(CultureInfo.InvariantCulture, $"{1.5}");

        Assert.Equal("1,5\r\n1.5\r\n", text.ToString());
    }

    [Theory]
    [InlineData("Recipe 1~", true)]
    [InlineData("", true)]
    [InlineData(null, true)]
    [InlineData("Zażółć", false)]
    [InlineData("a\u0080", false)]
    public void AsciiIsValid_RejectsCharactersFrom128(string? text, bool expected) =>
        Assert.Equal(expected, Ascii.IsValid(text));

    [Theory]
    [InlineData("a, b ,c", new[] { "a", "b", "c" })]
    [InlineData(" , a,, ", new[] { "a" })]
    [InlineData("", new string[0])]
    public void SplitAndTrim_DropsEmptyAndBlankParts(string text, string[] expected) =>
        Assert.Equal(expected, text.SplitAndTrim(','));

    [Theory]
    [InlineData(@"C:\Tools", true)]
    [InlineData("c:/Tools", true)]
    [InlineData(@"\\server\share", true)]
    [InlineData(@"\\?\C:\Tools", true)]
    [InlineData(@"C:Tools", false)]
    [InlineData(@"\Tools", false)]
    [InlineData("Tools", false)]
    [InlineData("1:\\Tools", false)]
    [InlineData("", false)]
    [InlineData("C:\\To|ols", false)]
    public void IsPathFullyQualified_AcceptsOnlyRootedPathsWithDrive(string path, bool expected) =>
        Assert.Equal(expected, Path.IsPathFullyQualified(path));

    [Fact]
    public void ArrayRange_CopiesTheSelectedPart()
    {
        int[] numbers = [1, 2, 3, 4];

        Assert.Equal([2, 3], numbers[1..3]);
        Assert.Equal([4], numbers[^1..]);
        Assert.Empty(numbers[4..]);
        Assert.Throws<ArgumentOutOfRangeException>(() => numbers[3..5]);
    }

    [Fact]
    public async Task LimitedReadStream_StopsAsynchronousReadsAtTheLimit()
    {
        using var stream = new LimitedReadStream(new MemoryStream(new byte[20]), 10, "test");
        var buffer = new byte[8];

        Assert.Equal(8, await stream.ReadAsync(buffer, 0, buffer.Length, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidDataException>(() => stream.ReadAsync(buffer, 0, buffer.Length, CancellationToken.None));
    }

    [Fact]
    public void FindFiles_SkipsLongerExtensions()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "first.vlx"), string.Empty);
            File.WriteAllText(Path.Combine(directory, "SECOND.VLX"), string.Empty);
            File.WriteAllText(Path.Combine(directory, "old.vlxbak"), string.Empty);

            var names = VlxOperandScanner.FindFiles(directory).Select(Path.GetFileName);

            Assert.Equal(["first.vlx", "SECOND.VLX"], names);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
