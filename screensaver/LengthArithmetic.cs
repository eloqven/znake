using System;
using System.Globalization;
using System.Numerics;

namespace Znake
{
    // One fixed decimal lattice covers every finite IEEE double's shortest
    // round-trip decimal, including subnormals. No threshold or epsilon.
    internal static class LengthArithmetic
    {
        internal const int Scale = 340;
        internal static readonly BigInteger One = BigInteger.Pow(10, Scale);
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        internal static BigInteger Units(double value)
        {
            if (value < 0 || Double.IsNaN(value) || Double.IsInfinity(value))
                throw new ArgumentOutOfRangeException("value");
            if (value == Math.Truncate(value)) return new BigInteger(value) * One;
            string text = null;
            // .NET Framework R/G15 alone does not reliably choose the shortest
            // round-tripping value. Select the first precision that round-trips.
            for (int p = 1; p <= 17; p++)
            {
                text = value.ToString("G" + p.ToString(Inv), Inv);
                double parsed;
                if (Double.TryParse(text, NumberStyles.Float, Inv, out parsed) && parsed == value) break;
            }
            int e = text.IndexOfAny(new[] {'E','e'}), exponent = 0;
            if (e >= 0) { exponent = Int32.Parse(text.Substring(e+1), Inv); text = text.Substring(0,e); }
            int dot = text.IndexOf('.');
            int decimals = dot < 0 ? 0 : text.Length-dot-1;
            int power = checked(Scale + exponent - decimals);
            if (power < 0) throw new InvalidOperationException("Length scale cannot represent input.");
            return BigInteger.Parse(text.Replace(".",""), Inv) * BigInteger.Pow(10,power);
        }
        internal static double Fraction(BigInteger units)
        {
            if (units == One) return 1;
            if (units == 0) return 0;
            if (units < 0 || units > One) throw new ArgumentOutOfRangeException("units");
            double value = Double.Parse(units.ToString(Inv)+"e-"+Scale.ToString(Inv), NumberStyles.Float, Inv);
            // Presentation projection only: keep positive and strictly below 1.
            // Exact geometry never uses this rounded value.
            if (value == 0) return Double.Epsilon;
            if (value >= 1) return BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(1)-1);
            return value;
        }
        internal static string Encode(BigInteger? units)
        { return units.HasValue ? units.Value.ToString(Inv) : null; }
        internal static BigInteger? Decode(string text)
        {
            if (text == null) return null;
            BigInteger n;
            if (text.Length > Scale || !BigInteger.TryParse(text, NumberStyles.None, Inv, out n) ||
                n <= 0 || n >= One || n.ToString(Inv) != text) return BigInteger.MinusOne;
            return n;
        }
    }
}
