using System.Buffers.Binary;
using System.Text;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <summary>Budowa, odczyt i modyfikacja binarnego property bag (kolumna <c>Binary</c>) elementów zmiennych.</summary>
public static class HmiPropertyBag
{
    private const byte SignatureFirst = 0x93;
    private const byte SignatureSecond = 0xB2;
    private const int HeaderLength = 8;
    private const int RecordHeaderLength = 12;
    private const short TypeInt32 = 3;
    private const short TypeString = 8;

    /// <summary>Rekord property bag; <see cref="Payload"/> to bajty wartości razem z dopełnieniem.</summary>
    public sealed record BagEntry(string Name, short VarType, int Hash, byte[] Payload)
    {
        public int? IntValue => VarType == TypeInt32 && Payload.Length >= 4 ? BinaryPrimitives.ReadInt32LittleEndian(Payload) : null;

        public string? TextValue
        {
            get
            {
                if (VarType != TypeString || Payload.Length < 4)
                {
                    return null;
                }

                var length = BinaryPrimitives.ReadInt32LittleEndian(Payload);
                return length >= 0 && 4 + (2 * length) <= Payload.Length ? Encoding.Unicode.GetString(Payload, 4, 2 * length) : null;
            }
        }
    }

    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Rekordy drawingtext_* opisują wygląd elementu w edytorze i natywnie VisiLogic zapisuje w nich stan 0 (txt_1)
    // z CRC czcionki elementu; do 2.0.0-beta.12 trafiał tu stan 1.
    /// <summary>Property bag dwustanowego tekstu: stan 0 (<paramref name="textOff"/>) i stan 1 (<paramref name="textOn"/>).</summary>
    public static byte[] BuildBinaryText(
        string textOff, int foreOff, int backOff, string textOn, int foreOn, int backOn, int fontNumber = HmiCodes.DefaultFont)
    {
        ArgumentNullException.ThrowIfNull(textOff);
        ArgumentNullException.ThrowIfNull(textOn);

        BagEntry[] properties =
        [
            Text("drawingtext_txt", 0x73AD6DA4u, textOff),
            Number("drawingtext_fontnumber", 0x7E9CEA42u, fontNumber),
            Number("drawingtext_colorfore", 0x58417851u, foreOff),
            Number("drawingtext_colorback", 0x60435A5Fu, backOff),
            Number("listcount", 0x9A215B1Eu, 2),
            Text("txt_1", 0xD74BDC30u, textOff),
            Number("colorfore_1", 0xE7073473u, foreOff),
            Number("colorback_1", 0xDFE73CFBu, backOff),
            Number("storagestringid_1", 0x0381865Du, -1),
            Number("storagestringtype_1", 0x25D5F193u, 0),
            Text("txt_2", 0xD74BDC33u, textOn),
            Number("colorfore_2", 0xE7073470u, foreOn),
            Number("colorback_2", 0xDFE73CF8u, backOn),
            Number("storagestringid_2", 0x0381865Eu, -1),
            Number("storagestringtype_2", 0x25D5F190u, 0),
            Number("switch", 0xD77C540Fu, 0),
            Number("storagetext", 0x0CC71474u, 0),
            Number("storagelibnum", 0xB8FDB10Cu, 0),
        ];

        return Serialize(properties);
    }

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Nadpisywane są tylko istniejące klucze o zgodnym typie (int32 / string); nieznany klucz albo inny typ
    // kończy się wyjątkiem, bo oznacza szablon .bin z innej wersji VisiLogic. Pozostałe rekordy (np. VARIANT_BOOL)
    // są przepisywane bajt w bajt.
    /// <summary>Zwraca kopię property bag z nadpisanymi wartościami liczbowymi i tekstowymi.</summary>
    public static byte[] Rewrite(byte[] bag, IReadOnlyDictionary<string, int>? ints, IReadOnlyDictionary<string, string>? texts)
    {
        ArgumentNullException.ThrowIfNull(bag);
        var properties = Parse(bag).ToList();
        var pendingInts = new Dictionary<string, int>(ints ?? new Dictionary<string, int>(), StringComparer.OrdinalIgnoreCase);
        var pendingTexts = new Dictionary<string, string>(texts ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
        if (pendingInts.Count == 0 && pendingTexts.Count == 0)
        {
            return (byte[])bag.Clone();
        }

        for (var i = 0; i < properties.Count; i++)
        {
            var property = properties[i];
            if (pendingInts.Remove(property.Name, out var number))
            {
                if (property.VarType != TypeInt32)
                {
                    throw new InvalidDataException($"Klucz property bag '{property.Name}' ma typ {property.VarType}, oczekiwano liczby (VT {TypeInt32}).");
                }

                properties[i] = property with { Payload = IntPayload(number) };
            }
            else if (pendingTexts.Remove(property.Name, out var text))
            {
                if (property.VarType != TypeString)
                {
                    throw new InvalidDataException($"Klucz property bag '{property.Name}' ma typ {property.VarType}, oczekiwano tekstu (VT {TypeString}).");
                }

                properties[i] = property with { Payload = TextPayload(text) };
            }
        }

        var missing = pendingInts.Keys.Concat(pendingTexts.Keys).ToArray();
        if (missing.Length > 0)
        {
            throw new InvalidDataException($"Szablon property bag nie zawiera kluczy: {string.Join(", ", missing)}.");
        }

        return Serialize(properties);
    }

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Rekordy od offsetu 8: VT (int16), długość nazwy w znakach (int16), hash (int32), długość rekordu (int32),
    // nazwa UTF-16, wartość. Koniec rekordu = początek + długość; ostatni rekord ma w polu długości wartość ujemną
    // (8 - początek), więc jego koniec wyznacza długość całości z nagłówka.
    /// <summary>Odczytuje rekordy property bag; zgłasza <see cref="InvalidDataException"/> przy uszkodzonej strukturze.</summary>
    public static IReadOnlyList<BagEntry> Parse(byte[] bag)
    {
        ArgumentNullException.ThrowIfNull(bag);
        if (bag.Length < HeaderLength || bag[0] != SignatureFirst || bag[1] != SignatureSecond)
        {
            throw new InvalidDataException("Property bag nie ma sygnatury 0x93 0xB2.");
        }

        var total = BinaryPrimitives.ReadInt32LittleEndian(bag.AsSpan(4));
        if (total < HeaderLength || total > bag.Length)
        {
            throw new InvalidDataException($"Property bag: długość w nagłówku {total} poza zakresem 8..{bag.Length}.");
        }

        var properties = new List<BagEntry>();
        var offset = HeaderLength;
        while (offset + RecordHeaderLength <= total)
        {
            var span = bag.AsSpan(offset);
            var varType = BinaryPrimitives.ReadInt16LittleEndian(span);
            var nameLength = BinaryPrimitives.ReadInt16LittleEndian(span[2..]);
            var hash = BinaryPrimitives.ReadInt32LittleEndian(span[4..]);
            var recordLength = BinaryPrimitives.ReadInt32LittleEndian(span[8..]);
            var isLast = recordLength <= 0;
            var end = isLast ? total : offset + recordLength;
            var valueStart = offset + RecordHeaderLength + (2 * nameLength);
            if (nameLength <= 0 || valueStart > end || end > total)
            {
                throw new InvalidDataException($"Property bag: uszkodzony rekord pod offsetem {offset}.");
            }

            var name = Encoding.Unicode.GetString(bag, offset + RecordHeaderLength, 2 * nameLength);
            properties.Add(new BagEntry(name, varType, hash, bag[valueStart..end]));
            if (isLast)
            {
                break;
            }

            offset = end;
        }

        return properties;
    }

    private static BagEntry Number(string name, uint hash, int value) => new(name, TypeInt32, unchecked((int)hash), IntPayload(value));

    private static BagEntry Text(string name, uint hash, string value) => new(name, TypeString, unchecked((int)hash), TextPayload(value));

    private static byte[] IntPayload(int value)
    {
        var payload = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(payload, value);
        return payload;
    }

    private static byte[] TextPayload(string value)
    {
        var text = Encoding.Unicode.GetBytes(value ?? string.Empty);
        var payload = new byte[4 + text.Length];
        BinaryPrimitives.WriteInt32LittleEndian(payload, (value ?? string.Empty).Length);
        text.CopyTo(payload, 4);
        return payload;
    }

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Nagłówek: 0x93 0xB2, uint16 0, uint32 długość całości (wpisywana na końcu pod offsetem 4). Rekord: VT (uint16),
    // długość nazwy w znakach (uint16), hash (int32), długość rekordu (uint32), nazwa UTF-16, wartość, padding do 4 B.
    // Długość rekordu = bajty od początku rekordu z paddingiem; ostatni rekord zamiast długości ma ujemne przesunięcie
    // do pierwszego rekordu (8 - offset początku), tak jak we wszystkich property bagach zapisanych przez VisiLogic.
    private static byte[] Serialize(IReadOnlyList<BagEntry> properties)
    {
        using var stream = new MemoryStream();
        Span<byte> scratch = stackalloc byte[4];

        stream.WriteByte(SignatureFirst);
        stream.WriteByte(SignatureSecond);
        stream.Write(new byte[6]);

        for (var i = 0; i < properties.Count; i++)
        {
            var property = properties[i];
            var start = (int)stream.Position;

            BinaryPrimitives.WriteInt16LittleEndian(scratch, property.VarType);
            stream.Write(scratch[..2]);
            BinaryPrimitives.WriteInt16LittleEndian(scratch, checked((short)property.Name.Length));
            stream.Write(scratch[..2]);
            BinaryPrimitives.WriteInt32LittleEndian(scratch, property.Hash);
            stream.Write(scratch);

            var lengthOffset = (int)stream.Position;
            stream.Write(new byte[4]);

            stream.Write(Encoding.Unicode.GetBytes(property.Name));
            stream.Write(property.Payload);

            PadToFour(stream, start);
            var recordLength = (int)stream.Position - start;
            var end = stream.Position;

            var lengthValue = i == properties.Count - 1 ? HeaderLength - start : recordLength;
            stream.Position = lengthOffset;
            BinaryPrimitives.WriteInt32LittleEndian(scratch, lengthValue);
            stream.Write(scratch);
            stream.Position = end;
        }

        PadToFour(stream, 0);

        var total = (int)stream.Length;
        stream.Position = 4;
        BinaryPrimitives.WriteInt32LittleEndian(scratch, total);
        stream.Write(scratch);
        return stream.ToArray();
    }

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Dopełnienie do wielokrotności 4 bajtów liczone względem początku rekordu, a nie początku pliku.
    private static void PadToFour(MemoryStream stream, int start)
    {
        var raw = (int)stream.Position - start;
        var padding = ((raw + 3) / 4 * 4) - raw;
        for (var i = 0; i < padding; i++)
        {
            stream.WriteByte(0);
        }
    }
}

/// <summary>Szablonowe property bagi (.bin) z katalogu <c>templates</c>; ładowane na żądanie.</summary>
public sealed class HmiTemplateBags(string templatesDirectory)
{
    private readonly Dictionary<HmiBagKind, byte[]> cache = [];

    public string TemplatesDirectory { get; } = templatesDirectory;

    public byte[] Get(HmiBagKind kind)
    {
        if (kind == HmiBagKind.None)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Brak szablonu dla elementu bez property bag.");
        }

        if (cache.TryGetValue(kind, out var cached))
        {
            return cached;
        }

        var path = Path.Combine(TemplatesDirectory, $"{kind.ToString().ToLowerInvariant()}_propertybag.bin");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Brak szablonu property bag: {path}", path);
        }

        var bytes = File.ReadAllBytes(path);
        cache[kind] = bytes;
        return bytes;
    }
}
