using System;
using System.Collections.Generic;
using System.Linq;

namespace Znake.Tests
{
    internal static class EcologyTests
    {
        public static void Run()
        {
            AdjacentVinesUnifyAcrossABridge();
            var world = new World(13, 9, 139, null);
            Snake donor = world.Snakes.Single();
            Rgb green = Rgb.StartingGreen, hostile = Rgb.FromBytes(225, 22, 170);
            var raw = ColorGrid.Uniform(13, 9, hostile);
            var corner = new Cell(5, 4);
            donor.Body = new List<Cell> { corner };
            donor.RecentPath = new List<Cell> { new Cell(3, 3), new Cell(4, 3), new Cell(5, 3), corner };
            donor.Genes[Gene.ColorDrift] = 0.8;
            donor.Stress = donor.Capacity(0);
            donor.SaturatedFor = donor.TailDwell(0) - 0.01;
            world.Step(raw, 0);
            TestRunner.Check(world.Snakes.Count == 1 && world.Snakes[0].IsResident &&
                world.Snakes[0].Id != donor.Id, "Resident death creates exactly one successor");
            Vine vine = world.Vines.Single();
            TestRunner.Check(vine.Squares.Count == 4 && vine.Squares.Any(square => square.Position.Equals(corner)),
                "The corpse follows the donor's curved path");

            vine.NextFruitIn = 0;
            Ecology.Advance(world, 0.1, 0);
            Fruit first = world.Fruits.Single();
            TestRunner.Near(first.Genes[Gene.ColorDrift], 0.8, 1e-9, "Fruit retains the producing genome");
            Snake eater = world.Snakes.Single();
            eater.Skin = first.Tone;
            eater.Genes[Gene.ColorDrift] = 0;
            double energy = eater.Energy;
            Ecology.Eat(world, eater, first.Position);
            Ecology.Eat(world, eater, first.Position);
            TestRunner.Near(eater.Energy, energy + 3 * 0.72 * World.StepSeconds, 1e-9,
                "Matching fruit gives three fresh squares of energy once");
            TestRunner.Check(eater.Genes[Gene.ColorDrift] == 0 && world.Fruits.Count == 0,
                "Eating fruit removes it without transferring donor traits");

            vine.NextFruitIn = 100;
            var location = new Cell(6, 5);
            world.Fruits.Add(new Fruit(world.NewId(), vine, location, 200));
            double before = vine.Nutrition;
            Ecology.Advance(world, 0.2, 0);
            double lossWithOne = before - vine.Nutrition;

            world.Fruits.Add(new Fruit(world.NewId(), vine, new Cell(7, 5), 200));
            before = vine.Nutrition;
            Ecology.Advance(world, 0.2, 0);
            TestRunner.Check(before - vine.Nutrition < lossWithOne, "Two fruits from the same vine slow decay");
            var color = new ColorField(ColorGrid.Uniform(13, 9, green), null, null);
            Ecology.TintField(world, color, 0);
            TestRunner.Near(color.DebugTint(location).Alpha, Ecology.LifeInfluence(first.Genes, 0), 1e-9,
                "Fruit contributes an individual environmental life unit");

            long retainedId = vine.Id;
            long retainedFruitId = world.Fruits[0].Id;
            Snake overlapping = SnakeTests.Create(new Genome());
            overlapping.Genes[Gene.ColorDrift] = 0.04;
            overlapping.RecentPath = new List<Cell> { new Cell(5, 2), new Cell(5, 3), corner };
            Ecology.Decompose(world, overlapping, corner, 0);
            TestRunner.Check(world.Vines.Count == 1 && vine.Id == retainedId && vine.Squares.Count >= 5 &&
                world.Fruits.Any(fruit => fruit.Id == retainedFruitId && fruit.VineId == vine.Id),
                "A merge adds path and preserves the original vine and its fruit relationship");
            // Weighted average of the vine's and donor's ColorDrift alleles by size.
            double vineDriftBefore = vine.Genes[Gene.ColorDrift];
            double lo = Math.Min(vineDriftBefore, 0.04);
            double hi = Math.Max(vineDriftBefore, 0.04);
            TestRunner.Check(vine.Genes[Gene.ColorDrift] >= lo && vine.Genes[Gene.ColorDrift] <= hi,
                "Snake death blends genes by size: expected between " + lo + " and " + hi +
                ", got " + vine.Genes[Gene.ColorDrift]);
            TestRunner.Near(world.Fruits[0].Genes[Gene.ColorDrift], 0.8, 1e-9,
                "An earlier fruit retains its original allele after merge");

            vine.Squares.Clear();
            Ecology.Advance(world, 0.2, 0);
            TestRunner.Check(world.Vines.Count == 1, "Remaining fruit keeps its vine alive");
            world.Fruits.Clear();
            Ecology.Advance(world, 0.2, 0);
            TestRunner.Check(world.Vines.Count == 1, "Vines never die — an emptied vine persists");

            var visitorWorld = new World(12, 9, 82, null);
            Snake visitor = visitorWorld.AddVisitor(new SaverRandom(52));
            visitor.Exiting = true;
            visitor.Heading = 2;
            visitor.Body = new List<Cell> { new Cell(-1, 2), new Cell(0, 2) };
            visitor.Speed = 1;
            visitor.Motion = 0;
            visitorWorld.Step(ColorGrid.Uniform(12, 9, green), 0);
            TestRunner.Check(visitorWorld.Snakes.Contains(visitor), "A partly visible visitor stays active");
            visitor.Motion = 0.99;
            visitorWorld.Step(ColorGrid.Uniform(12, 9, green), 0);
            TestRunner.Check(!visitorWorld.Snakes.Contains(visitor), "A wholly departed visitor leaves permanently");
            FruitRetryCadence();
            DonorTraitReachesFruit(Gene.Imprint, 28, 0.02, 0.17);
            DonorTraitReachesFruit(Gene.VisitorArrival, 3, 0.02, 0.17);
            DonorTraitReachesFruit(Gene.VisitorArrival, 7, 0.17, 0.02);
            RareBirthAllelesUseWeightedSurvival();
            FruitGrowthCarriesOverflowAndPreservesOtherAwards();
        }

        private static void FruitGrowthCarriesOverflowAndPreservesOtherAwards()
        {
            var world = new World(12, 4, 19, null)
            {
                BrowserBerryRules = new BrowserBerryOptions { Walls = true }
            };
            var snake = new Snake(world.Snakes[0].Id, true, new Genome(), Rgb.StartingGreen,
                new List<Cell> { new Cell(1, 1), new Cell(0, 1) }, 0) { Energy = 0.5 };
            world.Snakes[0] = snake;
            var trap = new Fruit(world.NewId(), snake, snake.Body[0], 10);
            world.Fruits.Add(trap);
            Ecology.Eat(world, snake, trap.Position);
            TestRunner.Check(snake.Stress > 0 && snake.FruitGrowthAwards == null,
                "A poisonous berry with zero growth value affects stress without queuing any tail square");

            snake.MutatedChannels = ColorChannels.None;
            snake.Genes[Gene.FruitGrowthOpacity] = 1.35;
            world.Fruits.Add(trap);
            Ecology.Eat(world, snake, trap.Position);
            snake.Genes[Gene.FruitGrowthOpacity] = 0.2;
            world.Fruits.Add(trap);
            Ecology.Eat(world, snake, trap.Position);
            TestRunner.Check(snake.FruitGrowthAwards.Count == 2 && snake.FruitGrowthAwards[0].WholeSquares == 1 &&
                Math.Abs(snake.FruitGrowthAwards[0].PartialSquare - 0.35) < 1e-12 &&
                snake.FruitGrowthAwards[1].PartialSquare == 0.2,
                "A color-insensitive eater queues each berry's full value before later gene changes");

            world.Manual = new ManualSteering { Heading = 0, Paused = true };
            ColorGrid grid = ColorGrid.Uniform(12, 4, Rgb.StartingGreen);
            world.Step(grid, 0);
            TestRunner.Check(snake.Body.Count == 2 && snake.FruitGrowthAwards.Count == 2,
                "A paused turn preserves both fruit awards");
            world.Manual.Paused = false;
            snake.PendingGrowth = 1;
            world.Step(grid, 0);
            TestRunner.Check(snake.Body.Count == 3 && snake.FruitGrowthAwards[0].WholeSquares == 1 &&
                Math.Abs(snake.FruitGrowthAwards[0].PartialSquare - 0.35) < 1e-12,
                "Reserved energy growth takes precedence over fruit");
            world.Step(grid, 0);
            TestRunner.Check(snake.Body.Count == 4 && snake.TailFraction == 1 && !snake.FruitOpacityAt(2).HasValue,
                "The first square from 135 percent growth is opaque");
            world.Step(grid, 0);
            TestRunner.Near(snake.FruitOpacityAt(4).Value, 0.35, 1e-12, "Overflow grants a 35 percent tail square");
            world.Step(grid, 0);
            TestRunner.Check(snake.Body.Count == 5 && !snake.FruitOpacityAt(3).HasValue,"Second award fills existing tail without another cell");
            TestRunner.Near(snake.TailFraction, 0.55, 1e-12, "Second award combines with the fractional tail");
            world.Step(grid, 0);
            TestRunner.Check(snake.Body.Count == 5 && snake.FruitGrowthAwards == null && Math.Abs(snake.TailFraction-0.55)<1e-12,
                "Ordinary movement carries tail mass without growing again");
            snake.EatTail(0);
            TestRunner.Check(snake.Body.Count == 4 && snake.TailFraction == 1 && snake.SegmentOpacities == null,
                "Tail loss sheds the fractional tip and reveals a complete tail");

            const double huge = 18014398509481984.0;
            snake.QueueFruitGrowth(huge);
            var whole = snake.FruitGrowthAwards[0].WholeSquares;
            world.Step(grid, 0);
            TestRunner.Check(snake.FruitGrowthAwards[0].WholeSquares == whole - 1 && snake.Body.Count == 5 && snake.TailFraction == 1,
                "An award above double's integer precision pays down by exactly one opaque square");
        }

        private static void AdjacentVinesUnifyAcrossABridge()
        {
            var world = new World(16, 8, 139, null, 8);
            var red = new Rgb(1, 0, 0);
            var green = new Rgb(0, 1, 0);
            var blue = new Rgb(0, 0, 1);
            Vine left = AddVine(world, red, new Cell(1, 2), new Cell(2, 2));
            Vine right = AddVine(world, blue, new Cell(5, 2), new Cell(6, 2));
            Vine diagonal = AddVine(world, green, new Cell(7, 3), new Cell(8, 3));
            var earlierFruit = new Fruit(world.NewId(), right, new Cell(5, 1), 60);
            world.Fruits.Add(earlierFruit);

            var donor = SnakeTests.Create(new Genome());
            donor.Skin = green;
            donor.Heading = 0;
            donor.LargestLength = 5;
            donor.Energy = 4;
            Ecology.Decompose(world, donor, new Cell(4, 2), 0);

            TestRunner.Check(world.Vines.Count == 2 && world.Vines.Contains(left) && world.Vines.Contains(diagonal) &&
                left.Squares.Count == 6, "An edge-connected bridge joins both vines and leaves corner-only contact separate");
            TestRunner.Near(left.Nutrition, 16, 1e-9, "Joining vines conserves their nutrients");
            var average = new Rgb(0.25, 0.50, 0.25);
            TestRunner.Check(left.Squares.All(square => Rgb.Distance(square.Tone, average) < 1e-9) &&
                Rgb.Distance(left.FruitColor, average) < 1e-9, "The joined vine uses one averaged color on every square and for new fruit");
            TestRunner.Check(earlierFruit.VineId == left.Id && Rgb.Distance(earlierFruit.Tone, blue) == 0,
                "Existing fruit follows the joined vine and keeps its original color");
        }

        private static Vine AddVine(World world, Rgb tone, Cell first, Cell second)
        {
            var vine = new Vine(world.NewId(), new Genome(), tone);
            vine.Squares.Add(new VineSquare(first, tone, 2));
            vine.Squares.Add(new VineSquare(second, tone, 2));
            world.Vines.Add(vine);
            return vine;
        }

        private static void RareBirthAllelesUseWeightedSurvival()
        {
            Rgb skin = Rgb.StartingGreen;
            var receiver = Genome.Roll(new SaverRandom(55), null);
            receiver[Gene.Length3] = 0.08;
            receiver[Gene.Length5] = 0.22;
            receiver[Gene.Length8] = 0.025;
            receiver[Gene.Length13] = 0.0003;
            var donor = receiver.Copy();
            donor[Gene.Length13] = 0.003;
            Genome selected = Ecology.ChooseSurvivingGenes(receiver, donor, skin, 0);
            TestRunner.Near(selected[Gene.Length13], 0.003, 1e-9,
                "A rare length-13 allele wins when it outlives the weighted shorter births");

            receiver[Gene.Length3] = donor[Gene.Length3] = 0;
            receiver[Gene.Length5] = donor[Gene.Length5] = 0;
            selected = Ecology.ChooseSurvivingGenes(receiver, donor, skin, 0);
            TestRunner.Near(selected[Gene.Length13], 0.0003, 1e-9,
                "A higher length-13 chance loses when the shorter birth survives longer");
            selected = Ecology.ChooseSurvivingGenes(donor, receiver, skin, 0);
            TestRunner.Near(selected[Gene.Length13], 0.0003, 1e-9,
                "A lower length-13 chance can win on survival");

            receiver[Gene.Length8] = donor[Gene.Length8] = 0;
            selected = Ecology.ChooseSurvivingGenes(receiver, donor, skin, 0);
            TestRunner.Near(selected[Gene.Length13], 0.0003, 1e-9,
                "Two guaranteed length-13 births tie and preserve the receiver");
            receiver[Gene.Length13] = 0;
            selected = Ecology.ChooseSurvivingGenes(receiver, donor, skin, 0);
            TestRunner.Near(selected[Gene.Length13], 0.003, 1e-9,
                "Zero total birth weight compares against its length-five fallback");
        }

        private static void DonorTraitReachesFruit(Gene trait, uint profile, double present, double incoming)
        {
            var receiver = Genome.Roll(new SaverRandom(profile), null);
            var donor = receiver.Copy();
            receiver[trait] = present;
            donor[trait] = incoming;
            var world = new World(13, 9, 139, null);
            var snake = SnakeTests.Create(donor);
            var death = snake.Body[0];
            var vine = new Vine(world.NewId(), receiver, snake.Skin) { NextFruitIn = 0 };
            vine.Squares.Add(new VineSquare(death, snake.Skin, 2));
            world.Vines.Add(vine);

            Ecology.Decompose(world, snake, death, 0);
            Ecology.Advance(world, World.StepSeconds, 0);

            // Weighted average of present (vine) and incoming (donor) alleles by size.
            double lo = Math.Min(present, incoming);
            double hi = Math.Max(present, incoming);
            TestRunner.Check(vine.Genes[trait] >= lo && vine.Genes[trait] <= hi,
                trait + " blends genes by size: expected between " + lo + " and " + hi +
                ", got " + vine.Genes[trait]);
            lo = Math.Min(present, incoming);
            hi = Math.Max(present, incoming);
            TestRunner.Check(world.Fruits.Single().Genes[trait] >= lo && world.Fruits.Single().Genes[trait] <= hi,
                "Fruit inherits the blended " + trait + " allele");
        }

        private static void FruitRetryCadence()
        {
            var world = new World(1, 1, 139, null);
            var center = new Cell(0, 0);
            var blocked = new Vine(world.NewId(), new Genome(), Rgb.StartingGreen) { NextFruitIn = 0 };
            blocked.Squares.Add(new VineSquare(center, Rgb.StartingGreen, 3));
            world.Vines.Add(blocked);
            var depleted = new Vine(world.NewId(), new Genome(), Rgb.StartingGreen) { NextFruitIn = 0 };
            depleted.Squares.Add(new VineSquare(center, Rgb.StartingGreen, 0.25));
            world.Vines.Add(depleted);

            Ecology.Advance(world, World.StepSeconds, 0);

            TestRunner.Check(world.Fruits.Count == 0 && blocked.NextFruitIn > World.StepSeconds,
                "A blocked fruit site waits for another production window");
            TestRunner.Check(depleted.NextFruitIn > World.StepSeconds,
                "A nutrient shortfall waits for another production window");
        }
    }
}
