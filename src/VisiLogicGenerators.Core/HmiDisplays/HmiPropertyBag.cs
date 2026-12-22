using System.Buffers.Binary;
using System.Text;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.HmiDisplays;

/// <summary>Building, reading and modifying the binary property bag (<c>Binary</c> column) of variable elements.</summary>
public static class HmiPropertyBag
{
    private const byte SignatureFirst = 0x93;
    private const byte SignatureSecond = 0xB2;
    private const int HeaderLength = 8;
    private const int RecordHeaderLength = 12;
    private const short TypeInt32 = 3;
    private const short TypeString = 8;
    private const short TypeBool = 11;

    // Color index Compact projects write into the text color records of monochrome elements.
    private const int MonoCompactColor = 5;

    /// <summary>Property bag record; <see cref="Payload"/> is the value bytes including padding.</summary>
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

    // [WARNINGS AND CONSEQUENCES]
    // The drawingtext_* records describe the element appearance in the editor and VisiLogic natively writes state 0 (txt_1)
    // with the element font CRC there; up to 2.0.0-beta.12 state 1 was written here.
    /// <summary>Property bag of a two-state text: state 0 (<paramref name="textOff"/>) and state 1 (<paramref name="textOn"/>).</summary>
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

    // [ALGORITHM AND MATH]
    // Record sets and their order follow the bags VisiLogic writes on monochrome panels. Compact projects add the color and
    // string storage records; legacy projects have the same list without them.
    /// <summary>Property bag of a numeric variable on a monochrome panel (Compact or legacy project).</summary>
    public static byte[] BuildMonoNumeric(
        HmiFlavor flavor, int font, string format, string postfix, bool isUnsigned, string displayText)
    {
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(postfix);
        ArgumentNullException.ThrowIfNull(displayText);
        var compact = IsCompact(flavor);
        var properties = new List<BagEntry>
        {
            Text("drawingtext_txt", 0x73AD6DA4u, displayText),
            Number("drawingtext_fontnumber", 0x7E9CEA42u, font),
        };
        if (compact)
        {
            properties.Add(Number("drawingtext_colorfore", 0x58417851u, MonoCompactColor));
        }

        properties.Add(Number("leadingtype", 0xCEC41A0Bu, 0));
        properties.Add(Number("fontnumber", 0xF381F92Cu, font));
        if (compact)
        {
            properties.Add(Number("colorfore", 0xC33510B9u, MonoCompactColor));
        }

        properties.Add(Text("format", 0xB2FC19B9u, format));
        if (compact)
        {
            properties.Add(Number("baseformat", 0x26A538BAu, 0));
        }

        properties.AddRange(
        [
            Text("postfix", 0x9F211AA7u, postfix),
            Flag("startwithclearfields", 0xF707571Au, false),
            Flag("useentrylimits", 0x0F72E9BAu, false),
            Flag("dolinearization", 0xE793A426u, false),
            Flag("ispassword", 0x36064800u, false),
            Flag("isunsignedformat", 0x6AFC1F50u, isUnsigned),
            Number("arrowsincrementvalue", 0x1FCAE577u, 0),
            Number("entrylimitminoptype", 0xEB961986u, 0),
            Number("entrylimitminopaddress", 0x5E47E8BDu, 0),
            Number("entrylimitmaxoptype", 0xAB939986u, 0),
            Number("entrylimitmaxopaddress", 0x5C87E89Du, 0),
            Number("linearmiminoptype", 0xADE01F43u, 0),
            Number("linearmiminopaddress", 0x65448A1Eu, 0),
            Number("linearmimaxoptype", 0xEDE59F43u, 0),
            Number("linearmimaxopaddress", 0x67848A3Eu, 0),
            Number("lineardminoptype", 0xEDE58917u, 0),
            Number("lineardminopaddress", 0x678FA03Eu, 0),
            Number("lineardmaxoptype", 0xADE00917u, 0),
            Number("lineardmaxopaddress", 0x654FA01Eu, 0),
        ]);
        if (compact)
        {
            properties.AddRange(
            [
                Text("txt_storage", 0x75E06C5Eu, string.Empty),
                Number("colorfore_storage", 0x4FF0A04Du, MonoCompactColor),
                Number("storagestringid", 0xE2999B00u, -1),
                Number("storagestringtype", 0x77846889u, 0),
                Number("storagefont", 0x24C5DD74u, font),
                Number("storagetext", 0x0CC71474u, 0),
                Number("storagelibnum", 0xB8FDB10Cu, 0),
            ]);
        }

        return Serialize(properties.ToArray());
    }

    /// <summary>Property bag of a two-state text on a monochrome panel (Compact or legacy project).</summary>
    /// <remarks>[INTENT AND RATIONALE] <paramref name="displayText"/> is the editor preview and defaults to state 0.</remarks>
    public static byte[] BuildMonoBinaryText(
        HmiFlavor flavor, int font, string textOff, string textOn, string? displayText = null)
    {
        ArgumentNullException.ThrowIfNull(textOff);
        ArgumentNullException.ThrowIfNull(textOn);
        var preview = displayText ?? textOff;
        BagEntry[] properties = IsCompact(flavor)
            ?
            [
                Text("drawingtext_txt", 0x73AD6DA4u, preview),
                Number("drawingtext_fontnumber", 0x7E9CEA42u, font),
                Number("drawingtext_colorfore", 0x58417851u, MonoCompactColor),
                Number("storagetext", 0x0CC71474u, 0),
                Number("storagelibnum", 0xB8FDB10Cu, 0),
                Number("listcount", 0x9A215B1Eu, 2),
                Text("txt_1", 0xD74BDC30u, textOff),
                Number("colorfore_1", 0xE7073473u, MonoCompactColor),
                Number("storagestringid_1", 0x0381865Du, -1),
                Number("storagestringtype_1", 0x25D5F193u, 0),
                Text("txt_2", 0xD74BDC33u, textOn),
                Number("colorfore_2", 0xE7073470u, MonoCompactColor),
                Number("storagestringid_2", 0x0381865Eu, -1),
                Number("storagestringtype_2", 0x25D5F190u, 0),
            ]
            :
            [
                Text("drawingtext_txt", 0x73AD6DA4u, preview),
                Number("drawingtext_fontnumber", 0x7E9CEA42u, font),
                Number("listcount", 0x9A215B1Eu, 2),
                Text("txt_1", 0xD74BDC30u, textOff),
                Number("fontnumber_1", 0xB3C5E7D5u, font),
                Text("txt_2", 0xD74BDC33u, textOn),
                Number("fontnumber_2", 0xB3C5E7D6u, font),
            ];

        return Serialize(properties);
    }

    private static bool IsCompact(HmiFlavor flavor) => flavor switch
    {
        HmiFlavor.Compact => true,
        HmiFlavor.Legacy => false,
        _ => throw new ArgumentOutOfRangeException(nameof(flavor), flavor, null),
    };

    // [ERROR HANDLING AND EDGE CASES]
    // Only existing keys of a matching type (int32 / string) are overwritten; an unknown key or another type
    // ends with an exception, because it means a .bin template from another VisiLogic version. Other records (e.g. VARIANT_BOOL)
    // are copied byte for byte.
    /// <summary>Returns a copy of the property bag with overwritten numeric and text values.</summary>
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
                    throw new InvalidDataException(Msg.Format(CoreText.HmiDisplays_BagKeyExpectedNumber, property.Name, property.VarType, TypeInt32));
                }

                properties[i] = property with { Payload = IntPayload(number) };
            }
            else if (pendingTexts.Remove(property.Name, out var text))
            {
                if (property.VarType != TypeString)
                {
                    throw new InvalidDataException(Msg.Format(CoreText.HmiDisplays_BagKeyExpectedText, property.Name, property.VarType, TypeString));
                }

                properties[i] = property with { Payload = TextPayload(text) };
            }
        }

        var missing = pendingInts.Keys.Concat(pendingTexts.Keys).ToArray();
        if (missing.Length > 0)
        {
            throw new InvalidDataException(Msg.Format(CoreText.HmiDisplays_BagMissingKeys, string.Join(", ", missing)));
        }

        return Serialize(properties);
    }

    // [ALGORITHM AND MATH]
    // Records from offset 8: VT (int16), name length in characters (int16), hash (int32), record length (int32),
    // UTF-16 name, value. Record end = start + length; the last record has a negative value in the length field
    // (8 - start), so its end is determined by the total length from the header.
    /// <summary>Reads property bag records; throws <see cref="InvalidDataException"/> for a corrupt structure.</summary>
    public static IReadOnlyList<BagEntry> Parse(byte[] bag)
    {
        ArgumentNullException.ThrowIfNull(bag);
        if (bag.Length < HeaderLength || bag[0] != SignatureFirst || bag[1] != SignatureSecond)
        {
            throw new InvalidDataException(CoreText.HmiDisplays_BagNoSignature);
        }

        var total = BinaryPrimitives.ReadInt32LittleEndian(bag.AsSpan(4));
        if (total < HeaderLength || total > bag.Length)
        {
            throw new InvalidDataException(Msg.Format(CoreText.HmiDisplays_BagBadLength, total, bag.Length));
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
                throw new InvalidDataException(Msg.Format(CoreText.HmiDisplays_BagCorruptRecord, offset));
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

    // VARIANT_BOOL: 2 bytes little-endian, -1 (true) or 0 (false); Serialize pads the record to 4 bytes.
    private static BagEntry Flag(string name, uint hash, bool value)
    {
        var payload = new byte[2];
        BinaryPrimitives.WriteInt16LittleEndian(payload, value ? (short)-1 : (short)0);
        return new BagEntry(name, TypeBool, unchecked((int)hash), payload);
    }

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

    // [ALGORITHM AND MATH]
    // Header: 0x93 0xB2, uint16 0, uint32 total length (written at the end at offset 4). Record: VT (uint16),
    // name length in characters (uint16), hash (int32), record length (uint32), UTF-16 name, value, padding to 4 B.
    // Record length = bytes from the record start including padding; the last record has, instead of the length, a negative offset
    // to the first record (8 - start offset), as in all property bags written by VisiLogic.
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

    // [ALGORITHM AND MATH]
    // Padding to a multiple of 4 bytes is computed relative to the record start, not the file start.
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

/// <summary>Template property bags (.bin) from the <c>templates</c> directory; loaded on demand.</summary>
public sealed class HmiTemplateBags(string templatesDirectory)
{
    private readonly Dictionary<HmiBagKind, byte[]> cache = [];

    public string TemplatesDirectory { get; } = templatesDirectory;

    public byte[] Get(HmiBagKind kind)
    {
        if (kind == HmiBagKind.None)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, CoreText.HmiDisplays_BagNoneKind);
        }

        if (cache.TryGetValue(kind, out var cached))
        {
            return cached;
        }

        var path = Path.Combine(TemplatesDirectory, $"{kind.ToString().ToLowerInvariant()}_propertybag.bin");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(Msg.Format(CoreText.HmiDisplays_BagTemplateMissing, path), path);
        }

        var bytes = File.ReadAllBytes(path);
        cache[kind] = bytes;
        return bytes;
    }
}
