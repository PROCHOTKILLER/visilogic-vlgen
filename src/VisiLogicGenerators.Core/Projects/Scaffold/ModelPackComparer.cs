using System.Globalization;

namespace VisiLogicGenerators.Core.Projects.Scaffold;

/// <summary>Porównanie dwóch paczek modelu: schemat strukturalnie (z Seed) i dane tabela po tabeli.</summary>
public static class ModelPackComparer
{
    /// <summary>Domyślny limit zgłaszanych różnic (po przekroczeniu dopisywana jest informacja o pominięciu reszty).</summary>
    public const int DefaultMaxDifferences = 200;

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Samosprawdzenie importu: baza zbudowana z paczki i zaimportowana ponownie musi dać paczkę równą oryginałowi.
    // Nagłówek (Id, źródło, daty) nie jest porównywany, bo różni się z założenia; liczy się schemat i dane.
    /// <summary>Zwraca listę różnic między paczką oczekiwaną a uzyskaną; pusta lista oznacza zgodność.</summary>
    public static IReadOnlyList<string> Compare(ModelPack expected, ModelPack actual, int maxDifferences = DefaultMaxDifferences)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);
        var differences = new Differences(maxDifferences);

        CompareSchema(expected.Schema, actual.Schema, differences);
        CompareData(expected, actual, differences);
        return differences.Finish();
    }

    private static void CompareSchema(ModelPackSchema expected, ModelPackSchema actual, Differences differences)
    {
        var expectedTables = expected.Tables.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        var actualTables = actual.Tables.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);

        foreach (var name in expectedTables.Keys.Where(k => !actualTables.ContainsKey(k)))
        {
            differences.Add($"schemat: brak tabeli {name}");
        }

        foreach (var name in actualTables.Keys.Where(k => !expectedTables.ContainsKey(k)))
        {
            differences.Add($"schemat: nadmiarowa tabela {name}");
        }

        foreach (var (name, left) in expectedTables)
        {
            if (actualTables.TryGetValue(name, out var right))
            {
                CompareTable(left, right, differences);
            }
        }

        var expectedViews = expected.Views.ToDictionary(v => v.Name, StringComparer.OrdinalIgnoreCase);
        var actualViews = actual.Views.ToDictionary(v => v.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var name in expectedViews.Keys.Where(k => !actualViews.ContainsKey(k)))
        {
            differences.Add($"schemat: brak widoku {name}");
        }

        foreach (var name in actualViews.Keys.Where(k => !expectedViews.ContainsKey(k)))
        {
            differences.Add($"schemat: nadmiarowy widok {name}");
        }

        foreach (var (name, left) in expectedViews)
        {
            if (actualViews.TryGetValue(name, out var right) && !string.Equals(left.Command, right.Command, StringComparison.Ordinal))
            {
                differences.Add($"schemat: widok {name} ma inne polecenie SQL");
            }
        }
    }

    private static void CompareTable(ModelPackTable expected, ModelPackTable actual, Differences differences)
    {
        var path = "schemat: " + expected.Name;
        if (expected.Columns.Count != actual.Columns.Count)
        {
            differences.Add($"{path}: liczba kolumn {expected.Columns.Count} -> {actual.Columns.Count}");
        }

        var actualColumns = actual.Columns.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < expected.Columns.Count; i++)
        {
            var left = expected.Columns[i];
            if (!actualColumns.TryGetValue(left.Name, out var right))
            {
                differences.Add($"{path}: brak kolumny {left.Name}");
                continue;
            }

            var actualPosition = actual.Columns.ToList().IndexOf(right);
            if (actualPosition != i)
            {
                differences.Add($"{path}.{left.Name}: pozycja {i} -> {actualPosition}");
            }

            CompareColumn($"{path}.{left.Name}", left, right, differences);
        }

        var expectedColumnNames = expected.Columns.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var extra in actual.Columns.Where(c => !expectedColumnNames.Contains(c.Name)))
        {
            differences.Add($"{path}: nadmiarowa kolumna {extra.Name}");
        }

        CompareIndexes(path, expected, actual, differences);
        CompareKeys(path, expected, actual, differences);
    }

    private static void CompareColumn(string path, ModelPackColumn left, ModelPackColumn right, Differences differences)
    {
        Field(differences, path, "Type", left.Type, right.Type);
        Field(differences, path, "DefinedSize", left.DefinedSize, right.DefinedSize);
        Field(differences, path, "Precision", left.Precision, right.Precision);
        Field(differences, path, "NumericScale", left.NumericScale, right.NumericScale);
        Field(differences, path, "Nullable", left.Nullable, right.Nullable);
        Field(differences, path, "Autoincrement", left.Autoincrement, right.Autoincrement);
        Field(differences, path, "Seed", left.Seed, right.Seed);
        Field(differences, path, "Increment", left.Increment, right.Increment);
        Field(differences, path, "Default", left.Default, right.Default);
        Field(differences, path, "Description", left.Description, right.Description);
        Field(differences, path, "AllowZeroLength", left.AllowZeroLength, right.AllowZeroLength);
        Field(differences, path, "CompressedUnicode", left.CompressedUnicode, right.CompressedUnicode);
        Field(differences, path, "FixedLength", left.FixedLength, right.FixedLength);
        Field(differences, path, "Hyperlink", left.Hyperlink, right.Hyperlink);
        Field(differences, path, "OneBlobPerPage", left.OneBlobPerPage, right.OneBlobPerPage);
        Field(differences, path, "AutoGenerate", left.AutoGenerate, right.AutoGenerate);
        Field(differences, path, "IisamNotLastColumn", left.IisamNotLastColumn, right.IisamNotLastColumn);
        Field(differences, path, "ValidationRule", left.ValidationRule, right.ValidationRule);
        Field(differences, path, "ValidationText", left.ValidationText, right.ValidationText);
    }

    private static void CompareIndexes(string path, ModelPackTable expected, ModelPackTable actual, Differences differences)
    {
        var actualIndexes = actual.Indexes.ToDictionary(i => i.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var left in expected.Indexes)
        {
            var label = $"{path}: indeks {left.Name}";
            if (!actualIndexes.TryGetValue(left.Name, out var right))
            {
                differences.Add($"{label} nie istnieje");
                continue;
            }

            Field(differences, label, "PrimaryKey", left.PrimaryKey, right.PrimaryKey);
            Field(differences, label, "Unique", left.Unique, right.Unique);
            Field(differences, label, "IndexNulls", left.IndexNulls, right.IndexNulls);
            Field(differences, label, "Columns", Describe(left.Columns), Describe(right.Columns));
        }

        var expectedNames = expected.Indexes.Select(i => i.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var extra in actual.Indexes.Where(i => !expectedNames.Contains(i.Name)))
        {
            differences.Add($"{path}: nadmiarowy indeks {extra.Name}");
        }
    }

    private static void CompareKeys(string path, ModelPackTable expected, ModelPackTable actual, Differences differences)
    {
        var actualKeys = actual.Keys.ToDictionary(k => k.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var left in expected.Keys)
        {
            var label = $"{path}: klucz {left.Name}";
            if (!actualKeys.TryGetValue(left.Name, out var right))
            {
                differences.Add($"{label} nie istnieje");
                continue;
            }

            Field(differences, label, "Type", left.Type, right.Type);
            Field(differences, label, "RelatedTable", left.RelatedTable, right.RelatedTable);
            Field(differences, label, "UpdateRule", left.UpdateRule, right.UpdateRule);
            Field(differences, label, "DeleteRule", left.DeleteRule, right.DeleteRule);
            Field(differences, label, "Enforced", left.Enforced, right.Enforced);
            Field(differences, label, "Columns", Describe(left.Columns), Describe(right.Columns));
        }

        var expectedNames = expected.Keys.Select(k => k.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var extra in actual.Keys.Where(k => !expectedNames.Contains(k.Name)))
        {
            differences.Add($"{path}: nadmiarowy klucz {extra.Name}");
        }
    }

    private static string Describe(IReadOnlyList<ModelPackIndexColumn> columns) =>
        string.Join(",", columns.Select(c => c.Name + (c.Descending ? " DESC" : string.Empty)));

    private static string Describe(IReadOnlyList<ModelPackKeyColumn> columns) =>
        string.Join(",", columns.Select(c => c.Name + "->" + c.RelatedColumn));

    private static void CompareData(ModelPack expected, ModelPack actual, Differences differences)
    {
        var expectedSchema = expected.Schema.Tables.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        var actualData = actual.Data.Tables.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        var expectedData = expected.Data.Tables.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);

        foreach (var name in expectedData.Keys.Where(k => !actualData.ContainsKey(k)))
        {
            differences.Add($"dane: brak danych tabeli {name}");
        }

        foreach (var name in actualData.Keys.Where(k => !expectedData.ContainsKey(k)))
        {
            differences.Add($"dane: nadmiarowe dane tabeli {name}");
        }

        foreach (var (name, left) in expectedData)
        {
            if (!actualData.TryGetValue(name, out var right))
            {
                continue;
            }

            var label = "dane: " + name;
            if (!left.Columns.SequenceEqual(right.Columns, StringComparer.OrdinalIgnoreCase))
            {
                differences.Add($"{label}: inne kolumny ({string.Join(",", left.Columns)} -> {string.Join(",", right.Columns)})");
                continue;
            }

            if (left.Rows.Count != right.Rows.Count)
            {
                differences.Add($"{label}: liczba wierszy {left.Rows.Count} -> {right.Rows.Count}");
                continue;
            }

            expectedSchema.TryGetValue(name, out var tableSchema);
            var leftRows = ModelPackValues.SortRows(tableSchema, left.Columns, left.Rows);
            var rightRows = ModelPackValues.SortRows(tableSchema, left.Columns, right.Rows);
            for (var r = 0; r < leftRows.Count; r++)
            {
                for (var c = 0; c < left.Columns.Count; c++)
                {
                    if (!ModelPackValues.AreEqual(leftRows[r][c], rightRows[r][c]))
                    {
                        differences.Add($"{label}: wiersz {r}, kolumna {left.Columns[c]}: {Show(leftRows[r][c])} -> {Show(rightRows[r][c])}");
                    }
                }
            }
        }
    }

    private static string Show(object? value) => value switch
    {
        null => "null",
        byte[] bytes => $"bin[{bytes.Length}]",
        string text => "\"" + (text.Length > 40 ? text[..40] + "..." : text) + "\"",
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    private static void Field<T>(Differences differences, string path, string name, T left, T right)
    {
        if (!EqualityComparer<T>.Default.Equals(left, right))
        {
            differences.Add($"{path}.{name}: {left?.ToString() ?? "null"} -> {right?.ToString() ?? "null"}");
        }
    }

    private sealed class Differences(int limit)
    {
        private readonly List<string> _items = [];
        private int _total;

        public void Add(string message)
        {
            _total++;
            if (_items.Count < limit)
            {
                _items.Add(message);
            }
        }

        public List<string> Finish()
        {
            if (_total > _items.Count)
            {
                _items.Add($"... pominięto {_total - _items.Count} kolejnych różnic (łącznie {_total})");
            }

            return _items;
        }
    }
}
