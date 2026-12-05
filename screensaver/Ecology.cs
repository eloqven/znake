using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Znake
{
    [DataContract]
    internal sealed class VineSquare
    {
        [DataMember] public Cell Position;
        [DataMember] public Rgb Tone;
        [DataMember] public double Nutrients;
        [DataMember] public double Peak;

        public VineSquare(Cell point, Rgb tone, double nutrients)
        {
            Position = point;
            Tone = tone;
            Nutrients = nutrients;
            Peak = nutrients;
        }

        public Tint ColorTrace()
        {
            return new Tint(Tone, 0.38 * Numbers.Unit(Nutrients / Peak));
        }
    }

    [DataContract]
    internal sealed class Vine
    {
        [DataMember] public long Id;
        [DataMember] public Genome Genes;
        [DataMember] public List<VineSquare> Squares = new List<VineSquare>();
        [DataMember] public Rgb FruitColor;
        [DataMember] public double NextFruitIn;
        [DataMember(EmitDefaultValue = false)] public bool Inactive;
        [DataMember(EmitDefaultValue = false)] public Cell? LastSquare1;
        [DataMember(EmitDefaultValue = false)] public Cell? LastSquare2;
        [DataMember(EmitDefaultValue = false)] public double TurnsSinceFruitOrDeath;

        public Vine(long id, Genome genes, Rgb color)
        {
            Id = id;
            Genes = genes;
            FruitColor = color;
            NextFruitIn = 3;
        }

        public double Nutrition { get { return Squares.Sum(square => square.Nutrients); } }
    }

    [DataContract]
    internal sealed class Fruit
    {
        [DataMember] public long Id;
        [DataMember] public long VineId;
        [DataMember] public Cell Position;
        [DataMember] public Rgb Tone;
        [DataMember] public Genome Genes;
        [DataMember] public double Remaining;
        [DataMember(EmitDefaultValue = false)] public bool Antifruit;

        public Fruit(long id, Vine vine, Cell point, double remaining)
        {
            Id = id;
            VineId = vine.Id;
            Position = point;
            Tone = vine.FruitColor;
            Genes = vine.Genes.Copy();
            Remaining = remaining;
        }

        public Fruit(long id, Snake maker, Cell point, double remaining)
        {
            Id = id;
            Position = point;
            Tone = new Rgb(1 - maker.Skin.R, 1 - maker.Skin.G, 1 - maker.Skin.B);
            Genes = maker.Genes.Copy();
            Remaining = remaining;
            Antifruit = true;
        }
    }

    internal static class Ecology
    {
        private const double FruitNutrients = 1;
        private const double MinimumSquareNutrients = 0.00005;
        private const double VineDeathSnakeChance = 1.0 / 987.0;

        public static double LifeInfluence(Genome genome, double night)
        {
            return Numbers.Unit(0.015 + 0.027 * genome.Express(Gene.Imprint, 0, night));
        }

        public static void TintField(World world, ColorField field, double night)
        {
            foreach (Vine vine in world.Vines)
            {
                if (world.WidgetSquare != 0 && !IsActive(vine)) continue;
                foreach (VineSquare square in vine.Squares)
                    field.Add(square.Position, square.ColorTrace(), false);
            }
            foreach (Fruit fruit in world.Fruits)
                field.Add(fruit.Position, new Tint(fruit.Tone, LifeInfluence(fruit.Genes, night)), false);
        }

        public static bool IsActive(Vine vine)
        {
            if (vine.Inactive || vine.Squares.Count < 2) return false;
            var cells = new HashSet<Cell>(vine.Squares.Select(square => square.Position));
            return cells.Any(point => Cell.Directions.Any(direction => cells.Contains(point.Move(direction))));
        }

        public static bool Eat(World world, Snake snake, Cell point, double night = 0)
        {
            int index = world.Fruits.FindIndex(fruit => fruit.Position.Equals(point));
            if (index < 0) return false;
            Fruit meal = world.Fruits[index];
            world.Fruits.RemoveAt(index);
            world.AwardFruitGrowth(snake);
            if (snake.Sensitivity == ColorChannels.None) return true;
            bool poisonous = !snake.MatchesFruitColor(meal.Tone);
            snake.SampleFruit(meal.Tone, poisonous, night, world.WidgetSquare != 0);
            if (world.WidgetSquare != 0)
            {
                snake.LastFruitTick = world.Ticks;
                snake.LastFruitWasPoisonous = poisonous;
            }
            return true;
        }

        internal static void DropAntifruit(World world, Snake maker, double night)
        {
            Cell head = maker.Body[0];
            Cell rear = head.Move(Cell.Directions[(maker.Heading + 2) % Cell.Directions.Length]);
            Func<Cell, bool> available = cell => world.Contains(cell) &&
                !world.Fruits.Any(fruit => fruit.Position.Equals(cell));
            Cell? point = available(rear) ? (Cell?)rear : FreeNeighbor(head, available);
            if (point.HasValue)
                world.Fruits.Add(new Fruit(world.NewId(), maker, point.Value,
                    62 + 24 * maker.EffectiveGene(Gene.StressCapacity, night)));
        }

        public static void Advance(World world, double seconds, double night)
        {
            var random = new SaverRandom(world.RandomState);
            Advance(world, seconds, night, random);
            world.RandomState = random.State;
        }

        internal static void Advance(World world, double seconds, double night, SaverRandom random)
        {
            foreach (Fruit fruit in world.Fruits) fruit.Remaining -= seconds;
            world.Fruits.RemoveAll(fruit => fruit.Remaining <= 0);
            GerminateExteriorFruit(world, night);

            foreach (Vine vine in world.Vines)
            {
                bool active = world.WidgetSquare == 0 || IsActive(vine);
                int fruits = world.Fruits.Count(fruit => fruit.VineId == vine.Id);
                double decay = (active ? DecayRate(vine.Genes, night, fruits) : 0.05) * seconds * (world.VineShrinkRate ?? 1.0);

                double recovery = world.VineRegeneration && active && fruits == 0 && world.Field != null
                    ? Math.Max(0, vine.Genes.Express(Gene.SquareRecovery, 0, night)) : 0;

                // Track squares lost this turn so the vine remembers its last 2 squares.
                var removedSquares = new List<VineSquare>();
                foreach (VineSquare square in vine.Squares)
                {
                    square.Nutrients = Math.Max(0, square.Nutrients - square.Peak * decay);
                    if (recovery > 0 && world.Field.Contains(square.Position))
                    {
                        double compatibility = Numbers.Unit(1 - Rgb.Distance(square.Tone, world.Field.BackgroundAt(square.Position)));
                        double fraction = Numbers.Unit(recovery * compatibility * seconds);
                        square.Nutrients = Math.Min(square.Peak, square.Nutrients + square.Peak * fraction);
                    }
                    if (square.Nutrients <= MinimumSquareNutrients)
                        removedSquares.Add(square);
                }
                foreach (VineSquare square in removedSquares)
                    RemoveSquare(vine, square);

                if (fruits > 0) vine.TurnsSinceFruitOrDeath = 0;
                else vine.TurnsSinceFruitOrDeath += seconds;

                // Vines never die — they only shrink. An empty vine persists and may birth a snake.
                // Rebirth must be checked before the widget inactivity gate: an empty vine is
                // inactive by definition but still retains its final two coordinates.
                if (vine.Squares.Count == 0)
                {
                    Cell head, tail;
                    int heading;
                    if (TryRebirthBody(world, vine, out head, out tail, out heading) &&
                        random.Next() < VineDeathSnakeChance)
                    {
                        SpawnSnakeFromVine(world, vine, head, tail, heading);
                        // Consume this footprint once. Keep the owner record for
                        // surviving fruits; new tissue can establish a new footprint.
                        vine.LastSquare1 = vine.LastSquare2 = null;
                    }
                    continue;
                }

                if (world.WidgetSquare != 0 && !IsActive(vine))
                {
                    vine.Inactive = true;
                    continue;
                }

                vine.NextFruitIn = Math.Max(0, vine.NextFruitIn - seconds);
                if (vine.NextFruitIn == 0)
                    MakeFruit(world, vine, night);
            }

            // Vines are never removed for having zero squares; they persist as potential snake sources.
            world.Vines.RemoveAll(vine => vine.Genes == null || !vine.FruitColor.IsValid());
        }

        private static bool TryRebirthBody(World world, Vine vine, out Cell head, out Cell tail, out int heading)
        {
            head = tail = default(Cell); heading = 0;
            if (!vine.LastSquare1.HasValue || !vine.LastSquare2.HasValue) return false;
            head = vine.LastSquare1.Value;
            Cell remembered = vine.LastSquare2.Value;
            if (!world.Contains(head))
            {
                if (!world.Contains(remembered)) return false;
                Cell oldHead = head; head = remembered; remembered = oldHead;
            }
            int best = Int32.MaxValue;
            for (int direction = 0; direction < Cell.Directions.Length; direction++)
            {
                Cell adjacent = world.MoveDestination(head, direction);
                if (!world.Contains(adjacent) || adjacent.Equals(head)) continue;
                int distance = world.BoardDistance(adjacent, remembered);
                if (distance >= best) continue;
                best = distance;
                tail = adjacent;
                heading = (direction + 2) % Cell.Directions.Length;
            }
            return best != Int32.MaxValue;
        }

        private static void SpawnSnakeFromVine(World world, Vine vine, Cell square1, Cell square2, int heading)
        {
            var body = new List<Cell> { square1, square2 };
            var snake = new Snake(world.NewId(), false, vine.Genes.Copy(), vine.FruitColor, body, heading)
            {
                StaysInArena = world.WidgetSquare != 0,
                Speed = 1
            };
            // Rebirth is exact inheritance. Avoid a mutation draw here: the previous null
            // RNG crashed the tick, while a new draw would perturb deterministic replay state.
            if (world.NextLayerOrder > 0) world.PlaceInitialLayers(snake);
            world.Snakes.Add(snake);
        }

        private static double DecayRate(Genome genes, double night, int fruits)
        {
            double rate = 0.005 + 0.024 * genes.Express(Gene.ColorDrift, 0, night);
            double protection = fruits >= 2 ? 1.45 + 3.6 * genes.Express(Gene.StressCapacity, 0, night) : 1;
            return rate / protection;
        }

        private static bool FreeFruitCell(World world, Cell point)
        {
            return world.Contains(point) && !world.IsOccupied(point) &&
                !world.Fruits.Any(fruit => fruit.Position.Equals(point));
        }

        private static void MakeFruit(World world, Vine vine, double night)
        {
            double capacity = vine.Genes.Express(Gene.StressCapacity, 0, night);
            vine.NextFruitIn = 2 + 4 * (1 - Numbers.Unit(capacity));
            double stock = vine.Nutrition;
            if (stock < FruitNutrients) return;

            Cell? point = null;
            foreach (VineSquare square in vine.Squares)
            {
                if (FreeFruitCell(world, square.Position)) { point = square.Position; break; }
            }
            if (!point.HasValue)
                point = ExteriorFruitCell(world, vine);
            if (!point.HasValue) return;

            double remaining = (stock - FruitNutrients) / stock;
            foreach (VineSquare square in vine.Squares) square.Nutrients *= remaining;
            foreach (VineSquare square in vine.Squares.Where(square => square.Nutrients <= MinimumSquareNutrients).ToArray())
                RemoveSquare(vine, square);
            world.Fruits.Add(new Fruit(world.NewId(), vine, point.Value, 62 + 24 * capacity));
        }

        // Preserve the established one-cell fallback for a temporarily blocked vine.
        // Once every tissue cell carries fruit, search in breadth-first order through
        // surviving fruit of this vine, extending the fruit frontier one cell at a time.
        private static Cell? ExteriorFruitCell(World world, Vine vine)
        {
            var tissue = new HashSet<Cell>(world.Vines.SelectMany(v => v.Squares).Select(s => s.Position));
            var fruitCells = new HashSet<Cell>(world.Fruits.Select(f => f.Position));
            var ownExterior = new HashSet<Cell>(world.Fruits.Where(f => !f.Antifruit &&
                f.VineId == vine.Id && !tissue.Contains(f.Position)).Select(f => f.Position));
            bool saturated = vine.Squares.All(s => fruitCells.Contains(s.Position));
            var visited = new HashSet<Cell>();
            var frontier = new Queue<Cell>();
            foreach (VineSquare square in vine.Squares)
                if (visited.Add(square.Position)) frontier.Enqueue(square.Position);
            while (frontier.Count > 0)
            {
                Cell origin = frontier.Dequeue();
                foreach (Cell direction in Cell.Directions)
                {
                    Cell next = origin.Move(direction);
                    if (!world.Contains(next) || tissue.Contains(next) || !visited.Add(next)) continue;
                    if (!fruitCells.Contains(next) && !world.IsOccupied(next)) return next;
                    if (saturated && ownExterior.Contains(next)) frontier.Enqueue(next);
                }
            }
            return null;
        }

        // All germination decisions use the same post-expiry snapshot: no within-tick
        // chain reactions, no borrowing fruit from another vine, and no antifruit.
        // A fruit has already cost one nutrient; convert that fruit into one tissue
        // cell rather than duplicating its nutrition. Other supporting fruits remain
        // available unless they independently qualify as germination centers.
        private static void GerminateExteriorFruit(World world, double night)
        {
            if (world.Fruits.Count < 3) return;
            var tissue = new HashSet<Cell>(world.Vines.SelectMany(v => v.Squares).Select(s => s.Position));
            var exterior = new Dictionary<Cell, Fruit>();
            foreach (Fruit fruit in world.Fruits)
                if (!fruit.Antifruit && !tissue.Contains(fruit.Position) && !exterior.ContainsKey(fruit.Position))
                    exterior.Add(fruit.Position, fruit);
            if (exterior.Count < 3) return;
            var owners = world.Vines.ToDictionary(v => v.Id);
            var sprouts = new List<Fruit>();
            foreach (Fruit fruit in world.Fruits)
            {
                Fruit atCell;
                if (!exterior.TryGetValue(fruit.Position, out atCell) || atCell != fruit ||
                    !owners.ContainsKey(fruit.VineId)) continue;
                int neighbors = 0;
                foreach (Cell direction in Cell.Directions)
                {
                    Fruit adjacent;
                    if (exterior.TryGetValue(fruit.Position.Move(direction), out adjacent) &&
                        adjacent.VineId == fruit.VineId) neighbors++;
                }
                if (neighbors >= 2) sprouts.Add(fruit);
            }
            if (sprouts.Count == 0) return;
            foreach (Fruit fruit in sprouts)
            {
                Vine owner = owners[fruit.VineId];
                owner.Squares.Add(new VineSquare(fruit.Position, owner.FruitColor, FruitNutrients));
                owner.Inactive = false;
                owner.TurnsSinceFruitOrDeath = 0;
            }
            var consumed = new HashSet<Fruit>(sprouts);
            world.Fruits.RemoveAll(f => consumed.Contains(f));
            MergeTouchingVines(world, night);
        }

        private static void RemoveSquare(Vine vine, VineSquare square)
        {
            vine.Squares.Remove(square);
            vine.LastSquare2 = vine.LastSquare1;
            vine.LastSquare1 = square.Position;
        }

        public static void Decompose(World world, Snake donor, Cell death, double night)
        {
            Vine vine = world.Vines.Where(existing =>
                (world.WidgetSquare == 0 || IsActive(existing)) &&
                (existing.Squares.Any(square => square.Position.Equals(death)) ||
                world.Fruits.Any(fruit => fruit.VineId == existing.Id && fruit.Position.Equals(death))))
                .OrderBy(existing => existing.Id).FirstOrDefault();
            var path = world.WidgetSquare != 0 ? DeathFootprint(world, donor, death) :
                donor.RecentPath.Where(world.Contains).Distinct().ToList();
            if (!path.Contains(death)) path.Add(death);

            double nutrients = 0.8 * donor.LargestLength + Math.Min(donor.Energy, donor.LargestLength);
            if (vine == null)
            {
                vine = new Vine(world.NewId(), donor.Genes.Copy(), donor.Skin);
                world.Vines.Add(vine);
            }
            else
            {
                // Weighted average of colors and genes by size (vine nutrients vs donor length).
                double vineSize = Math.Max(vine.Nutrition, 1e-6);
                double donorSize = Math.Max(donor.LargestLength, 1e-6);
                double total = vineSize + donorSize;
                double vineWeight = vineSize / total;
                double donorWeight = donorSize / total;

                vine.FruitColor = new Rgb(
                    vine.FruitColor.R * vineWeight + donor.Skin.R * donorWeight,
                    vine.FruitColor.G * vineWeight + donor.Skin.G * donorWeight,
                    vine.FruitColor.B * vineWeight + donor.Skin.B * donorWeight);
                vine.Genes = WeightedAverageGenes(vine.Genes, donor.Genes, vineWeight, donorWeight);

                vine.TurnsSinceFruitOrDeath = 0;
                if (path.All(point => vine.Squares.Any(square => square.Position.Equals(point))))
                {
                    Cell? edge = FreeNeighbor(death, point => world.Contains(point) &&
                        !vine.Squares.Any(square => square.Position.Equals(point)));
                    if (edge.HasValue) path.Add(edge.Value);
                }
            }

            double portion = nutrients / path.Count;
            foreach (Cell point in path)
            {
                VineSquare square = vine.Squares.Find(cell => cell.Position.Equals(point));
                if (square == null)
                    vine.Squares.Add(new VineSquare(point, donor.Skin, portion));
                else
                    CombineSquare(square, donor.Skin, portion, portion);
            }
            UnifyColor(vine);
            MergeTouchingVines(world, night);
        }

        internal static void MergeTouchingVines(World world, double night)
        {
            if (!world.VineContactsChecked)
                foreach (Vine vine in world.Vines) UnifyColor(vine);
            world.VineContactsChecked = true;
            if (world.Vines.Count < 2) return;

            var owners = new Dictionary<Cell, Vine>();
            var parents = new Dictionary<Vine, Vine>();
            foreach (Vine vine in world.Vines)
                foreach (VineSquare square in vine.Squares)
                {
                    Vine neighbor;
                    if (owners.TryGetValue(square.Position, out neighbor)) Join(vine, neighbor, parents);
                    else owners.Add(square.Position, vine);
                    foreach (Cell direction in Cell.Directions)
                        if (owners.TryGetValue(square.Position.Move(direction), out neighbor)) Join(vine, neighbor, parents);
                }
            if (parents.Count == 0) return;

            var fruitOwners = new Dictionary<long, long>();
            foreach (var group in world.Vines.GroupBy(vine => Root(vine, parents)))
            {
                if (!group.Skip(1).Any()) continue;
                Vine receiver = group.Key;
                var squares = new Dictionary<Cell, VineSquare>();
                var footprint = new List<VineSquare>();
                foreach (Vine member in group.OrderBy(vine => vine.Id))
                {
                    if (member != receiver)
                    {
                        if (!receiver.Genes.Values.SequenceEqual(member.Genes.Values))
                            receiver.Genes = ChooseSurvivingGenes(receiver.Genes, member.Genes, member.FruitColor, night);
                        fruitOwners.Add(member.Id, receiver.Id);
                    }
                    foreach (VineSquare square in member.Squares)
                    {
                        VineSquare existing;
                        if (squares.TryGetValue(square.Position, out existing))
                            CombineSquare(existing, square.Tone, square.Nutrients, square.Peak);
                        else
                        {
                            squares.Add(square.Position, square);
                            footprint.Add(square);
                        }
                    }
                }
                receiver.Squares = footprint;
                receiver.Inactive = false;
                UnifyColor(receiver);
            }
            foreach (Fruit fruit in world.Fruits)
            {
                long owner;
                if (fruitOwners.TryGetValue(fruit.VineId, out owner)) fruit.VineId = owner;
            }
            world.Vines.RemoveAll(vine => fruitOwners.ContainsKey(vine.Id));
        }

        private static Vine Root(Vine vine, Dictionary<Vine, Vine> parents)
        {
            Vine root = vine;
            Vine parent;
            while (parents.TryGetValue(root, out parent)) root = parent;
            while (parents.TryGetValue(vine, out parent) && parent != root)
            {
                parents[vine] = root;
                vine = parent;
            }
            return root;
        }

        private static void Join(Vine first, Vine second, Dictionary<Vine, Vine> parents)
        {
            if (first == second) return;
            first = Root(first, parents);
            second = Root(second, parents);
            if (first.Id < second.Id) parents.Add(second, first);
            else if (first.Id > second.Id) parents.Add(first, second);
        }

        private static void CombineSquare(VineSquare square, Rgb tone, double nutrients, double peak)
        {
            square.Nutrients += nutrients;
            square.Peak += peak;
            square.Tone = Rgb.Mix(square.Tone, tone, nutrients / square.Nutrients);
        }

        private static void UnifyColor(Vine vine)
        {
            double nutrition = 0;
            Rgb color = vine.FruitColor;
            foreach (VineSquare square in vine.Squares)
            {
                nutrition += square.Nutrients;
                color = Rgb.Mix(color, square.Tone, square.Nutrients / nutrition);
            }
            vine.FruitColor = color;
            foreach (VineSquare square in vine.Squares) square.Tone = color;
        }

        private static List<Cell> DeathFootprint(World world, Snake donor, Cell death)
        {
            var footprint = new List<Cell> { death };
            Cell behind = death.Move(Cell.Directions[(donor.Heading + 2) % Cell.Directions.Length]);
            Cell? tail = world.Contains(behind) ? (Cell?)behind : FreeNeighbor(death, world.Contains);
            if (tail.HasValue) footprint.Add(tail.Value);
            return footprint;
        }

        private static Cell? FreeNeighbor(Cell origin, Func<Cell, bool> available)
        {
            foreach (Cell direction in Cell.Directions)
            {
                Cell point = origin.Move(direction);
                if (available(point)) return point;
            }
            return null;
        }

        internal static Genome ChooseSurvivingGenes(Genome receiver, Genome donor, Rgb skin, double night)
        {
            var selected = receiver.Copy();
            var alternate = receiver.Copy();
            var habitat = new SurvivalHabitat(skin);
            double? lifespan = null;

            for (int index = 0; index < selected.Values.Length; index++)
            {
                if (selected.Values[index] == donor.Values[index]) continue;
                alternate.Values[index] = donor.Values[index];
                Gene gene = (Gene)index;
                bool preferDonor;
                double? donorLifespan = null;
                if (gene == Gene.Length13)
                    preferDonor = habitat.PrefersLength13Weight(selected, donor[gene], night);
                else if (gene == Gene.ColorDrift || gene == Gene.StressCapacity)
                    preferDonor = DecayRate(alternate, night, 2) < DecayRate(selected, night, 2);
                else
                {
                    if (!lifespan.HasValue)
                        lifespan = habitat.Lifespan(selected, night);
                    donorLifespan = habitat.Lifespan(alternate, night);
                    preferDonor = donorLifespan.Value > lifespan.Value;
                }

                if (preferDonor)
                {
                    selected.Values[index] = donor.Values[index];
                    lifespan = donorLifespan;
                }
                else
                    alternate.Values[index] = selected.Values[index];
            }

            return selected;
        }

        private static Genome WeightedAverageGenes(Genome vine, Genome donor, double vineWeight, double donorWeight)
        {
            var result = new Genome();
            for (int index = 0; index < (int)Gene.Count; index++)
            {
                result.Values[index] = vine.Values[index] * vineWeight + donor.Values[index] * donorWeight;
            }
            return result;
        }

        private sealed class SurvivalHabitat
        {
            private const uint VisitorReplaySeed = 24;
            private readonly ColorGrid hostile;
            private readonly ColorGrid varied;
            private readonly Rgb skin;

            public SurvivalHabitat(Rgb skin)
            {
                this.skin = skin;
                Rgb black = Rgb.FromBytes(4, 4, 10), white = Rgb.FromBytes(244, 244, 250);
                Rgb opposite = Rgb.Distance(black, skin) > Rgb.Distance(white, skin) ? black : white;
                var uniform = ColorGrid.Uniform(18, 10, opposite);
                var patches = ColorGrid.Uniform(18, 10, opposite);
                for (int y = 0; y < patches.Height; y++)
                    for (int x = 0; x < patches.Width; x++)
                        if (((x + 2 * y) % 11) < 3) patches[new Cell(x, y)] = skin;
                hostile = uniform;
                varied = patches;
            }

            public int Lifespan(Genome genes, double night)
            {
                // This third seed exercises a rare visitor arrival at ordinary gene values.
                return Replay(genes, night, 381) + Replay(genes, night, 953) + Replay(genes, night, VisitorReplaySeed);
            }

            public bool PrefersLength13Weight(Genome genes, double donorWeight, double night)
            {
                double receiverWeight = genes[Gene.Length13];
                double shorterWeight = genes[Gene.Length3] + genes[Gene.Length5] + genes[Gene.Length8];
                if (shorterWeight == 0 && receiverWeight > 0 && donorWeight > 0)
                    return false;

                int longLife = Replay(genes, night, VisitorReplaySeed, 13);
                double longBirthAdvantage = shorterWeight == 0
                    ? longLife - Replay(genes, night, VisitorReplaySeed, 5)
                    : WeightedLifeDifference(genes, Gene.Length3, 3, night, longLife) +
                      WeightedLifeDifference(genes, Gene.Length5, 5, night, longLife) +
                      WeightedLifeDifference(genes, Gene.Length8, 8, night, longLife);
                return donorWeight > receiverWeight ? longBirthAdvantage > 0 : longBirthAdvantage < 0;
            }

            private double WeightedLifeDifference(Genome genes, Gene weightGene, int length, double night, int longLife)
            {
                double weight = genes[weightGene];
                return weight == 0 ? 0 : weight * (longLife - Replay(genes, night, VisitorReplaySeed, length));
            }

            private int Replay(Genome genes, double night, uint seed, int? birthLength = null)
            {
                World world = World.BeginSurvivalReplay(varied, genes, skin, seed, night, birthLength);
                Snake founder = world.Snakes[0];
                int step = 0;
                while (step < 180 && founder.Body.Count > 0)
                {
                    world.ReplayStep((step / 14) % 3 == 0 ? varied : hostile, night, 0.2);
                    step++;
                }
                return step;
            }
        }
    }
}
