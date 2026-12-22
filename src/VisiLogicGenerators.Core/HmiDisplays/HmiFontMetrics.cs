using System.Buffers.Binary;
using System.Text;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <summary>
/// Project font metrics read from <c>tblFonts.FontHeader</c>: cell height and the width of every CP1250 character.
/// A pure class without database access.
/// </summary>
/// <remarks>
/// [ALGORITHM AND MATH]
/// <c>FontHeader</c> layout: an 8-byte header (int16 little-endian at offset 2 = cell height), followed by 256 entries
/// of 8 bytes {int16 height, int16 width, int32 data offset}. The width of the character with CP1250 code <c>ch</c> is the int16 at offset
/// <c>8 + 8 * ch + 2</c>, and the text width is the sum of the widths of its CP1250 bytes.
/// </remarks>
public sealed class HmiFontMetrics
{
    private const int HeaderLength = 8;
    private const int HeightOffset = 2;
    private const int CharCount = 256;
    private const int EntryLength = 8;
    private const int WidthOffsetInEntry = 2;

    /// <summary>Smallest length of a valid <c>FontHeader</c> (header and 256 entries).</summary>
    public const int MinimumLength = HeaderLength + (CharCount * EntryLength);

    private static readonly Encoding Windows1250 = CreateEncoding();

    private readonly int[] _widths;

    private HmiFontMetrics(int height, int[] widths)
    {
        Height = height;
        _widths = widths;
    }

    /// <summary>Character cell height in pixels.</summary>
    public int Height { get; }

    /// <summary>Width of the character with the given CP1250 code (0..255).</summary>
    public int WidthOf(byte code) => _widths[code];

    /// <summary>
    /// Reads metrics from <c>FontHeader</c> bytes. Returns null when the data is shorter than <see cref="MinimumLength"/>
    /// (corrupt or unsupported font entry).
    /// </summary>
    public static HmiFontMetrics? Parse(byte[] fontHeader)
    {
        ArgumentNullException.ThrowIfNull(fontHeader);
        if (fontHeader.Length < MinimumLength)
        {
            return null;
        }

        var height = BinaryPrimitives.ReadInt16LittleEndian(fontHeader.AsSpan(HeightOffset, 2));
        var widths = new int[CharCount];
        for (var code = 0; code < CharCount; code++)
        {
            var offset = HeaderLength + (EntryLength * code) + WidthOffsetInEntry;
            widths[code] = Math.Max(0, (int)BinaryPrimitives.ReadInt16LittleEndian(fontHeader.AsSpan(offset, 2)));
        }

        return new HmiFontMetrics(Math.Max(0, (int)height), widths);
    }

    private const int LegacyHeightOffset = 0;
    private const int LegacyFirstCode = 32;
    private const int LegacyEntryLength = 5;
    private const int LegacyWidthOffsetInEntry = 4;

    /// <summary>Smallest length of a valid legacy <c>FontBitmaps</c> (height byte and 224 entries).</summary>
    public const int LegacyMinimumLength = 1 + ((CharCount - LegacyFirstCode) * LegacyEntryLength);

    /// <summary>
    /// Reads metrics of a legacy font from <c>Fonts.FontBitmaps</c>. Returns null when the data is shorter than
    /// <see cref="LegacyMinimumLength"/>.
    /// </summary>
    /// <remarks>
    /// [ALGORITHM AND MATH]
    /// Byte 0 is the cell height, followed by 224 entries of 5 bytes {uint16 LE offset, uint16 LE size, uint8 width}
    /// for the CP1250 codes 32..255. Codes below 32 have width 0.
    /// </remarks>
    public static HmiFontMetrics? ParseLegacy(byte[] fontBitmaps)
    {
        ArgumentNullException.ThrowIfNull(fontBitmaps);
        if (fontBitmaps.Length < LegacyMinimumLength)
        {
            return null;
        }

        var widths = new int[CharCount];
        for (var code = LegacyFirstCode; code < CharCount; code++)
        {
            var offset = 1 + (LegacyEntryLength * (code - LegacyFirstCode)) + LegacyWidthOffsetInEntry;
            widths[code] = fontBitmaps[offset];
        }

        return new HmiFontMetrics(fontBitmaps[LegacyHeightOffset], widths);
    }

    /// <summary>
    /// Text width in pixels (sum of the widths of the CP1250 bytes). A character outside CP1250 is encoded by the default replacement of the encoding (usually '?').
    /// </summary>
    public int Measure(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var total = 0;
        foreach (var code in Windows1250.GetBytes(text))
        {
            total += _widths[code];
        }

        return total;
    }

    // [WARNINGS AND CONSEQUENCES]
    // Registering the code pages provider is idempotent; without it Encoding.GetEncoding(1250) throws on .NET Core.
    private static Encoding CreateEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1250);
    }
}
