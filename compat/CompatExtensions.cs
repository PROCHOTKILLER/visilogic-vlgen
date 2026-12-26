using System.Runtime.CompilerServices;
using System.Text;

namespace Polyfills;

/// <summary>Members of .NET 10 that neither .NET Framework 4.8 nor the Polyfill package has.</summary>
/// <remarks>
/// [INTENT AND RATIONALE] The members have the names and parameters of the originals, so the sources stay the same as on
/// the test branch. The one exception is <c>SplitAndTrim</c>: <c>StringSplitOptions.TrimEntries</c> is an enum value and
/// cannot be added.
/// </remarks>
[Microsoft.CodeAnalysis.Embedded]
internal static class CompatExtensions
{
    extension(float)
    {
        public static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    extension(double)
    {
        public static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }

    extension(string)
    {
        /// <summary>Interpolated text formatted with the given culture.</summary>
        public static string Create(
            IFormatProvider? provider,
            [InterpolatedStringHandlerArgument(nameof(provider))] ref DefaultInterpolatedStringHandler handler) =>
            handler.ToStringAndClear();
    }

    extension(string text)
    {
        /// <summary>Only the ordinal comparison, which is what <c>Replace(string, string)</c> of .NET Framework does.</summary>
        public string Replace(string oldValue, string? newValue, StringComparison comparison) =>
            comparison == StringComparison.Ordinal
                ? text.Replace(oldValue, newValue)
                : throw new NotSupportedException(comparison.ToString());

        /// <summary><c>Split(separator, RemoveEmptyEntries | TrimEntries)</c>: trimmed parts without the empty ones.</summary>
        public string[] SplitAndTrim(char separator) =>
            [.. text.Split(separator).Select(part => part.Trim()).Where(part => part.Length > 0)];
    }

    extension(Path)
    {
        /// <summary>A path with a drive and a root (<c>C:\...</c>) or a UNC path.</summary>
        /// <remarks>
        /// [ERROR HANDLING AND EDGE CASES] Text with characters that are not allowed in a path gives false. .NET 10 does not
        /// look at them, but on .NET Framework every later call with such a path throws an exception.
        /// </remarks>
        public static bool IsPathFullyQualified(string path)
        {
            if (path.Length < 2 || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                return false;
            }

            if (IsSeparator(path[0]))
            {
                return path[1] == '?' || IsSeparator(path[1]);
            }

            return path.Length >= 3
                && path[1] == ':'
                && IsSeparator(path[2])
                && path[0] is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z');
        }
    }

    /// <summary>Appends interpolated text formatted with the given culture, and a line end.</summary>
    public static StringBuilder AppendLine(
        this StringBuilder builder,
        IFormatProvider? provider,
        [InterpolatedStringHandlerArgument(nameof(provider))] ref DefaultInterpolatedStringHandler handler) =>
        builder.AppendLine(handler.ToStringAndClear());

    private static bool IsSeparator(char character) =>
        character == Path.DirectorySeparatorChar || character == Path.AltDirectorySeparatorChar;
}
