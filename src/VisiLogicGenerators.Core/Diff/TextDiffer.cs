using System.Text;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Operands;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Diff;

/// <summary>A block of changed lines; the start numbers are 1-based line numbers on each side.</summary>
public sealed record TextDiffHunk(int BaseStart, int FileStart, IReadOnlyList<string> Removed, IReadOnlyList<string> Added);

/// <summary>Line differences of two texts; <see cref="Approximate"/> is true when the changed part was too large to be matched.</summary>
public sealed record TextDiffReport(
    string Base,
    string File,
    int LinesAdded,
    int LinesRemoved,
    bool? Approximate,
    IReadOnlyList<TextDiffHunk> Hunks);

/// <summary>Line comparison of text files (.json, .csv, .xml).</summary>
public static class TextDiffer
{
    public const long MaxFileBytes = 64L * 1024 * 1024;

    // Limit of the LCS table (changed lines of one side times those of the other).
    private const long MaxCells = 4_000_000;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Compares two texts line by line; the kind of line ending is not a difference.</summary>
    public static TextDiffReport Compare(string baseName, string fileName, string before, string after)
    {
        ArgumentNullException.ThrowIfNull(baseName);
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var left = SplitLines(before);
        var right = SplitLines(after);

        var prefix = 0;
        while (prefix < left.Length && prefix < right.Length && string.Equals(left[prefix], right[prefix], StringComparison.Ordinal))
        {
            prefix++;
        }

        var suffix = 0;
        while (suffix < left.Length - prefix && suffix < right.Length - prefix
            && string.Equals(left[^(suffix + 1)], right[^(suffix + 1)], StringComparison.Ordinal))
        {
            suffix++;
        }

        var a = left[prefix..^suffix];
        var b = right[prefix..^suffix];
        var hunks = new List<TextDiffHunk>();
        bool? approximate = null;
        if ((long)a.Length * b.Length > MaxCells)
        {
            approximate = true;
            hunks.Add(new TextDiffHunk(prefix + 1, prefix + 1, a, b));
        }
        else if (a.Length + b.Length > 0)
        {
            Match(a, b, prefix, hunks);
        }

        return new TextDiffReport(
            baseName,
            fileName,
            hunks.Sum(h => h.Added.Count),
            hunks.Sum(h => h.Removed.Count),
            approximate,
            hunks);
    }

    /// <summary>UTF-8 or UTF-16 by the byte order mark, otherwise strict UTF-8, otherwise Windows-1250.</summary>
    public static string DecodeText(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data is [0xEF, 0xBB, 0xBF, ..])
        {
            return Encoding.UTF8.GetString(data, 3, data.Length - 3);
        }

        if (data is [0xFF, 0xFE, ..])
        {
            return Encoding.Unicode.GetString(data, 2, data.Length - 2);
        }

        if (data is [0xFE, 0xFF, ..])
        {
            return Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2);
        }

        try
        {
            return StrictUtf8.GetString(data);
        }
        catch (DecoderFallbackException)
        {
            // Reading the property registers the code page provider.
            _ = OperandsCsvFormat.FileEncoding;
            return Encoding.GetEncoding(1250).GetString(data);
        }
    }

    /// <summary>Reads and decodes a text file; files above <see cref="MaxFileBytes"/> are rejected.</summary>
    public static string ReadText(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (new FileInfo(path).Length > MaxFileBytes)
        {
            throw new InvalidDataException(Msg.Format(CoreText.TextDiff_TooLarge, MaxFileBytes));
        }

        return DecodeText(System.IO.File.ReadAllBytes(path));
    }

    private static string[] SplitLines(string text)
    {
        if (text.Length == 0)
        {
            return [];
        }

        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (normalized.EndsWith('\n'))
        {
            normalized = normalized[..^1];
        }

        return normalized.Split('\n');
    }

    // [ALGORITHM AND MATH]
    // Longest common subsequence: table[i, j] is its length for a[i..] and b[j..] (stored as one array, row by row). The walk
    // from the start keeps equal lines and collects the others into hunks, removals first when both choices are equally good.
    private static void Match(string[] a, string[] b, int offset, List<TextDiffHunk> hunks)
    {
        var width = b.Length + 1;
        var table = new int[(a.Length + 1) * width];
        for (var i = a.Length - 1; i >= 0; i--)
        {
            for (var j = b.Length - 1; j >= 0; j--)
            {
                table[(i * width) + j] = string.Equals(a[i], b[j], StringComparison.Ordinal)
                    ? table[((i + 1) * width) + j + 1] + 1
                    : Math.Max(table[((i + 1) * width) + j], table[(i * width) + j + 1]);
            }
        }

        var removed = new List<string>();
        var added = new List<string>();
        var x = 0;
        var y = 0;
        var startX = 0;
        var startY = 0;
        while (x < a.Length || y < b.Length)
        {
            if (x < a.Length && y < b.Length && string.Equals(a[x], b[y], StringComparison.Ordinal))
            {
                Flush();
                x++;
                y++;
                continue;
            }

            if (removed.Count + added.Count == 0)
            {
                startX = x;
                startY = y;
            }

            if (y >= b.Length || (x < a.Length && table[((x + 1) * width) + y] >= table[(x * width) + y + 1]))
            {
                removed.Add(a[x++]);
            }
            else
            {
                added.Add(b[y++]);
            }
        }

        Flush();

        void Flush()
        {
            if (removed.Count + added.Count == 0)
            {
                return;
            }

            hunks.Add(new TextDiffHunk(offset + startX + 1, offset + startY + 1, [.. removed], [.. added]));
            removed.Clear();
            added.Clear();
        }
    }
}
