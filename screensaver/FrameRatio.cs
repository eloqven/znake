using System;
using System.Globalization;
using System.Numerics;

namespace Znake
{
    // Exact decimal/fraction input, no accumulated floating-point error.
    internal sealed class FrameRatio
    {
        private readonly BigInteger numerator, denominator;
        private FrameRatio(BigInteger n, BigInteger d)
        {
            var gcd = BigInteger.GreatestCommonDivisor(n, d);
            numerator = n / gcd; denominator = d / gcd;
        }
        internal static bool PositiveFinite(double x) { return x > 0 && !Double.IsInfinity(x) && !Double.IsNaN(x); }
        internal static FrameRatio Parse(string text)
        {
            var parts = (text ?? "").Trim().Split('/');
            if (parts.Length > 2) throw new FormatException("Ticks/frame must be a positive number or fraction.");
            BigInteger n, d, n2, d2;
            DecimalParts(parts[0], out n, out d);
            if (parts.Length == 2) { DecimalParts(parts[1], out n2, out d2); n *= d2; d *= n2; }
            var result = new FrameRatio(n, d);
            if (!PositiveFinite(result.Value)) throw new FormatException("Ticks/frame must be positive and finite.");
            return result;
        }
        private static void DecimalParts(string text, out BigInteger n, out BigInteger d)
        {
            text = text.Trim();
            double value;
            BigInteger integer;
            if (BigInteger.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out integer))
            {
                if (integer <= 0) throw new FormatException("Ticks/frame must be positive.");
                n = integer; d = BigInteger.One; return;
            }
            if (!Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !PositiveFinite(value))
                throw new FormatException("Ticks/frame must be positive and finite.");
            if (text.StartsWith("+")) text = text.Substring(1);
            int e = text.IndexOfAny(new[] {'e','E'}), exponent = 0;
            if (e >= 0) { exponent = Int32.Parse(text.Substring(e+1), CultureInfo.InvariantCulture); text = text.Substring(0,e); }
            int dot = text.IndexOf('.');
            int decimals = dot < 0 ? 0 : text.Length-dot-1;
            n = BigInteger.Parse(text.Replace(".",""), CultureInfo.InvariantCulture); d = BigInteger.One;
            int scale = checked(decimals-exponent);
            if (scale >= 0) d = BigInteger.Pow(10,scale); else n *= BigInteger.Pow(10,-scale);
        }
        internal double Value { get { return Math.Exp(BigInteger.Log(numerator)-BigInteger.Log(denominator)); } }
        public override string ToString()
        {
            return numerator.ToString(CultureInfo.InvariantCulture) + (denominator.IsOne ? "" : "/" + denominator.ToString(CultureInfo.InvariantCulture));
        }
        // First frame whose uncapped mapped tick is >= relativeTick.
        internal long FirstFrame(long relativeTick)
        {
            if (relativeTick < 0) throw new ArgumentOutOfRangeException("relativeTick");
            BigInteger frame = (relativeTick * denominator + numerator - 1) / numerator;
            if (frame >= Int64.MaxValue) throw new InvalidOperationException("Export frame count exceeds the supported 64-bit range.");
            return (long)frame;
        }
        internal long FrameCount(long lastRelativeTick) { return checked(FirstFrame(lastRelativeTick)+1); }
        internal long TickAt(long frame, long lastRelativeTick)
        {
            if (frame < 0 || lastRelativeTick < 0) throw new ArgumentOutOfRangeException();
            return (long)BigInteger.Min(frame * numerator / denominator, lastRelativeTick);
        }
    }
}
