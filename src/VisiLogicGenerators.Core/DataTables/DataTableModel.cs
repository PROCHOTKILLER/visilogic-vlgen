using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Operands;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.DataTables;

/// <summary>Data Tables column types of the input files (1..9); VisiLogic uses its own field type codes.</summary>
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

/// <summary>Cell widths, VisiLogic field types, default limits and type name recognition.</summary>
public static class DataTableTypes
{
    // [ALGORITHM AND MATH]
    // Bytes of one cell. Booleans are packed bits (element 1 = bit 0); Size is the character count for String.
    public static int ByteWidth(DataTableType type, int size) => type switch
    {
        DataTableType.Byte => size,
        DataTableType.Integer => 2 * size,
        DataTableType.UInt16 => 2 * size,
        DataTableType.Long => 4 * size,
        DataTableType.UInt32 => 4 * size,
        DataTableType.Float => 4 * size,
        DataTableType.Boolean => (size + 7) / 8,
        DataTableType.String => size,
        DataTableType.Timer => 12 * size,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, CoreText.DataTables_UnsupportedColumnType),
    };

    /// <summary>VisiLogic field type code; <c>null</c> for a type VisiLogic does not have (UInt16).</summary>
    public static int? FieldType(DataTableType type) => type switch
    {
        DataTableType.Boolean => 1,
        DataTableType.Integer => 2,
        DataTableType.Long => 3,
        DataTableType.UInt32 => 4,
        DataTableType.Byte => 5,
        DataTableType.String => 6,
        DataTableType.Timer => 18,
        DataTableType.Float => 19,
        _ => null,
    };

    /// <summary>Type of a VisiLogic field type code; <c>null</c> for codes this tool only passes through.</summary>
    public static DataTableType? FromFieldType(int fieldType) =>
        Enum.GetValues<DataTableType>().Cast<DataTableType?>().FirstOrDefault(t => FieldType(t!.Value) == fieldType);

    /// <summary>Default minimum and maximum VisiLogic stores for a column of the type.</summary>
    public static (int Min, int Max) Limits(DataTableType type) => type switch
    {
        DataTableType.Long => (int.MinValue, int.MaxValue),
        DataTableType.UInt32 => (0, -1),
        DataTableType.Byte => (0, 255),
        DataTableType.Timer => (0, 11_922_000),
        DataTableType.Float => (0, 0),
        _ => (short.MinValue, short.MaxValue),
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
public sealed record DataTableColumnSpec(string Description, DataTableType Type, int Size, int Format = 1)
{
    public int ByteWidth => DataTableTypes.ByteWidth(Type, Size);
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
    // VisiLogic stores the whole declared matrix (NumOfRows * row size), row by row;
    // rows and cells without data are filled with zeros.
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
    private const int TimerWidth = 12;
    private const int TimerValueOffset = 2;
    private const long MaxTimerUnits = 35_999_999;

    private static readonly string[] TimerFormats = [@"h\:m\:s", @"h\:m\:s\.f", @"h\:m\:s\.ff"];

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
                StrictEncoding.GetBytes(value).CopyTo(buffer, 0);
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

        if (column.Type == DataTableType.Boolean)
        {
            for (var i = 0; i < items.Length; i++)
            {
                var item = items[i].Trim();
                if (item.Length > 0 && ParseBoolean(item))
                {
                    buffer[i / 8] |= (byte)(1 << (i % 8));
                }
            }

            return buffer;
        }

        var width = DataTableTypes.ByteWidth(column.Type, 1);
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
                BinaryPrimitives.WriteUInt32LittleEndian(destination, (uint)ParseInteger(text, uint.MinValue, uint.MaxValue));
                break;
            case DataTableType.Timer:
                BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(TimerValueOffset, TimerWidth - TimerValueOffset), ParseTimer(text));
                break;
            case DataTableType.Float:
                // [ALGORITHM AND MATH]
                // VisiLogic stores the high word of the IEEE 754 value first, each word little-endian.
                Span<byte> single = stackalloc byte[4];
                BinaryPrimitives.WriteSingleLittleEndian(single, ParseFloat(text));
                single[2..].CopyTo(destination);
                single[..2].CopyTo(destination[2..]);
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

    // [INTENT AND RATIONALE]
    // A timer is either a whole number of 10 ms units or a time "hh:mm:ss" with optional hundredths (hours up to 99).
    private static uint ParseTimer(string text)
    {
        if (!text.Contains(':', StringComparison.Ordinal))
        {
            return (uint)ParseInteger(text, 0, MaxTimerUnits);
        }

        var separator = text.IndexOf(':', StringComparison.Ordinal);
        if (int.TryParse(text.AsSpan(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out var hours)
            && hours <= 99
            && TimeSpan.TryParseExact("0" + text[separator..], TimerFormats, CultureInfo.InvariantCulture, out var rest))
        {
            return (uint)((hours * 360_000L) + (rest.Ticks / (TimeSpan.TicksPerMillisecond * 10)));
        }

        throw new FormatException(Msg.Format(CoreText.DataTables_NotTimer, text));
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
