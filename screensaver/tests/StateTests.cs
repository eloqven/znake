using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Znake.Tests
{
    internal static class StateTests
    {
        public static void Run()
        {
            string folder = Path.Combine(Path.GetTempPath(), "Znake-state-test-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "world.json");
            try
            {
                var settings = new SaverSettings();
                settings.Debug = false;
                settings.VineRegeneration=true;settings.VineShrinkRate=0;settings.TimeScale=0;
                settings.Latitude = 47;
                settings.Longitude = 28.8;
                settings.Genes["Length13"] = 1;
                settings.Genes["Length5"] = 0;
                settings.Save(folder);
                SaverSettings readSettings = SaverSettings.Load(folder);
                TestRunner.Check(!readSettings.Debug && readSettings.Latitude == 47 &&
                    readSettings.BirthOverrides()[Gene.Length13] == 1, "Settings and overrides round-trip");

                TestRunner.Check(readSettings.VineRegeneration && readSettings.VineShrinkRate==0 && readSettings.TimeScale==0,"Screensaver ecology and pause settings round-trip");
                using (var store = StateStore.Open(folder))
                {
                    TestRunner.Check(store != null, "One writer can open the profile");
                    TestRunner.Check(StateStore.Open(folder) == null, "The running profile rejects a second writer");
                    var original = new World(13, 9, 662, null) { VineShrinkRate = 0.003 };
                    Snake snake = original.Snakes.Single();
                    snake.Body[1] = snake.Body[0];
                    snake.SprintRemaining = 0.7;
                    snake.Learned[(int)Gene.Sprint] = 0.025;
                    snake.Stress = snake.Capacity(0);
                    snake.SaturatedFor = snake.TailDwell(0) - 0.3;
                    snake.Saving = true;
                    snake.Energy = 1.3;

                    var vine = new Vine(original.NewId(), snake.Genes.Copy(), Rgb.StartingGreen);
                    vine.Squares.Add(new VineSquare(new Cell(1, 2), Rgb.StartingGreen, 2));
                    original.Vines.Add(vine);
                    original.Fruits.Add(new Fruit(original.NewId(), vine, new Cell(1, 3), 200));
                    var visitor = original.AddVisitor(new SaverRandom(7));
                    original.Imprints.Add(new Cell(8, 4), new Tint(snake.Skin, 0.019));

                    var clock = new DateTime(2026, 6, 21, 0, 0, 0, DateTimeKind.Utc);
                    store.Save(original, clock);
                    World resumed = store.Load(clock);
                    TestRunner.Check(resumed.Snakes.Any(item => item.Id == visitor.Id) &&
                        resumed.Fruits.Single().VineId == resumed.Vines.Single().Id, "Resume keeps visible visitors and fruit ownership");
                    TestRunner.Check(resumed.VineShrinkRate == 0.003,
                        "Checkpoint persists the effective vine shrink rate");
                    TestRunner.Check(resumed.Snakes[0].Body[0].Equals(resumed.Snakes[0].Body[1]),
                        "Checkpoint resume keeps overlapping body segments");
                    TestRunner.Near(resumed.Snakes[0].SprintRemaining, 0.7, 1e-9, "Resume retains sprint time");
                    TestRunner.Near(resumed.Snakes[0].Learned[(int)Gene.Sprint], 0.025, 1e-9, "Resume retains learning");
                    TestRunner.Near(resumed.Snakes[0].SaturatedFor, snake.SaturatedFor, 1e-9,
                        "Resume retains dwell near tail loss");
                    TestRunner.Check(resumed.Snakes[0].Saving, "Resume retains the spending choice");

                    var raw = ColorGrid.Uniform(13, 9, Rgb.FromBytes(225, 22, 170));
                    original.Step(raw, 0);
                    resumed.Step(raw, 0);
                    TestRunner.Check(resumed.RandomState == original.RandomState &&
                        resumed.Snakes[0].Body.SequenceEqual(original.Snakes[0].Body) &&
                        resumed.Snakes[0].Stress == original.Snakes[0].Stress &&
                        resumed.Snakes[0].Energy == original.Snakes[0].Energy, "The next active update replays after resume");

                    store.Save(resumed, clock);
                    File.WriteAllText(path, "{\"version\":");
                    World fallback = store.Load(clock);
                    TestRunner.Check(fallback.Ticks == 0 && fallback.Fruits.Count == 1,
                        "A damaged latest checkpoint falls back to the previous complete transaction");

                    fallback.Step(raw, 0);
                    store.Save(fallback, clock);
                    File.WriteAllText(path, "{\"version\":");
                    TestRunner.Check(store.Load(clock).Ticks == 0, "A recovery save preserves the valid backup");

                    World faded = store.Load(clock.AddSeconds(106));
                    TestRunner.Near(faded.Imprints[new Cell(8, 4)].Alpha,
                        0.0095, 1e-9, "Wall time fades imprints while the world is otherwise paused");
                    TestRunner.Check(faded.Ticks == 0 && faded.Fruits[0].Remaining == 200,
                        "While the saver is closed, active timers pause");
                }

                FruitCheckpoint(Path.Combine(folder, "fruit"));
                TouchingVinesCheckpoint(Path.Combine(folder, "vines"));
                MigrateGrowthGenes(Path.Combine(folder, "legacy.json"));
                CalmGrowthCheckpoint(Path.Combine(folder, "growth"));
                ClearedArenaAndFruitCheckpoint(Path.Combine(folder, "arena"));
                GenomeTailsAreUnbounded();
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        private static void ClearedArenaAndFruitCheckpoint(string root)
        {
            var world = new World(14, 7, 87, null, 24) { FallingDamage = true, FlashFallLanding = true };
            Snake original = world.Snakes[0];
            original.Genes[Gene.FruitGrowthOpacity] = 4.2;
            original.Genes[Gene.FallSusceptibility] = -3.7;
            original.QueueFruitGrowth(4.2);
            original.SetTailFraction(0.35);
            SpeciesTemplate template = SpeciesTemplate.FromSnake(original);
            world.Eggs = new Dictionary<long, Egg> { { original.Id, new Egg
            {
                Parent = template, Position = new Cell(3, 3), DueUtcTicks = DateTime.UtcNow.Ticks
            } } };
            using (StateStore store = StateStore.Open(root))
            {
                DateTime now = DateTime.UtcNow;
                store.Save(world, now);
                World saved = store.Load(now);
                TestRunner.Check(saved.FallingDamage && saved.FlashFallLanding &&
                    saved.Snakes[0].FruitGrowthAwards.Single().WholeSquares == 4 &&
                    Math.Abs(saved.Snakes[0].FruitGrowthAwards.Single().PartialSquare - 0.2) < 1e-12 &&
                    saved.Snakes[0].TailFraction == 0.35 && saved.Snakes[0].SegmentOpacities == null &&
                    saved.Eggs[original.Id].Parent.Genes[Gene.FallSusceptibility] == -3.7,
                    "Checkpoint loads pending growth, partial body squares, unrestricted alleles and both fall options");
                world.RemoveAllSnakes();
                store.Save(world, now);
            }
            using (StateStore store = StateStore.Open(root))
            {
                World empty = store.Load(DateTime.UtcNow);
                TestRunner.Check(empty.Snakes.Count == 0 && empty.Eggs.Count == 0 && empty.ArenaCleared,
                    "Reopening an intentionally cleared arena restores zero snakes and eggs");
                List<Snake> born = Enumerable.Range(0, 3).Select(index => empty.Birth(template, true)).ToList();
                TestRunner.Check(born.Select(snake => snake.Id).Distinct().Count() == 3 &&
                    born.All(snake => snake.Id > original.Id && snake.Genes[Gene.FruitGrowthOpacity] == 4.2) &&
                    !Object.ReferenceEquals(born[0].Genes, born[1].Genes),
                    "Rebirth from one saved species preserves its raw alleles with distinct IDs and genomes");
                store.Save(empty, DateTime.UtcNow);
            }
        }

        private static void GenomeTailsAreUnbounded()
        {
            var random = new SaverRandom(742);
            var matching = new SaverRandom(742);
            TestRunner.Check(Genome.Roll(random, null).Values.SequenceEqual(Genome.Roll(matching, null).Values),
                "Founders drawn from the same seed have the same genome");
            int beyondOne = 0, beyondTwo = 0, beyondFour = 0;
            bool negative = false, aboveOne = false;
            for (int i = 0; i < 200000; i++)
            {
                double value = Genome.RollValue(random, 0.5, 0.5);
                double deviations = Math.Abs(value - 0.5) / 0.5;
                if (deviations >= 1) beyondOne++;
                if (deviations >= 2) beyondTwo++;
                if (deviations >= 4) beyondFour++;
                negative |= value < -1;
                aboveOne |= value > 2;
            }
            TestRunner.Check(negative && aboveOne && NearOneTenth(beyondTwo, beyondOne) &&
                NearOneTenth(beyondFour, beyondTwo), "Doubled genome deviations are tenfold rarer on the unlimited tails");
        }

        private static bool NearOneTenth(int reduced, int baseline)
        {
            return reduced > 0.08 * baseline && reduced < 0.12 * baseline;
        }

        private static void MigrateGrowthGenes(string path)
        {
            Genome genome = Genome.Roll(new SaverRandom(82), new Dictionary<Gene, double> { { Gene.TailRelief, 0.33 } });
            TestRunner.Near(genome[Gene.TailGrowthCost], 0.33, 1e-9, "New snake defaults use its configured relief");
            TestRunner.Near(genome[Gene.MovementCostMultiplier], 1, 0.05,
                "The seeded founder varies around standard movement cost");
            var snake = SnakeTests.Create(genome);
            snake.Genes[Gene.TailGrowthCost] = 0.47;
            snake.Genes[Gene.TailRelief] = 0.28;
            snake.Genes[Gene.MovementCostMultiplier] = 1.5;
            JsonFiles.Write(path, null, snake, false);
            Snake restored = JsonFiles.Read<Snake>(path, false);
            TestRunner.Near(restored.Genes[Gene.TailGrowthCost], 0.47, 1e-9,
                "Saved growth cost is independent of tail relief");
            TestRunner.Near(restored.Genes[Gene.MovementCostMultiplier], 1.5, 0, "Saved movement multipliers round-trip");

            int previousCount = (int)Gene.StressJerk + 1;
            Array.Resize(ref snake.Genes.Values, previousCount);
            Array.Resize(ref snake.Learned, previousCount);
            JsonFiles.Write(path, null, snake, false);
            Snake migrated = JsonFiles.Read<Snake>(path, false);
            TestRunner.Check(migrated.Genes.IsValid() && migrated.Learned.Length == (int)Gene.Count &&
                migrated.TailGrowthWait == null, "Older snakes extend their saved genome and learned vector");
            TestRunner.Near(migrated.Genes[Gene.TailRelief], 0.28, 1e-9, "Genome migration preserves existing values");
            TestRunner.Near(migrated.Genes[Gene.MovementDrive], 0.25, 1e-9, "Older saves default to one move attempt per second");
            TestRunner.Near(migrated.Genes[Gene.TailGrowthWindow], 0.1, 1e-9, "Older saves default to 90% calm");
            TestRunner.Near(migrated.Genes[Gene.TailGrowthCost], 0.28, 1e-9, "Older saves copy their own tail relief");
            TestRunner.Near(migrated.Genes[Gene.MovementCostMultiplier], 1, 0, "Older saves use the standard movement cost");
            TestRunner.Check(migrated.Genes[Gene.FruitGrowthOpacity] == 0 && migrated.Genes[Gene.FallSusceptibility] == 0,
                "Older saves migrate to zero base fruit growth and neutral fall susceptibility");
        }

        private static void CalmGrowthCheckpoint(string folder)
        {
            var original = new World(24, 12, 529, null);
            Snake snake = original.Snakes.Single();
            snake.Genes[Gene.MovementDrive] = 1;
            snake.Genes[Gene.VisitorArrival] = 0;
            snake.Genes[Gene.ManeuverCost] = 0;
            snake.MutatedChannels = ColorChannels.None;
            var grid = ColorGrid.Uniform(24, 12, snake.Skin);
            for (int tick = 0; tick < 8; tick++) original.Step(grid, 0);
            DateTime now = DateTime.UtcNow;
            using (var store = StateStore.Open(folder))
            {
                store.Save(original, now);
                World resumed = store.Load(now.AddSeconds(100));
                TestRunner.Check(snake.TailGrowthWait > 0 && resumed.Snakes[0].TailGrowthWait == snake.TailGrowthWait,
                    "The remaining seeded calm wait is saved and ignores time spent closed");
                int length = snake.Body.Count;
                for (int tick = 0; tick < 34; tick++)
                {
                    original.Step(grid, 0);
                    resumed.Step(grid, 0);
                }
                Snake loaded = resumed.Snakes.Single();
                TestRunner.Check(snake.Body.Count > length, "The calm-growth fixture gains at least one square");
                TestRunner.Check(loaded.Body.SequenceEqual(snake.Body) &&
                    loaded.Stress == snake.Stress && loaded.TailGrowthWait == snake.TailGrowthWait &&
                    resumed.RandomState == original.RandomState, "Seeded calm growth continues identically after reload");
            }
        }

        private static void FruitCheckpoint(string folder)
        {
            var world = new World(13, 9, 77, null);
            var stem = new Vine(world.NewId(), new Genome(), Rgb.StartingGreen) { NextFruitIn = 0 };
            stem.Squares.Add(new VineSquare(new Cell(1, 1), Rgb.StartingGreen, 3)
            {
                Nutrients = 1 + 3 * (0.005 * World.StepSeconds)
            });
            world.Vines.Add(stem);
            world.Step(ColorGrid.Uniform(13, 9, Rgb.StartingGreen), 0);

            using (var store = StateStore.Open(folder))
            {
                DateTime now = DateTime.UtcNow;
                store.Save(world, now);
                World resumed = store.Load(now);
                TestRunner.Check(resumed.Vines.Single().Squares.Count == 0 &&
                    resumed.Fruits.Single().VineId == stem.Id,
                    "Fruit can spend the last nutrient unit and resume with its source vine");
                TestRunner.Check(resumed.Vines.Single().LastSquare1.HasValue,
                    "Fruit depletion preserves the last vine coordinate in the checkpoint");
            }
        }

        private static void TouchingVinesCheckpoint(string folder)
        {
            var world = new World(14, 9, 77, null, 8);
            var red = new Rgb(1, 0, 0);
            var blue = new Rgb(0, 0, 1);
            var left = new Vine(world.NewId(), new Genome(), red);
            var right = new Vine(world.NewId(), new Genome(), blue);
            var olderVine = new Vine(world.NewId(), new Genome(), red);
            left.Squares.Add(new VineSquare(new Cell(3, 3), red, 2));
            left.Squares.Add(new VineSquare(new Cell(4, 3), red, 2));
            right.Squares.Add(new VineSquare(new Cell(4, 3), blue, 2));
            right.Squares.Add(new VineSquare(new Cell(5, 3), blue, 2));
            olderVine.Squares.Add(new VineSquare(new Cell(10, 6), red, 2));
            olderVine.Squares.Add(new VineSquare(new Cell(11, 6), blue, 2));
            world.Vines.AddRange(new[] { left, right, olderVine });
            world.Fruits.Add(new Fruit(world.NewId(), right, new Cell(2, 1), 60));

            using (var store = StateStore.Open(folder))
            {
                DateTime now = DateTime.UtcNow;
                store.Save(world, now);
                World resumed = store.Load(now);
                resumed.Step(ColorGrid.Uniform(14, 9, Rgb.StartingGreen), 0);
                store.Save(resumed, now);

                World restored = store.Load(now);
                Vine vine = restored.Vines.Single(item => item.Id == left.Id);
                TestRunner.Check(restored.Vines.Count == 2 && restored.Fruits.Single().VineId == left.Id &&
                    vine.Squares.Count == 3 && vine.Squares.Sum(square => square.Peak) == 8,
                    "A resumed board joins overlapping vines and saves their combined squares and fruit ownership");
                var average = new Rgb(0.5, 0, 0.5);
                TestRunner.Check(restored.Vines.Single(item => item.Id == olderVine.Id).Squares.All(square =>
                    Rgb.Distance(square.Tone, average) < 1e-9), "A resumed board averages mixed colors from an old vine");
            }
        }
    }
}
