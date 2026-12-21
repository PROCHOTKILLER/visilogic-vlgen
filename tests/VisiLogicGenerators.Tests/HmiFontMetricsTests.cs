using System.Buffers.Binary;
using VisiLogicGenerators.Core.HmiDisplays;

namespace VisiLogicGenerators.Tests;

public sealed class HmiFontMetricsTests
{
    internal static byte[] Header(int height, int width, IReadOnlyDictionary<byte, int>? overrides = null)
    {
        var header = new byte[HmiFontMetrics.MinimumLength];
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(2, 2), (short)height);
        for (var code = 0; code < 256; code++)
        {
            var value = overrides is not null && overrides.TryGetValue((byte)code, out var custom) ? custom : width;
            BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(8 + (8 * code) + 2, 2), (short)value);
        }

        return header;
    }

    [Fact]
    public void Parse_ValidHeader_ReadsHeightAndWidths()
    {
        var metrics = HmiFontMetrics.Parse(Header(10, 6, new Dictionary<byte, int> { [(byte)'i'] = 2 }));

        Assert.NotNull(metrics);
        Assert.Equal(10, metrics!.Height);
        Assert.Equal(6, metrics.WidthOf((byte)'A'));
        Assert.Equal(2, metrics.WidthOf((byte)'i'));
    }

    [Fact]
    public void Measure_SumsWidthsOfCharacters()
    {
        var metrics = HmiFontMetrics.Parse(Header(10, 6, new Dictionary<byte, int> { [(byte)'i'] = 2 }))!;

        Assert.Equal(0, metrics.Measure(string.Empty));
        Assert.Equal(18, metrics.Measure("ABC"));
        Assert.Equal(14, metrics.Measure("AiA"));
    }

    [Fact]
    public void Measure_PolishLetter_UsesSingleByteCp1250()
    {
        // 0xB9 to "ą" w CP1250: jeden bajt, więc jedna szerokość znaku.
        var metrics = HmiFontMetrics.Parse(Header(10, 6, new Dictionary<byte, int> { [0xB9] = 7 }))!;

        Assert.Equal(7, metrics.Measure("\u0105"));
    }

    [Fact]
    public void Parse_TooShortHeader_ReturnsNull()
    {
        Assert.Null(HmiFontMetrics.Parse(new byte[HmiFontMetrics.MinimumLength - 1]));
    }
}
