using System.Globalization;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>The kind of a column value on the CLR side, following from the <c>ADOX.DataTypeEnum</c> type.</summary>
internal enum ModelValueKind
{
    Int16,
    Int32,
    Int64,
    Byte,
    Boolean,
    Single,
    Double,
    DateTime,
    Decimal,
    Guid,
    Text,
    Binary,
}

/// <summary>Column type mapping, normalization, comparison and row order of a model pack.</summary>
internal static class ModelPackValues
{
    /// <summary>Maps the ADOX column type to a CLR value kind; an unsupported type gives a <see cref="NotSupportedException"/>.</summary>
    public static ModelValueKind KindOf(int adoxType) => adoxType switch
    {
        2 => ModelValueKind.Int16,
        3 => ModelValueKind.Int32,
        20 => ModelValueKind.Int64,
        17 => ModelValueKind.Byte,
        11 => ModelValueKind.Boolean,
        4 => ModelValueKind.Single,
        5 => ModelValueKind.Double,
        7 or 135 => ModelValueKind.DateTime,
        6 or 131 => ModelValueKind.Decimal,
        72 => ModelValueKind.Guid,
        129 or 130 or 200 or 201 or 202 or 203 => ModelValueKind.Text,
        128 or 204 or 205 => ModelValueKind.Binary,
        _ => throw new NotSupportedException(Msg.Format(ProjectText.Scaffold_AdoxTypeNotSupportedInPack, adoxType)),
    };

    // [ERROR HANDLING AND EDGE CASES]
    // The provider may return a CLR type other than the target one (e.g. Int16 for an Integer column); normalization brings
    // every value to a single type, so that serialization, comparison and insertion are unambiguous. DBNull means null.
    /// <summary>Converts the value to the canonical CLR type of the given kind; null and <see cref="DBNull"/> give null.</summary>
    public static object? Normalize(ModelValueKind kind, object? value)
    {
        if (value is null or DBNull)
        {
            return null;
        }

        var inv = CultureInfo.InvariantCulture;
        return kind switch
        {
            ModelValueKind.Int16 => Convert.ToInt16(value, inv),
            ModelValueKind.Int32 => Convert.ToInt32(value, inv),
            ModelValueKind.Int64 => Convert.ToInt64(value, inv),
            ModelValueKind.Byte => Convert.ToByte(value, inv),
            ModelValueKind.Boolean => Convert.ToBoolean(value, inv),
            ModelValueKind.Single => Convert.ToSingle(value, inv),
            ModelValueKind.Double => Convert.ToDouble(value, inv),
            ModelValueKind.DateTime => Convert.ToDateTime(value, inv),
            ModelValueKind.Decimal => Convert.ToDecimal(value, inv),
            ModelValueKind.Guid => value is Guid g ? g : Guid.Parse(Convert.ToString(value, inv)!),
            ModelValueKind.Text => Convert.ToString(value, inv),
            ModelValueKind.Binary => value as byte[] ?? throw new InvalidDataException(ProjectText.Scaffold_BinaryColumnType),
            _ => throw new NotSupportedException(kind.ToString()),
        };
    }

    /// <summary>Equality of values after normalization (byte arrays by content).</summary>
    public static bool AreEqual(object? a, object? b)
    {
        if (a is null || b is null)
        {
            return a is null && b is null;
        }

        if (a is byte[] left && b is byte[] right)
        {
            return left.AsSpan().SequenceEqual(right.AsSpan());
        }

        return a.Equals(b);
    }

    /// <summary>Order of values: null before everything else, text ordinally, bytes lexicographically.</summary>
    public static int Compare(object? a, object? b)
    {
        if (a is null || b is null)
        {
            return a is null ? (b is null ? 0 : -1) : 1;
        }

        if (a is byte[] left && b is byte[] right)
        {
            return left.AsSpan().SequenceCompareTo(right.AsSpan());
        }

        if (a is string textLeft && b is string textRight)
        {
            return string.CompareOrdinal(textLeft, textRight);
        }

        if (a is IComparable comparable && a.GetType() == b.GetType())
        {
            return comparable.CompareTo(b);
        }

        return string.CompareOrdinal(Convert.ToString(a, CultureInfo.InvariantCulture), Convert.ToString(b, CultureInfo.InvariantCulture));
    }

    // [ALGORITHM AND MATH]
    // Sort key: first the primary key columns (if there is a primary key), then all columns in turn. Tables without a primary
    // key are therefore ordered by the whole row content; two identical rows are indistinguishable, so the order is
    // deterministic regardless of the sorting algorithm.
    /// <summary>Sorts rows deterministically (primary key, then all columns).</summary>
    public static List<object?[]> SortRows(ModelPackTable? schema, IReadOnlyList<string> columns, IEnumerable<object?[]> rows)
    {
        var order = new List<int>();
        var primary = schema?.Indexes.FirstOrDefault(i => i.PrimaryKey);
        if (primary is not null)
        {
            foreach (var column in primary.Columns)
            {
                var index = IndexOf(columns, column.Name);
                if (index >= 0)
                {
                    order.Add(index);
                }
            }
        }

        for (var i = 0; i < columns.Count; i++)
        {
            order.Add(i);
        }

        var list = rows.ToList();
        list.Sort((x, y) =>
        {
            foreach (var index in order)
            {
                var result = Compare(x[index], y[index]);
                if (result != 0)
                {
                    return result;
                }
            }

            return 0;
        });
        return list;
    }

    private static int IndexOf(IReadOnlyList<string> columns, string name)
    {
        for (var i = 0; i < columns.Count; i++)
        {
            if (string.Equals(columns[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Whether a table or column name can be enclosed in square brackets in Jet SQL (no brackets and no control characters).</summary>
    public static bool IsSafeIdentifier(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.IndexOfAny(['[', ']', '\0', '\r', '\n']) < 0;

    /// <summary>Returns the name enclosed in square brackets, or throws <see cref="InvalidDataException"/> for an unsafe name.</summary>
    public static string Bracket(string? name) =>
        IsSafeIdentifier(name) ? "[" + name + "]" : throw new InvalidDataException(Msg.Format(ProjectText.Scaffold_UnsafeObjectName, name));
}
