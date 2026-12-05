using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Znake
{
    [DataContract]
    internal sealed class BrowserBerryOptions
    {
        [DataMember(Name = "walls", EmitDefaultValue = false)] public bool Walls = false;
        [DataMember(Name = "preferBerryColors", EmitDefaultValue = false)] public bool PreferBerryColors = false;
        [DataMember(Name = "lifelongBond", EmitDefaultValue = false)] public bool LifelongBond;

        internal string Arguments
        {
            get
            {
                return " --browser-berry-ai" + (Walls ? " --no-wrap" : "") +
                    (PreferBerryColors ? " --prefer-berry-colors" : "") + (LifelongBond ? " --lifelong-bond" : "");
            }
        }
    }

    internal static class BrowserBerryAi
    {
        private sealed class Move
        {
            public int Heading;
            public Cell Position;
            public double ColorField;
            public double CollisionRisk;
        }

        internal static bool CanMoveTo(World world, Snake snake, Cell destination)
        {
            // Own segments are climbable terrain, not solid walls. The movement
            // engine applies layer height, maneuver cost and fall rules on landing.
            return world.Contains(destination) && !destination.Equals(snake.Body[0]);
        }

        internal static int ChooseHeading(World world, Snake snake, SaverRandom random)
        {
            Cell head = snake.Body[0];
            int opposite = (snake.Heading + 2) % Cell.Directions.Length;
            var moves = new List<Move>(3);
            var neighborhood = new HashSet<Cell>();
            for (int heading = 0; heading < Cell.Directions.Length; heading++)
            {
                if (heading == opposite) continue;
                Cell next = world.MoveDestination(head, heading);
                if (!CanMoveTo(world, snake, next)) continue;
                moves.Add(new Move { Heading = heading, Position = next });
                neighborhood.Add(next);
                for (int turn = 0; turn < Cell.Directions.Length; turn++)
                    neighborhood.Add(world.MoveDestination(next, turn));
            }

            Cell rear = world.MoveDestination(head, opposite);
            if (moves.Count == 0) return CanMoveTo(world, snake, rear) ? opposite : -1;

            double gene = Numbers.Signed(snake.Express(Gene.FoodSeeking, 0));
            bool followingParent;
            double? forageRadius = world.BabyForagingRadius(snake);
            var occupied = new HashSet<Cell>();
            var berries = new HashSet<Cell>();
            Cell? target = ChooseTarget(world, snake, gene, forageRadius, neighborhood, berries, out followingParent);
            ScoreSurroundings(world, snake, moves, neighborhood, occupied);

            if (moves.TrueForAll(move => occupied.Contains(move.Position)) && CanMoveTo(world, snake, rear) && !world.IsOccupied(rear))
                return opposite;

            double foodDrive = 1 + Math.Min(gene, 0);
            double nearPreference = 1 - Math.Max(gene, 0);
            double berryBonus = gene <= -1 ? -3000 : 500 * foodDrive * nearPreference * nearPreference;
            double best = Double.NegativeInfinity;
            int selected = -1;
            foreach (Move move in moves)
            {
                int open = 0;
                for (int heading = 0; heading < Cell.Directions.Length; heading++)
                {
                    Cell next = world.MoveDestination(move.Position, heading);
                    if (world.Contains(next) && !occupied.Contains(next)) open++;
                }
                int distance = target.HasValue ? world.BoardDistance(move.Position, target.Value) : 0;
                double score = -13 * distance * (followingParent ? 1 : foodDrive) + 2 * open + random.Between(0, 2) +
                    (berries.Contains(move.Position) ? berryBonus : 0) - (followingParent && distance < 2 ? 12 : 0) -
                    80 * move.CollisionRisk + 2.2 * move.ColorField;
                // Keep open ground preferable when all else is equal, without
                // forbidding self-crossings or treating them as foreign collisions.
                int selfSegment = snake.Body.IndexOf(move.Position);
                if (selfSegment >= 0 && selfSegment < snake.Body.Count - 1)
                {
                    int climb = world.JumpHeight(snake, move.Position);
                    if (climb > 0) score -= 4 + 2 * climb * snake.ManeuverUnitCost(0);
                }
                if (score <= best) continue;
                best = score;
                selected = move.Heading;
            }
            return selected;
        }

        internal static double AdventureRadius(Snake snake)
        {
            return Math.Round(5 * Math.Max(0.2, 1 + Numbers.Signed(snake.EffectiveGene(Gene.Adventure, 0))),
                1, MidpointRounding.AwayFromZero);
        }

        private static Cell? ChooseTarget(World world, Snake snake, double gene, double? radius,
            HashSet<Cell> neighborhood, HashSet<Cell> nearbyBerries, out bool followingParent)
        {
            double best = Double.PositiveInfinity;
            Cell? target = null;
            Cell head = snake.Body[0];
            foreach (Fruit berry in world.Fruits)
            {
                int distance = world.BoardDistance(head, berry.Position);
                if (radius.HasValue && distance > radius.Value) continue;
                if (neighborhood.Contains(berry.Position)) nearbyBerries.Add(berry.Position);
                if (gene <= -1) continue;
                double score = distance * (1 - 2 * Math.Max(0, gene));
                if (world.BrowserBerryRules.PreferBerryColors)
                    score += 2.8 * (2 * ColorDifference(snake.Skin, berry.Tone) - 1);
                if (score >= best) continue;
                best = score;
                target = berry.Position;
            }

            if (radius.HasValue)
                snake.ActivateGene(Gene.Adventure);
            followingParent = radius.HasValue && !target.HasValue;
            if (target.HasValue || gene <= -1) snake.ActivateGene(Gene.FoodSeeking);
            return followingParent ? world.DependentParent(snake).Body[0] : target;
        }

        private static void ScoreSurroundings(World world, Snake snake, List<Move> moves,
            HashSet<Cell> neighborhood, HashSet<Cell> occupied)
        {
            Snake parent = world.DependentParent(snake);
            foreach (Snake other in world.Snakes)
            {
                if (other.Body.Count == 0) continue;
                double risk = 0;
                if (other != snake)
                {
                    double difference = ColorDifference(snake.Skin, other.Skin);
                    risk = 0.01 + 0.99 * difference;
                    double attraction = 8 * (1 - 2 * difference);
                    foreach (Move move in moves)
                        move.ColorField += attraction / Math.Max(1, world.BoardDistance(move.Position, other.Body[0]));
                }

                // One lottery per foreign snake, even if it overlaps itself.
                // Combine independent risks instead of taking their maximum.
                var exposed = new HashSet<Cell>();
                for (int index = 0; index < other.Body.Count; index++)
                {
                    Cell point = other.Body[index];
                    if (!neighborhood.Contains(point)) continue;
                    occupied.Add(point);
                    if (other == snake || !ExposedSegment(world, snake, parent, other, index) || !exposed.Add(point)) continue;
                    foreach (Move move in moves)
                        if (move.Position.Equals(point))
                            move.CollisionRisk = CombineCollisionRisk(move.CollisionRisk, risk);
                }
            }
        }

        internal static double CombineCollisionRisk(double first, double second)
        {
            return 1 - (1 - first) * (1 - second);
        }

        internal static bool HitsForeignSnake(World world, Snake snake, Cell cell, SaverRandom random)
        {
            Snake parent = world.DependentParent(snake);
            foreach (Snake other in world.Snakes)
            {
                if (other == snake) continue;
                int index = other.Body.IndexOf(cell);
                if (index < 0 || !ExposedSegment(world, snake, parent, other, index)) continue;
                if (random.Next() < 0.01 + 0.99 * ColorDifference(snake.Skin, other.Skin)) return true;
            }
            return false;
        }

        private static bool ExposedSegment(World world, Snake snake, Snake parent, Snake other, int index)
        {
            return index == 0 || (index < other.Body.Count - 1 && !world.ProtectsBodyContact(snake, parent, other));
        }

        private static double ColorDifference(Rgb first, Rgb second)
        {
            double r = Math.Abs(first.R - second.R), g = Math.Abs(first.G - second.G), b = Math.Abs(first.B - second.B);
            double nearest = Math.Min(r, Math.Min(g, b)), farthest = Math.Max(r, Math.Max(g, b));
            return (2 * (r + g + b) + nearest - farthest) / 6;
        }

        internal static void MutateHatchlingGenes(Genome genes, SaverRandom random)
        {
            const double mutation = 0.35;
            double foodSeeking = Numbers.Signed(genes[Gene.FoodSeeking]);
            if (random.Next() < mutation) foodSeeking += random.Next() < 0.5 ? -0.01 : 0.01;
            genes[Gene.FoodSeeking] = Numbers.Signed(foodSeeking);
            double adventure = Numbers.Signed(genes[Gene.Adventure]) + random.Between(-0.08, 0.08) * mutation;
            genes[Gene.Adventure] = Numbers.Signed(Math.Round(adventure * 100, MidpointRounding.AwayFromZero) / 100);
        }
    }
}
