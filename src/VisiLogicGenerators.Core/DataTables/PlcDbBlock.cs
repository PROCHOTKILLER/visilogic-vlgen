using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Operands;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.DataTables;

/// <summary>A column record of the Data Tables block.</summary>
public sealed record PlcDbColumn(
    int FieldType,
    int ByteSize,
    int ElementCount,
    int ColumnId,
    int StringLength,
    bool ReadOnly,
    bool PartOfProject,
    int FormatView,
    int Min,
    int Max,
    string Name,
    IReadOnlyList<string> ElementNames);

/// <summary>A table record of the Data Tables block.</summary>
public sealed record PlcDbTable(int TableId, string Name, long RowCount, IReadOnlyList<PlcDbColumn> Columns)
{
    public int RowByteSize => Columns.Sum(c => c.ByteSize);

    public int ProjectRowByteSize => Columns.Where(c => c.PartOfProject).Sum(c => c.ByteSize);
}

/// <summary>The decompressed and parsed table definitions.</summary>
public sealed record PlcDbDesign(
    byte[] Data,
    bool AnsiTexts,
    int HeaderLength,
    int TextLength,
    IReadOnlyList<PlcDbTable> Tables,
    uint StoredCrc,
    uint ComputedCrc);

/// <summary>Contents of the four <c>PLC_DB_Blocks</c> rows exactly as stored in the project database.</summary>
public sealed record PlcDbImage(byte[] Design, int DesignCrc, byte[] Layout, byte[] Cells, byte[] ProjectCells)
{
    /// <summary>A project without tables (variant with Windows-1250 texts).</summary>
    public static PlcDbImage Empty => PlcDbBlock.CreateEmpty();
}

/// <summary>Reads and extends the binary Data Tables block of a VisiLogic project (little-endian).</summary>
public static class PlcDbBlock
{
    private const int HeaderSize = 10;
    private const int TableEntrySize = 4;
    private const int TableHeaderSize = 8;
    private const int ColumnSize = 26;
    private const int ColumnTailSize = 2;
    private const int MaxDecompressedBytes = 1024 * 1024;
    private const byte AnsiMarker = 1;
    private const int LayoutHeaderSize = 8;
    private const int TrailerSize = 4;

    // [INTENT AND RATIONALE]
    // Layout entry written for every appended column (little-endian 1000), only when the existing layout has the expected length.
    private static readonly byte[] NewColumnLayout = [0xE8, 0x03];

    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>Parses the stored definition row (Key 1); every violation of the format throws <see cref="InvalidDataException"/>.</summary>
    public static PlcDbDesign Read(byte[] storedKey1)
    {
        ArgumentNullException.ThrowIfNull(storedKey1);
        var data = Decompress(storedKey1);
        if (data.Length < HeaderSize)
        {
            throw new InvalidDataException(CoreText.PlcDb_Header);
        }

        var tableCount = data[0];
        int headerLength = ReadUInt16(data, 1);
        int textLength = ReadUInt16(data, 3);
        var storedCrc = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(5));
        if (headerLength < HeaderSize + (TableEntrySize * tableCount) || headerLength > data.Length)
        {
            throw new InvalidDataException(CoreText.PlcDb_Header);
        }

        bool ansi;
        if (data.Length == headerLength + 1 + textLength && data[headerLength] == AnsiMarker)
        {
            ansi = true;
        }
        else if (data.Length == headerLength + textLength)
        {
            ansi = false;
        }
        else
        {
            throw new InvalidDataException(CoreText.PlcDb_Length);
        }

        var texts = new TextReaderState(data, headerLength + (ansi ? 1 : 0), ansi);
        var tables = new List<PlcDbTable>(tableCount);
        var position = HeaderSize + (TableEntrySize * tableCount);
        for (var t = 0; t < tableCount; t++)
        {
            int offset = ReadUInt16(data, HeaderSize + (TableEntrySize * t));
            int length = ReadUInt16(data, HeaderSize + (TableEntrySize * t) + 2);
            if (offset != position || length < TableHeaderSize || offset + length > headerLength)
            {
                throw new InvalidDataException(Msg.Format(CoreText.PlcDb_TableRecord, t + 1));
            }

            int columnCount = ReadUInt16(data, offset);
            if (columnCount < 1 || length != TableHeaderSize + (ColumnSize * columnCount) - ColumnTailSize)
            {
                throw new InvalidDataException(Msg.Format(CoreText.PlcDb_TableRecord, t + 1));
            }

            int tableId = ReadUInt16(data, offset + 2);
            long rowCount = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + 4));
            var tableName = texts.Next();
            var columns = new List<PlcDbColumn>(columnCount);
            for (var c = 0; c < columnCount; c++)
            {
                var start = offset + TableHeaderSize + (ColumnSize * c);
                int elementCount = ReadUInt16(data, start + 4);
                var name = texts.Next();
                var elementNames = new List<string>();
                for (var e = 0; e < elementCount; e++)
                {
                    elementNames.Add(texts.Next());
                }

                columns.Add(new PlcDbColumn(
                    ReadUInt16(data, start),
                    ReadUInt16(data, start + 2),
                    elementCount,
                    ReadUInt16(data, start + 6),
                    ReadUInt16(data, start + 8),
                    data[start + 10] != 0,
                    data[start + 11] != 0,
                    ReadUInt16(data, start + 12),
                    BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(start + 16)),
                    BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(start + 20)),
                    name,
                    elementNames));
            }

            tables.Add(new PlcDbTable(tableId, tableName, rowCount, columns));
            position += length;
        }

        if (position != headerLength)
        {
            throw new InvalidDataException(CoreText.PlcDb_Header);
        }

        if (!texts.AtEnd)
        {
            throw new InvalidDataException(CoreText.PlcDb_Texts);
        }

        return new PlcDbDesign(data, ansi, headerLength, textLength, tables, storedCrc, ComputeCrc(data, headerLength));
    }

    /// <summary>
    /// Appends tables at the end of the block. Existing records, texts and cells are copied byte for byte
    /// (only record offsets move); a damaged source image is rejected instead of being re-signed.
    /// </summary>
    public static PlcDbImage Append(PlcDbImage image, IReadOnlyList<DataTableSpec> tables)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(tables);
        var design = Read(image.Design);
        CheckConsistency(image, design);
        if (tables.Count == 0)
        {
            return image;
        }

        var oldCount = design.Tables.Count;
        var newCount = oldCount + tables.Count;
        CheckLimit(newCount, byte.MaxValue);

        var oldData = design.Data;
        var oldRecordsStart = HeaderSize + (TableEntrySize * oldCount);
        var oldRecordsLength = design.HeaderLength - oldRecordsStart;
        var encoding = TextEncoding(design.AnsiTexts);

        using var records = new MemoryStream();
        using var texts = new MemoryStream();
        records.Write(oldData, oldRecordsStart, oldRecordsLength);
        texts.Write(oldData, oldData.Length - design.TextLength, design.TextLength);

        var entries = new List<(int Offset, int Length)>(newCount);
        for (var t = 0; t < oldCount; t++)
        {
            entries.Add((
                ReadUInt16(oldData, HeaderSize + (TableEntrySize * t)) + (TableEntrySize * tables.Count),
                ReadUInt16(oldData, HeaderSize + (TableEntrySize * t) + 2)));
        }

        var tableId = design.Tables.Count == 0 ? 0 : design.Tables.Max(t => t.TableId);
        var recordsStart = HeaderSize + (TableEntrySize * newCount);
        foreach (var table in tables)
        {
            tableId++;
            CheckLimit(tableId, ushort.MaxValue);
            var record = BuildRecord(table, tableId);
            entries.Add((recordsStart + (int)records.Length, record.Length));
            records.Write(record);
            WriteText(texts, encoding, table.Name);
            foreach (var column in table.Columns)
            {
                WriteText(texts, encoding, column.Description);
                for (var e = 0; e < ElementCount(column); e++)
                {
                    WriteText(texts, encoding, string.Empty);
                }
            }
        }

        var headerLength = recordsStart + (int)records.Length;
        var textLength = (int)texts.Length;
        CheckLimit(headerLength, ushort.MaxValue);
        CheckLimit(textLength, ushort.MaxValue);

        var marker = design.AnsiTexts ? 1 : 0;
        var data = new byte[headerLength + marker + textLength];
        CheckLimit(data.Length, MaxDecompressedBytes);
        data[0] = (byte)newCount;
        WriteUInt16(data, 1, headerLength);
        WriteUInt16(data, 3, textLength);
        data[9] = oldData[9];
        for (var t = 0; t < entries.Count; t++)
        {
            WriteUInt16(data, HeaderSize + (TableEntrySize * t), entries[t].Offset);
            WriteUInt16(data, HeaderSize + (TableEntrySize * t) + 2, entries[t].Length);
        }

        records.ToArray().CopyTo(data, recordsStart);
        if (design.AnsiTexts)
        {
            data[headerLength] = AnsiMarker;
        }

        texts.ToArray().CopyTo(data, headerLength + marker);
        var crc = ComputeCrc(data, headerLength);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(5), crc);

        return new PlcDbImage(
            Compress(data),
            unchecked((int)crc),
            ExtendLayout(image.Layout, design, tables),
            Concat(image.Cells, tables.Select(t => t.BuildCellsData())),
            Concat(image.ProjectCells, tables.Where(t => t.PartOfProject).Select(t => t.BuildCellsData())));
    }

    internal static PlcDbImage CreateEmpty()
    {
        var data = new byte[HeaderSize + 1];
        WriteUInt16(data, 1, HeaderSize);
        var crc = ComputeCrc(data, HeaderSize);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(5), crc);
        data[HeaderSize] = AnsiMarker;
        return new PlcDbImage(Compress(data), unchecked((int)crc), [], [], []);
    }

    // [ALGORITHM AND MATH]
    // CRC-32 (reflected polynomial 0xEDB88320, initial value and final XOR 0xFFFFFFFF) over the header and
    // table records, with the header length, text length and CRC fields (bytes 1..8) taken as zero.
    internal static uint ComputeCrc(byte[] data, int headerLength)
    {
        var crc = 0xFFFFFFFFu;
        for (var i = 0; i < headerLength; i++)
        {
            var value = i is >= 1 and <= 8 ? (byte)0 : data[i];
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (var i = 0u; i < 256; i++)
        {
            var value = i;
            for (var bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? 0xEDB88320u ^ (value >> 1) : value >> 1;
            }

            table[i] = value;
        }

        return table;
    }

    private static void CheckConsistency(PlcDbImage image, PlcDbDesign design)
    {
        if (design.StoredCrc != design.ComputedCrc || unchecked((uint)image.DesignCrc) != design.ComputedCrc)
        {
            throw new InvalidDataException(CoreText.PlcDb_CrcMismatch);
        }

        if (image.Cells.Length != design.Tables.Sum(t => t.RowCount * t.RowByteSize)
            || image.ProjectCells.Length != design.Tables.Sum(t => t.RowCount * t.ProjectRowByteSize))
        {
            throw new InvalidDataException(CoreText.PlcDb_CellsMismatch);
        }
    }

    private static int ElementCount(DataTableColumnSpec column) => column.Type == DataTableType.String ? 1 : column.Size;

    private static byte[] BuildRecord(DataTableSpec table, int tableId)
    {
        CheckLimit(table.Columns.Count, ushort.MaxValue);
        var length = TableHeaderSize + ((long)ColumnSize * table.Columns.Count) - ColumnTailSize;
        CheckLimit(length, ushort.MaxValue);

        var record = new byte[length];
        WriteUInt16(record, 0, table.Columns.Count);
        WriteUInt16(record, 2, tableId);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(4), (uint)table.NumOfRows);

        for (var c = 0; c < table.Columns.Count; c++)
        {
            var column = table.Columns[c];
            var fieldType = DataTableTypes.FieldType(column.Type)
                ?? throw new InvalidDataException(Msg.Format(CoreText.DataTables_UnsupportedType, column.Type));
            var byteSize = column.ByteWidth;
            CheckLimit(byteSize, ushort.MaxValue);
            var (min, max) = DataTableTypes.Limits(column.Type);
            var flag = table.PartOfProject ? (byte)1 : (byte)0;

            var start = TableHeaderSize + (ColumnSize * c);
            WriteUInt16(record, start, fieldType);
            WriteUInt16(record, start + 2, byteSize);
            WriteUInt16(record, start + 4, ElementCount(column));
            WriteUInt16(record, start + 6, c + 1);
            WriteUInt16(record, start + 8, column.Type == DataTableType.String ? byteSize : 0);
            record[start + 10] = flag;
            record[start + 11] = flag;
            WriteUInt16(record, start + 12, column.Format);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(start + 16), min);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(start + 20), max);
        }

        return record;
    }

    private static byte[] ExtendLayout(byte[] layout, PlcDbDesign design, IReadOnlyList<DataTableSpec> tables)
    {
        var existingColumns = design.Tables.Sum(t => t.Columns.Count);
        if (layout.Length != LayoutHeaderSize + (NewColumnLayout.Length * existingColumns))
        {
            return layout;
        }

        var added = tables.Sum(t => t.Columns.Count);
        return Concat(layout, Enumerable.Repeat(NewColumnLayout, added));
    }

    private static byte[] Concat(byte[] head, IEnumerable<byte[]> tail)
    {
        using var stream = new MemoryStream();
        stream.Write(head);
        foreach (var part in tail)
        {
            stream.Write(part);
        }

        return stream.ToArray();
    }

    // [ERROR HANDLING AND EDGE CASES]
    // The text variant of the existing block is kept; a character outside it is an error, not a silent '?'.
    private static Encoding TextEncoding(bool ansi)
    {
        if (!ansi)
        {
            return new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true);
        }

        _ = OperandsCsvFormat.FileEncoding;
        return Encoding.GetEncoding(1250, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
    }

    private static void WriteText(MemoryStream stream, Encoding encoding, string text)
    {
        try
        {
            stream.Write(encoding.GetBytes(text + "\0"));
        }
        catch (EncoderFallbackException)
        {
            throw new InvalidDataException(Msg.Format(CoreText.PlcDb_TextNotEncodable, text));
        }
    }

    // [ERROR HANDLING AND EDGE CASES]
    // The stored block comes from a file: decompression is bounded to protect against a decompression bomb.
    private static byte[] Decompress(byte[] stored)
    {
        if (stored.Length < 1 || stored[0] != 0)
        {
            throw new InvalidDataException(CoreText.PlcDb_Compressed);
        }

        using var output = new MemoryStream();
        var tooLarge = false;
        try
        {
            using var input = new MemoryStream(stored, 1, stored.Length - 1, writable: false);
            using var deflate = new DeflateStream(input, CompressionMode.Decompress);
            var buffer = new byte[4096];
            int read;
            while (!tooLarge && (read = deflate.Read(buffer, 0, buffer.Length)) > 0)
            {
                tooLarge = output.Length + read > MaxDecompressedBytes;
                if (!tooLarge)
                {
                    output.Write(buffer, 0, read);
                }
            }
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException(CoreText.PlcDb_Compressed, ex);
        }

        if (tooLarge)
        {
            throw new InvalidDataException(Msg.Format(CoreText.PlcDb_TooLarge, MaxDecompressedBytes));
        }

        var data = output.ToArray();
        return HasValidTrailer(stored, data) ? data : throw new InvalidDataException(CoreText.PlcDb_Compressed);
    }

    private static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        output.WriteByte(0);
        using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(data, 0, data.Length);
        }

        Span<byte> trailer = stackalloc byte[TrailerSize];
        BinaryPrimitives.WriteUInt32LittleEndian(trailer, ComputeAdler32(data));
        output.Write(trailer);
        if (output.Length % 2 != 0)
        {
            output.WriteByte(0);
        }

        return output.ToArray();
    }

    // [WARNINGS AND CONSEQUENCES]
    // Stored form: 0x00, raw deflate, Adler-32 of the decompressed data (little-endian), then one 0x00 when the length would be odd.
    // VisiLogic rejects a block without this trailer ("Type mismatch"), although the deflate stream itself is readable.
    private static bool HasValidTrailer(byte[] stored, byte[] data)
    {
        if (stored.Length % 2 != 0 || stored.Length < 1 + TrailerSize)
        {
            return false;
        }

        var expected = ComputeAdler32(data);
        var end = stored.Length - TrailerSize;
        return BinaryPrimitives.ReadUInt32LittleEndian(stored.AsSpan(end)) == expected
            || (stored[^1] == 0 && end > 1 && BinaryPrimitives.ReadUInt32LittleEndian(stored.AsSpan(end - 1)) == expected);
    }

    // [ALGORITHM AND MATH]
    // Adler-32 as in RFC 1950, but VisiLogic stores the value little-endian.
    internal static uint ComputeAdler32(byte[] data)
    {
        const uint Modulus = 65521;
        uint low = 1;
        uint high = 0;
        foreach (var value in data)
        {
            low = (low + value) % Modulus;
            high = (high + low) % Modulus;
        }

        return (high << 16) | low;
    }

    private static ushort ReadUInt16(byte[] data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset));

    private static void WriteUInt16(byte[] data, int offset, int value) =>
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset), checked((ushort)value));

    private static void CheckLimit(long value, long limit)
    {
        if (value > limit)
        {
            throw new InvalidDataException(Msg.Format(CoreText.PlcDb_Limit, value, limit));
        }
    }

    private sealed class TextReaderState(byte[] data, int start, bool ansi)
    {
        private int _position = start;

        public bool AtEnd => _position == data.Length;

        public string Next()
        {
            var unit = ansi ? 1 : 2;
            for (var end = _position; end + unit <= data.Length; end += unit)
            {
                if (data[end] == 0 && (ansi || data[end + 1] == 0))
                {
                    var encoding = ansi ? TextEncoding(ansi: true) : Encoding.Unicode;
                    var text = encoding.GetString(data, _position, end - _position);
                    _position = end + unit;
                    return text;
                }
            }

            throw new InvalidDataException(CoreText.PlcDb_Texts);
        }
    }
}
