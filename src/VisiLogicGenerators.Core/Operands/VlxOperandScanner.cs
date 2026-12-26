using System.Data.OleDb;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Operands;

/// <summary>An operand occurring in a .vlx file (VisiLogic type code + address) with an optional description.</summary>
public sealed record VlxOperandUsage(int TypeCode, int Address, string? Description);

/// <summary>Summary of scanning a directory of .vlx files.</summary>
public sealed record VlxScanSummary(int Files, int DescriptionsImported, int AutoNamed);

/// <summary>Completes the operand sheet with descriptions and names of operands used in .vlx subroutines.</summary>
public static class VlxOperandScanner
{
    // [ARCHITECTURE AND ADR]
    // Type codes from the expimp_Ldr* tables; system operands (SB/SI/SL/SDW) are skipped, their descriptions come from the template.
    private static readonly Dictionary<int, string> TypeColumns = new()
    {
        [1] = "MB",
        [3] = "MI",
        [5] = "ML",
        [7] = "MF",
        [9] = "I",
        [10] = "O",
        [11] = "T",
        [12] = "C",
        [16] = "MDW",
    };

    /// <summary>Returns the .vlx files of the given file or directory (recursively), sorted.</summary>
    public static IReadOnlyList<string> FindFiles(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (File.Exists(path))
        {
            return [Path.GetFullPath(path)];
        }

        if (!Directory.Exists(path))
        {
            throw new DirectoryNotFoundException(Msg.Format(CoreText.Operands_VlxPathNotFound, path));
        }

        // [ERROR HANDLING AND EDGE CASES]
        // On .NET Framework a pattern with a three-character extension also matches longer ones (.vlxbak).
        return Directory.EnumerateFiles(path, "*.vlx", SearchOption.AllDirectories)
            .Where(file => string.Equals(Path.GetExtension(file), ".vlx", StringComparison.OrdinalIgnoreCase))
            .Select(Path.GetFullPath)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Scans the .vlx files and completes the sheet; <paramref name="autoNameMissing"/> names operands without a description <c>Auto_TYPE_address</c>.</summary>
    public static VlxScanSummary Scan(OperandsSheet sheet, string path, VisiLogicDatabaseOptions database, bool autoNameMissing)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(database);

        var files = FindFiles(path);
        var imported = 0;
        var named = 0;
        foreach (var file in files)
        {
            var (described, used) = ReadFile(database, file);
            var (i, n) = Apply(sheet, described, used, autoNameMissing);
            imported += i;
            named += n;
        }

        return new VlxScanSummary(files.Count, imported, named);
    }

    /// <summary>Pure sheet completion logic (testable without a Jet database).</summary>
    public static (int Imported, int AutoNamed) Apply(
        OperandsSheet sheet,
        IEnumerable<VlxOperandUsage> described,
        IEnumerable<VlxOperandUsage> used,
        bool autoNameMissing)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(described);
        ArgumentNullException.ThrowIfNull(used);

        var imported = 0;
        foreach (var item in described)
        {
            if (!TryResolve(item, out var column) || string.IsNullOrWhiteSpace(item.Description))
            {
                continue;
            }

            // [INTENT AND RATIONALE]
            // The scan never overwrites descriptions given by the user: it only fills empty fields.
            if (string.IsNullOrWhiteSpace(sheet.Get(column, item.Address)))
            {
                sheet.Set(column, item.Address, item.Description);
                imported++;
            }
        }

        var named = 0;
        if (autoNameMissing)
        {
            foreach (var item in used)
            {
                if (TryResolve(item, out var column) && string.IsNullOrWhiteSpace(sheet.Get(column, item.Address)))
                {
                    sheet.Set(column, item.Address, $"Auto_{column}_{item.Address}");
                    named++;
                }
            }
        }

        return (imported, named);
    }

    private static bool TryResolve(VlxOperandUsage item, out string column)
    {
        column = string.Empty;
        if (item.Address is < 0 or >= OperandsCsvFormat.AddressCount || !TypeColumns.TryGetValue(item.TypeCode, out var resolved))
        {
            return false;
        }

        column = resolved;
        return true;
    }

    /// <summary>Reads described operands (<c>expimp_LdrOperands</c>) and operands used in elements (<c>expimp_LdrElmsOprs</c>).</summary>
    public static (IReadOnlyList<VlxOperandUsage> Described, IReadOnlyList<VlxOperandUsage> Used) ReadFile(
        VisiLogicDatabaseOptions database, string vlxPath)
    {
        ArgumentNullException.ThrowIfNull(database);
        using var connection = database.OpenConnection(vlxPath, readOnly: true);

        var described = new List<VlxOperandUsage>();
        using (var command = new OleDbCommand("SELECT OprndType, OprndAddress, OprndDescription FROM expimp_LdrOperands", connection))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                if (reader.IsDBNull(0) || reader.IsDBNull(1))
                {
                    continue;
                }

                described.Add(new VlxOperandUsage(
                    Convert.ToInt32(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture),
                    Convert.ToInt32(reader.GetValue(1), System.Globalization.CultureInfo.InvariantCulture),
                    reader.IsDBNull(2) ? null : reader.GetString(2)));
            }
        }

        var used = new List<VlxOperandUsage>();
        using (var command = new OleDbCommand("SELECT DISTINCT Elmnt_Oprnd_Type, Elmnt_Oprnd_Adrs FROM expimp_LdrElmsOprs", connection))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                if (reader.IsDBNull(0) || reader.IsDBNull(1))
                {
                    continue;
                }

                used.Add(new VlxOperandUsage(
                    Convert.ToInt32(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture),
                    Convert.ToInt32(reader.GetValue(1), System.Globalization.CultureInfo.InvariantCulture),
                    null));
            }
        }

        return (described, used);
    }
}
