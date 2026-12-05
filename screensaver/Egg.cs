using System.Runtime.Serialization;
using System.Numerics;

namespace Znake
{
    [DataContract]
    internal sealed class Egg
    {
        [DataMember] public Cell Position;
        [DataMember] public long DueUtcTicks;
        [DataMember] public SpeciesTemplate Parent;
        [DataMember(EmitDefaultValue = false)] public Rgb? LayingSkin;
        // Zero/zero denotes a historical one-square egg. New clutches divide a Fibonacci contribution exactly.
        [DataMember(EmitDefaultValue = false)] public int LitterSize = 0;
        [DataMember(EmitDefaultValue = false)] public int ContributionSquares = 0;
        internal BigInteger BabyUnits { get { return LitterSize == 0 ? LengthArithmetic.One :
            (ContributionSquares * LengthArithmetic.One) / LitterSize; } }
        internal bool ValidLitter { get { return (!LayingSkin.HasValue || LayingSkin.Value.IsValid()) &&
            ((LitterSize == 0 && ContributionSquares == 0) ||
            (LitterSize >= 1 && LitterSize <= 3 && ContributionSquares >= LitterSize &&
             Reproduction.ValidContribution(ContributionSquares))); } }

        public int? ReturnHeading(World world, Cell head, int heading)
        {
            int distance = world.BoardDistance(head, Position);
            if (distance == 0) return null;
            int? sidestep = null;
            for (int turn = -1; turn <= 1; turn++)
            {
                int nextHeading = (heading + turn + 4) % 4;
                Cell next = world.MoveDestination(head, nextHeading);
                if (!world.Contains(next)) continue;
                if (world.BoardDistance(next, Position) < distance) return nextHeading;
                if (turn != 0 && !sidestep.HasValue) sidestep = nextHeading;
            }
            return sidestep;
        }
    }
}
