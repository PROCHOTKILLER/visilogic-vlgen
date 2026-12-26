using System.Globalization;
using System.Numerics;
using System.Text;

namespace Polyfills;

/// <summary>Text of a floating-point number as .NET 10 writes it: the fewest digits that read back as the same value.</summary>
/// <remarks>
/// [WARNINGS AND CONSEQUENCES] On .NET Framework <c>ToString()</c> drops digits (seven for float, fifteen for double), and
/// System.Text.Json always writes nine or seventeen of them (12.3 becomes 12.3000002). Both would make the output of this
/// version differ from the .NET 10 one.
/// </remarks>
[Microsoft.CodeAnalysis.Embedded]
internal static class RoundTripText
{
    // .NET 10 switches to the exponent notation when the integer part has more digits than this.
    private const int FloatIntegerDigits = 9;
    private const int DoubleIntegerDigits = 17;

    /// <summary>Culture-independent text of the value; the text of a finite value is also a valid JSON number.</summary>
    /// <param name="value">The value.</param>
    public static string Format(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        int bits = BitConverter.ToInt32(BitConverter.GetBytes(value), 0);
        int fraction = bits & 0x7FFFFF;
        int exponent = (bits >> 23) & 0xFF;
        return exponent == 0
            ? Format(bits < 0, fraction, -149, false, FloatIntegerDigits)
            : Format(bits < 0, fraction | 0x800000, exponent - 150, fraction == 0 && exponent > 1, FloatIntegerDigits);
    }

    /// <summary>Culture-independent text of the value; the text of a finite value is also a valid JSON number.</summary>
    /// <param name="value">The value.</param>
    public static string Format(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        long bits = BitConverter.DoubleToInt64Bits(value);
        long fraction = bits & 0xFFFFFFFFFFFFFL;
        int exponent = (int)(bits >> 52) & 0x7FF;
        return exponent == 0
            ? Format(bits < 0, fraction, -1074, false, DoubleIntegerDigits)
            : Format(bits < 0, fraction | (1L << 52), exponent - 1075, fraction == 0 && exponent > 1, DoubleIntegerDigits);
    }

    /// <summary>Text of <c>mantissa * 2^exponent</c>.</summary>
    /// <param name="negative">The number has a minus sign.</param>
    /// <param name="mantissa">Mantissa with the hidden bit.</param>
    /// <param name="exponent">Binary exponent of the lowest mantissa bit.</param>
    /// <param name="closerBelow">The number is a power of two, so its lower neighbour is only half as far away.</param>
    /// <param name="integerDigits">Most digits of the integer part before the exponent notation is used.</param>
    /// <remarks>
    /// [ALGORITHM AND MATH] Exact digit generation of Steele and White on whole numbers. The number is
    /// <c>remainder / scale</c>, and <c>below</c> and <c>above</c> are the distances to the middle between it and its
    /// neighbours. Any text inside that range reads back as the same number, so generation stops at the first digit that
    /// enters it. The number formatting of .NET Framework cannot do this: it rounds twice and gives 1364332.3 instead of 1364332.2.
    /// </remarks>
    private static string Format(bool negative, long mantissa, int exponent, bool closerBelow, int integerDigits)
    {
        string sign = negative ? "-" : string.Empty;
        if (mantissa == 0)
        {
            return sign + "0";
        }

        // A text exactly in the middle between two numbers is read as the one with the even mantissa.
        bool even = mantissa % 2 == 0;
        int margin = closerBelow ? 2 : 1;
        BigInteger remainder = new BigInteger(mantissa) * 2 * margin << Math.Max(exponent, 0);
        BigInteger scale = new BigInteger(2 * margin) << Math.Max(-exponent, 0);
        BigInteger below = BigInteger.One << Math.Max(exponent, 0);
        BigInteger above = below * margin;

        // Position of the decimal point: the number is 0.d1d2d3... * 10^point.
        int point = 0;
        while (remainder + above > scale)
        {
            scale *= 10;
            point++;
        }

        while ((remainder + above) * 10 <= scale)
        {
            remainder *= 10;
            below *= 10;
            above *= 10;
            point--;
        }

        var digits = new StringBuilder();
        while (true)
        {
            int digit = (int)BigInteger.DivRem(remainder * 10, scale, out remainder);
            below *= 10;
            above *= 10;
            int toLow = remainder.CompareTo(below);
            int toHigh = (remainder + above).CompareTo(scale);
            bool low = toLow < 0 || (even && toLow == 0);
            bool high = toHigh > 0 || (even && toHigh == 0);
            if (!low && !high)
            {
                digits.Append((char)('0' + digit));
                continue;
            }

            int half = (remainder * 2).CompareTo(scale);
            bool roundUp = low == high ? half > 0 || (half == 0 && digit % 2 == 1) : high;
            digits.Append((char)('0' + digit + (roundUp ? 1 : 0)));
            break;
        }

        return sign + Layout(digits.ToString(), point, integerDigits);
    }

    private static string Layout(string digits, int point, int integerDigits)
    {
        if (point > Math.Max(digits.Length, integerDigits) || point < -3)
        {
            int exponent = point - 1;
            return digits.Substring(0, 1)
                + (digits.Length > 1 ? "." + digits.Substring(1) : string.Empty)
                + (exponent < 0 ? "E-" : "E+")
                + Math.Abs(exponent).ToString("00", CultureInfo.InvariantCulture);
        }

        if (point <= 0)
        {
            return "0." + new string('0', -point) + digits;
        }

        return digits.Length <= point
            ? digits.PadRight(point, '0')
            : digits.Substring(0, point) + "." + digits.Substring(point);
    }
}
