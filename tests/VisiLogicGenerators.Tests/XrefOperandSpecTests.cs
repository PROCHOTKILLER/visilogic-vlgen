using VisiLogicGenerators.Core.Inspection.Xref;

namespace VisiLogicGenerators.Tests;

/// <summary>Parser of the operand query for the xref command.</summary>
public sealed class XrefOperandSpecTests
{
    [Theory]
    [InlineData("MB 257", "MB 257", 257, 257)]
    [InlineData("mb257", "MB 257", 257, 257)]
    [InlineData("  mi 10 - 14 ", "MI 10-14", 10, 14)]
    [InlineData("MI 10-14", "MI 10-14", 10, 14)]
    [InlineData("I 0", "I 0", 0, 0)]
    [InlineData("SDW 3", "SDW 3", 3, 3)]
    [InlineData("SF 7", "SF 7", 7, 7)]
    public void TryParse_ValidText_ReturnsCanonicalSpec(string text, string canonical, int from, int to)
    {
        var ok = XrefOperandSpec.TryParse(text, out var spec, out var error);

        Assert.True(ok);
        Assert.Null(error);
        Assert.NotNull(spec);
        Assert.Equal(canonical, spec.Text);
        Assert.Equal(from, spec.From);
        Assert.Equal(to, spec.To);
        Assert.Equal(to - from + 1, spec.Count);
    }

    [Fact]
    public void TryParse_MapsTypeNameToTypeCode()
    {
        Assert.True(XrefOperandSpec.TryParse("MB 1", out var mb, out _));
        Assert.True(XrefOperandSpec.TryParse("MI 1", out var mi, out _));
        Assert.True(XrefOperandSpec.TryParse("SF 1", out var sf, out _));
        Assert.NotNull(mb);
        Assert.NotNull(mi);
        Assert.NotNull(sf);

        Assert.Equal(1, mb.TypeCode);
        Assert.Equal("MB", mb.TypeName);
        Assert.Equal(3, mi.TypeCode);
        Assert.Equal(8, sf.TypeCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("XX 5")]
    [InlineData("37 5")]
    [InlineData("MB")]
    [InlineData("MB abc")]
    [InlineData("MB -5")]
    [InlineData("MB 5-")]
    [InlineData("MB 1-2-3")]
    [InlineData("MB 20-10")]
    [InlineData("MB 65536")]
    [InlineData("MB 0-8192")]
    public void TryParse_InvalidText_ReturnsErrorWithoutThrowing(string? text)
    {
        var ok = XrefOperandSpec.TryParse(text, out var spec, out var error);

        Assert.False(ok);
        Assert.Null(spec);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void TryParse_RangeOfMaxRange_IsAccepted()
    {
        Assert.True(XrefOperandSpec.TryParse("MB 0-8191", out var spec, out _));
        Assert.NotNull(spec);
        Assert.Equal(XrefOperandSpec.MaxRange, spec.Count);
    }
}
