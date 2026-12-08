using System.Globalization;
using System.Text;

namespace VisiLogicGenerators.Core.Operands;

/// <summary>Pełna przestrzeń opisów operandów (8192 adresy × 17 typów) do importu w VisiLogic.</summary>
public sealed class OperandsSheet
{
    private readonly Dictionary<string, string[]> _grid = OperandsCsvFormat.Columns
        .Skip(1)
        .ToDictionary(column => column, _ => new string[OperandsCsvFormat.AddressCount], StringComparer.Ordinal);

    public string? Get(string type, int address) => Column(type)[CheckAddress(type, address)];

    public void Set(string type, int address, string? description)
    {
        var key = NormalizeType(type);
        Column(key)[CheckAddress(key, address)] =
            OperandsCsvFormat.SanitizeDescription(description, OperandsCsvFormat.SystemColumns.Contains(key));
    }

    /// <summary>Wczytuje istniejący plik (np. szablon z fabrycznymi opisami SB/SI/SL/SDW).</summary>
    public static OperandsSheet Load(TextReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var sheet = new OperandsSheet();

        var header = reader.ReadLine();
        if (header is null || header.TrimEnd(OperandsCsvFormat.Delimiter) != OperandsCsvFormat.Header)
        {
            throw new InvalidDataException($"Nagłówek CSV niezgodny ze specyfikacją: '{header}'.");
        }

        var lineNumber = 1;
        while (reader.ReadLine() is { } line)
        {
            lineNumber++;
            if (line.Length == 0)
            {
                continue;
            }

            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Wiersze danych kończą się przecinkiem, więc Split daje 19 elementów; ostatni jest pusty.
            var fields = line.Split(OperandsCsvFormat.Delimiter);
            if (fields.Length < OperandsCsvFormat.Columns.Count
                || !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var address)
                || address >= OperandsCsvFormat.AddressCount)
            {
                throw new InvalidDataException($"Wiersz {lineNumber}: niepoprawny format lub adres.");
            }

            for (var c = 1; c < OperandsCsvFormat.Columns.Count; c++)
            {
                if (fields[c].Length > 0)
                {
                    sheet._grid[OperandsCsvFormat.Columns[c]][address] = fields[c];
                }
            }
        }

        return sheet;
    }

    public void Save(TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        var row = new StringBuilder(256);

        writer.Write(OperandsCsvFormat.Header);
        writer.Write(OperandsCsvFormat.LineEnding);

        for (var address = 0; address < OperandsCsvFormat.AddressCount; address++)
        {
            row.Clear().Append(address.ToString(CultureInfo.InvariantCulture)).Append(OperandsCsvFormat.Delimiter);
            for (var c = 1; c < OperandsCsvFormat.Columns.Count; c++)
            {
                row.Append(_grid[OperandsCsvFormat.Columns[c]][address]).Append(OperandsCsvFormat.Delimiter);
            }

            writer.Write(row);
            writer.Write(OperandsCsvFormat.LineEnding);
        }
    }

    public void Save(string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var writer = new StreamWriter(path, append: false, OperandsCsvFormat.FileEncoding);
        Save(writer);
    }

    private string[] Column(string type) =>
        _grid.TryGetValue(NormalizeType(type), out var column)
            ? column
            : throw new ArgumentException($"Nieobsługiwany typ operandu: '{type}'.", nameof(type));

    private static string NormalizeType(string type) => type.Trim().ToUpperInvariant();

    private static int CheckAddress(string type, int address) =>
        (uint)address < OperandsCsvFormat.AddressCount
            ? address
            : throw new ArgumentOutOfRangeException(nameof(address), address, $"{type}: dozwolony zakres 0..{OperandsCsvFormat.AddressCount - 1}.");
}
