using System.Buffers.Binary;
using System.Text;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <summary>
/// Metryki czcionki projektu odczytane z <c>tblFonts.FontHeader</c>: wysokość komórki i szerokość każdego znaku CP1250.
/// Czysta klasa bez dostępu do bazy.
/// </summary>
/// <remarks>
/// [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
/// Układ <c>FontHeader</c>: 8 bajtów nagłówka (int16 little-endian na offsecie 2 = wysokość komórki), po nich 256 wpisów
/// po 8 bajtów {int16 wysokość, int16 szerokość, int32 offset danych}. Szerokość znaku o kodzie CP1250 <c>ch</c> to int16 na offsecie
/// <c>8 + 8 * ch + 2</c>, a szerokość tekstu to suma szerokości jego bajtów CP1250.
/// </remarks>
public sealed class HmiFontMetrics
{
    private const int HeaderLength = 8;
    private const int HeightOffset = 2;
    private const int CharCount = 256;
    private const int EntryLength = 8;
    private const int WidthOffsetInEntry = 2;

    /// <summary>Najmniejsza długość poprawnego <c>FontHeader</c> (nagłówek i 256 wpisów).</summary>
    public const int MinimumLength = HeaderLength + (CharCount * EntryLength);

    private static readonly Encoding Windows1250 = CreateEncoding();

    private readonly int[] _widths;

    private HmiFontMetrics(int height, int[] widths)
    {
        Height = height;
        _widths = widths;
    }

    /// <summary>Wysokość komórki znaku w pikselach.</summary>
    public int Height { get; }

    /// <summary>Szerokość znaku o danym kodzie CP1250 (0..255).</summary>
    public int WidthOf(byte code) => _widths[code];

    /// <summary>
    /// Odczytuje metryki z bajtów <c>FontHeader</c>. Zwraca null, gdy dane są krótsze niż <see cref="MinimumLength"/>
    /// (uszkodzony lub nieobsługiwany wpis czcionki).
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

    /// <summary>
    /// Szerokość tekstu w pikselach (suma szerokości bajtów CP1250). Znak spoza CP1250 koduje domyślny zastępnik kodowania (zwykle '?').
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

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Rejestracja dostawcy stron kodowych jest idempotentna; bez niej Encoding.GetEncoding(1250) rzuca wyjątek na .NET Core.
    private static Encoding CreateEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1250);
    }
}
