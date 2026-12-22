using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Operands;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.DataTables;

/// <summary>Data Tables column types written to <c>&lt;DataType&gt;</c> (1..9).</summary>
public enum DataTableType
{
    Byte = 1,
    Integer = 2,
    UInt16 = 3,
    Long = 4,
    UInt32 = 5,
    Float = 6,
    Boolean = 7,
    String = 8,
    Timer = 9,
}

/// <summary>Element widths and type name recognition.</summary>
public static class DataTableTypes
{
    /// <summary>Width of one element in bytes (for String: one character).</summary>
    public static int ElementWidth(DataTableType type) => type switch
    {
        DataTableType.Byte => 1,
        DataTableType.Integer => 2,
        DataTableType.UInt16 => 2,
        DataTableType.Long => 4,
        DataTableType.UInt32 => 4,
        DataTableType.Float => 4,
        DataTableType.Boolean => 2,
        DataTableType.String => 1,
        DataTableType.Timer => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, CoreText.DataTables_UnsupportedColumnType),
    };

    public static bool IsKnown(int code) => Enum.IsDefined(typeof(DataTableType), code);

    /// <summary>Accepts a name (any letter case) or a type number 1..9.</summary>
    public static bool TryParse(string? text, out DataTableType type)
    {
        type = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        if (int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var code))
        {
            if (!IsKnown(code))
            {
                return false;
            }

            type = (DataTableType)code;
            return true;
        }

        return Enum.TryParse(trimmed, ignoreCase: true, out type) && IsKnown((int)type);
    }
}

/// <summary>Column definition. Size is the number of characters (String) or of array elements (other types).</summary>
public sealed record DataTableColumnSpec(string Description, DataTableType Type, int Size, int Format = 0)
{
    public int ByteWidth => DataTableTypes.ElementWidth(Type) * Size;
}

/// <summary>A validated table: cells are kept as text (array elements separated by semicolons).</summary>
public sealed record DataTableSpec(
    string Name,
    int NumOfRows,
    bool PartOfProject,
    bool ReadOnly,
    IReadOnlyList<DataTableColumnSpec> Columns,
    IReadOnlyList<IReadOnlyList<string?>> Rows)
{
    public int RowByteSize => Columns.Sum(c => c.ByteWidth);

    // [INTENT AND RATIONALE]
    // VisiLogic requires CellsData to cover the whole declared matrix (NumOfRows * row size);
    // rows without data are filled with zeros (numbers) or spaces (text).
    public byte[] BuildCellsData()
    {
        var buffer = new byte[checked(NumOfRows * RowByteSize)];
        var offset = 0;
        for (var r = 0; r < NumOfRows; r++)
        {
            IReadOnlyList<string?> row = r < Rows.Count ? Rows[r] : [];
            for (var c = 0; c < Columns.Count; c++)
            {
                var text = c < row.Count ? row[c] : null;
                var bytes = DataTableEncoder.Encode(Columns[c], text);
                bytes.CopyTo(buffer.AsSpan(offset));
                offset += bytes.Length;
            }
        }

        return buffer;
    }
}

/// <summary>Encoding of cells into the VisiLogic binary image (little-endian).</summary>
public static class DataTableEncoder
{
    private const char ArraySeparator = ';';

    private static readonly string[] TrueTexts = ["1", "TRUE", "YES", "ON", "T"];
    private static readonly string[] FalseTexts = ["0", "FALSE", "NO", "OFF", "F"];

    // [ERROR HANDLING AND EDGE CASES]
    // Text is encoded in Windows-1250; a character outside the code page is an error, not a silent '?'.
    private static Encoding StrictEncoding
    {
        get
        {
            _ = OperandsCsvFormat.FileEncoding;
            return Encoding.GetEncoding(1250, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
        }
    }

    /// <summary>Encodes a cell; an invalid value throws <see cref="FormatException"/> describing the problem.</summary>
    public static byte[] Encode(DataTableColumnSpec column, string? text)
    {
        ArgumentNullException.ThrowIfNull(column);
        var buffer = new byte[column.ByteWidth];

        if (column.Type == DataTableType.String)
        {
            var value = text ?? string.Empty;
            if (value.Length > column.Size)
            {
                throw new FormatException(Msg.Format(CoreText.DataTables_TextTooLong, value.Length, column.Size));
            }

            try
            {
                StrictEncoding.GetBytes(value.PadRight(column.Size, ' ')).CopyTo(buffer, 0);
            }
            catch (EncoderFallbackException)
            {
                throw new FormatException(CoreText.DataTables_TextNotCp1250);
            }

            return buffer;
        }

        string[] items = string.IsNullOrWhiteSpace(text) ? [] : text.Split(ArraySeparator);
        if (items.Length > column.Size)
        {
            throw new FormatException(Msg.Format(CoreText.DataTables_ValueCount, items.Length, column.Size));
        }

        var width = DataTableTypes.ElementWidth(column.Type);
        for (var i = 0; i < items.Length; i++)
        {
            EncodeElement(column.Type, items[i].Trim(), buffer.AsSpan(i * width, width));
        }

        return buffer;
    }

    private static void EncodeElement(DataTableType type, string text, Span<byte> destination)
    {
        if (text.Length == 0)
        {
            return;
        }

        switch (type)
        {
            case DataTableType.Byte:
                destination[0] = (byte)ParseInteger(text, byte.MinValue, byte.MaxValue);
                break;
            case DataTableType.Integer:
                BinaryPrimitives.WriteInt16LittleEndian(destination, (short)ParseInteger(text, short.MinValue, short.MaxValue));
                break;
            case DataTableType.UInt16:
                BinaryPrimitives.WriteUInt16LittleEndian(destination, (ushort)ParseInteger(text, ushort.MinValue, ushort.MaxValue));
                break;
            case DataTableType.Long:
                BinaryPrimitives.WriteInt32LittleEndian(destination, (int)ParseInteger(text, int.MinValue, int.MaxValue));
                break;
            case DataTableType.UInt32:
            case DataTableType.Timer:
                BinaryPrimitives.WriteUInt32LittleEndian(destination, (uint)ParseInteger(text, uint.MinValue, uint.MaxValue));
                break;
            case DataTableType.Float:
                BinaryPrimitives.WriteSingleLittleEndian(destination, ParseFloat(text));
                break;
            case DataTableType.Boolean:
                BinaryPrimitives.WriteInt16LittleEndian(destination, ParseBoolean(text) ? (short)1 : (short)0);
                break;
            default:
                throw new FormatException(Msg.Format(CoreText.DataTables_UnsupportedType, type));
        }
    }

    private static long ParseInteger(string text, long min, long max)
    {
        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            || value != decimal.Truncate(value))
        {
            throw new FormatException(Msg.Format(CoreText.DataTables_NotInteger, text));
        }

        if (value < min || value > max)
        {
            throw new FormatException(Msg.Format(CoreText.DataTables_OutOfRange, text, min, max));
        }

        return (long)value;
    }

    private static float ParseFloat(string text)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
        {
            throw new FormatException(Msg.Format(CoreText.DataTables_NotFloat, text));
        }

        var single = (float)value;
        return float.IsFinite(single) ? single : throw new FormatException(Msg.Format(CoreText.DataTables_OutOfFloatRange, text));
    }

    private static bool ParseBoolean(string text)
    {
        var upper = text.ToUpperInvariant();
        if (TrueTexts.Contains(upper))
        {
            return true;
        }

        return FalseTexts.Contains(upper)
            ? false
            : throw new FormatException(Msg.Format(CoreText.DataTables_NotBoolean, text));
    }
}
