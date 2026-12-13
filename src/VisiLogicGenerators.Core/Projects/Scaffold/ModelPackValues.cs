using System.Globalization;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>Rodzaj wartości kolumny po stronie CLR, wynikający z typu <c>ADOX.DataTypeEnum</c>.</summary>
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

/// <summary>Mapowanie typów kolumn, normalizacja, porównywanie i porządek wierszy paczki modelu.</summary>
internal static class ModelPackValues
{
    /// <summary>Typ ADOX kolumny na rodzaj wartości CLR; nieobsługiwany typ to <see cref="NotSupportedException"/>.</summary>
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
        _ => throw new NotSupportedException($"Typ kolumny ADOX {adoxType} nie jest obsługiwany w paczce modelu."),
    };

    // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
    // Provider potrafi zwrócić inny typ CLR niż docelowy (np. Int16 dla kolumny Integer); normalizacja sprowadza każdą
    // wartość do jednego typu, żeby serializacja, porównanie i wstawianie były jednoznaczne. DBNull to null.
    /// <summary>Sprowadza wartość do kanonicznego typu CLR danego rodzaju; null i <see cref="DBNull"/> dają null.</summary>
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
            ModelValueKind.Binary => value as byte[] ?? throw new InvalidDataException("Kolumna binarna zawiera wartość innego typu niż byte[]."),
            _ => throw new NotSupportedException(kind.ToString()),
        };
    }

    /// <summary>Równość wartości po normalizacji (tablice bajtów po zawartości).</summary>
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

    /// <summary>Porządek wartości: null przed resztą, tekst porządkowo (ordinal), bajty leksykograficznie.</summary>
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

    // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
    // Klucz sortowania: najpierw kolumny klucza głównego (jeśli jest), potem wszystkie kolumny po kolei. Tabele bez klucza
    // głównego są więc porządkowane po całej zawartości wiersza; dwa identyczne wiersze są nierozróżnialne, więc kolejność
    // jest deterministyczna niezależnie od algorytmu sortowania.
    /// <summary>Sortuje wiersze deterministycznie (klucz główny, potem wszystkie kolumny).</summary>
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

    /// <summary>Czy nazwa tabeli lub kolumny nadaje się do ujęcia w nawiasy kwadratowe w SQL Jet (bez nawiasów i znaków sterujących).</summary>
    public static bool IsSafeIdentifier(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.IndexOfAny(['[', ']', '\0', '\r', '\n']) < 0;

    /// <summary>Zwraca nazwę ujętą w nawiasy kwadratowe albo rzuca <see cref="InvalidDataException"/> dla niebezpiecznej nazwy.</summary>
    public static string Bracket(string? name) =>
        IsSafeIdentifier(name) ? "[" + name + "]" : throw new InvalidDataException($"Niedozwolona nazwa obiektu bazy w paczce: '{name}'.");
}
