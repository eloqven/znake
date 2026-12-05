using System;

namespace Znake
{
    internal static class Reproduction
    {
        internal static bool ValidThreshold(int threshold)
        {
            return threshold == 0 || threshold == 5 || threshold == 8 ||
                threshold == 13 || threshold == 21 || threshold == 34;
        }

        // Cumulative probability of eligibility at each full physical Fibonacci length.
        // One roll is stored per growth cycle. No time-step probability amplification.
        internal static int Threshold(double fertility, double roll)
        {
            double f = Numbers.Signed(fertility);
            if (f < 0) return roll < -f ? 34 : 21;
            if (roll < 0.01 * f) return 5;
            if (roll < 0.12 * f) return 8;
            if (roll < 0.75 * f) return 13;
            return 21;
        }

        internal static int Litter(int length, double roll)
        {
            double twins, triplets;
            if (length < 8) { twins = 0; triplets = 0; }
            else if (length < 13) { twins = 0.02; triplets = 0; }
            else if (length < 21) { twins = 0.08; triplets = 0.01; }
            else if (length < 34) { twins = 0.20; triplets = 0.03; }
            else if (length < 55) { twins = 0.32; triplets = 0.08; }
            else if (length < 89) { twins = 0.42; triplets = 0.15; }
            else { twins = 0.45; triplets = 0.30; }
            return roll < triplets ? 3 : roll < triplets + twins ? 2 : 1;
        }

        // Partition the largest fully reached Fibonacci milestone into its predecessors.
        // The extra mass above the milestone stays with the mother, as does any remainder.
        // Equal siblings share the contribution on the engine exact decimal lattice.
        internal static int Contribution(int length)
        {
            if (length < 5) throw new ArgumentOutOfRangeException();
            long previous = 3, current = 5;
            while (previous + current <= length)
            {
                long next = previous + current;
                previous = current;
                current = next;
            }
            return checked((int)(current - previous));
        }
        internal static bool ValidContribution(int squares)
        {
            long a=2,b=3;
            while(a<squares){long n=a+b;a=b;b=n;}
            return a==squares;
        }
    }
}
