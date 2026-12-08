using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using VisiLogicGenerators.Core.Operands;

namespace VisiLogicGenerators.Core.DataTables;

/// <summary>Typy kolumn Data Tables zapisywane w <c>&lt;DataType&gt;</c> (1..9).</summary>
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

/// <summary>Szerokości elementów i rozpoznawanie nazw typów.</summary>
public static class DataTableTypes
{
    /// <summary>Szerokość jednego elementu w bajtach (dla String: jeden znak).</summary>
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
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Nieobsługiwany typ kolumny."),
    };

    public static bool IsKnown(int code) => Enum.IsDefined(typeof(DataTableType), code);

    /// <summary>Akceptuje nazwę (bez względu na wielkość liter) lub numer typu 1..9.</summary>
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

/// <summary>Definicja kolumny. Rozmiar to liczba znaków (String) lub liczba elementów tablicy (pozostałe typy).</summary>
public sealed record DataTableColumnSpec(string Description, DataTableType Type, int Size, int Format = 0)
{
    public int ByteWidth => DataTableTypes.ElementWidth(Type) * Size;
}

/// <summary>Zwalidowana tabela: komórki trzymane jako tekst (elementy tablicy rozdzielone średnikiem).</summary>
public sealed record DataTableSpec(
    string Name,
    int NumOfRows,
    bool PartOfProject,
    bool ReadOnly,
    IReadOnlyList<DataTableColumnSpec> Columns,
    IReadOnlyList<IReadOnlyList<string?>> Rows)
{
    public int RowByteSize => Columns.Sum(c => c.ByteWidth);

    // [INTENCJA I POWÓD DZIAŁANIA]
    // VisiLogic wymaga, by CellsData pokrywało całą zadeklarowaną macierz (NumOfRows * rozmiar wiersza);
    // wiersze bez danych są wypełniane zerami (liczby) lub spacjami (tekst).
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

/// <summary>Kodowanie komórek do binarnego obrazu VisiLogic (little-endian).</summary>
public static class DataTableEncoder
{
    private const char ArraySeparator = ';';

    private static readonly string[] TrueTexts = ["1", "TRUE", "YES", "ON", "T"];
    private static readonly string[] FalseTexts = ["0", "FALSE", "NO", "OFF", "F"];

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Tekst koduje się w Windows-1250; znak spoza strony kodowej jest błędem, a nie cichym '?'.
    private static Encoding StrictEncoding
    {
        get
        {
            _ = OperandsCsvFormat.FileEncoding;
            return Encoding.GetEncoding(1250, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
        }
    }

    /// <summary>Koduje komórkę; zgłasza <see cref="FormatException"/> z opisem problemu przy wartości niepoprawnej.</summary>
    public static byte[] Encode(DataTableColumnSpec column, string? text)
    {
        ArgumentNullException.ThrowIfNull(column);
        var buffer = new byte[column.ByteWidth];

        if (column.Type == DataTableType.String)
        {
            var value = text ?? string.Empty;
            if (value.Length > column.Size)
            {
                throw new FormatException($"tekst ma {value.Length} znaków, kolumna pozwala na {column.Size}");
            }

            try
            {
                StrictEncoding.GetBytes(value.PadRight(column.Size, ' ')).CopyTo(buffer, 0);
            }
            catch (EncoderFallbackException)
            {
                throw new FormatException("tekst zawiera znak spoza strony kodowej Windows-1250");
            }

            return buffer;
        }

        string[] items = string.IsNullOrWhiteSpace(text) ? [] : text.Split(ArraySeparator);
        if (items.Length > column.Size)
        {
            throw new FormatException($"podano {items.Length} wartości, kolumna ma {column.Size} elementów");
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
                throw new FormatException($"nieobsługiwany typ kolumny {type}");
        }
    }

    private static long ParseInteger(string text, long min, long max)
    {
        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            || value != decimal.Truncate(value))
        {
            throw new FormatException($"'{text}' nie jest liczbą całkowitą");
        }

        if (value < min || value > max)
        {
            throw new FormatException($"wartość {text} poza zakresem {min}..{max}");
        }

        return (long)value;
    }

    private static float ParseFloat(string text)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
        {
            throw new FormatException($"'{text}' nie jest liczbą zmiennoprzecinkową");
        }

        var single = (float)value;
        return float.IsFinite(single) ? single : throw new FormatException($"wartość {text} poza zakresem typu Float");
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
            : throw new FormatException($"'{text}' nie jest wartością logiczną (dozwolone: 1/0, TRUE/FALSE, YES/NO, ON/OFF, T/F)");
    }
}
