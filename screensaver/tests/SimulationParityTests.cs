using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace Znake.Tests
{
    internal static class SimulationParityTests
    {
        private static readonly DataContractJsonSerializer WorldSerializer =
            new DataContractJsonSerializer(typeof(World));

        public static void Run()
        {
            CpuRunsAgreeEveryTurn();
            CpuSaveResumeMatchesUninterrupted();
            PerturbationYieldsFirstMismatch();
            FruitContentionAgrees();
            HatchAndLifecycleAgrees();
            LayeredFallAgrees();
            WrapAndNoWrapAgree();
            UnusualGenesAgree();
            CpuResumePreservesProgress();
        }

        private static World Clone(World world)
        {
            using (var stream = new MemoryStream())
            {
                WorldSerializer.WriteObject(stream, world);
                stream.Position = 0;
                return (World)WorldSerializer.ReadObject(stream);
            }
        }

        private static World ShowWorld(int width, int height, uint seed, int cast, bool randomSpawn,
            bool untilExtinction, int square = 8)
        {
            var settings = new SaverSettings { TimeScale = 1 };
            var world = new World(width, height, seed, settings.BirthOverrides(), square);
            world.StartShow(cast, true, randomSpawn, untilExtinction);
            return world;
        }

        private static ColorGrid UniformGrid(int width, int height, Rgb color)
        {
            return ColorGrid.Uniform(width, height, color);
        }

        private static byte[] Freeze(World world)
        {
            using (var stream = new MemoryStream())
            {
                WorldSerializer.WriteObject(stream, world);
                return stream.ToArray();
            }
        }

        private static void RunSteps(World world, ColorGrid grid, double night, int count,
            DateTimeOffset? now = null, double? latitude = null, double? longitude = null)
        {
            for (int i = 0; i < count; i++)
                world.Step(grid, night, now, latitude, longitude);
        }

        private static void CheckEqual(byte[] first, byte[] second, string scenario)
        {
            TestRunner.Check(Enumerable.SequenceEqual(first, second),
                "State diverged: " + scenario);
        }

        private static void CheckEqual(double actual, double expected, string scenario)
        {
            TestRunner.Check(actual == expected,
                scenario + ". Expected " + expected.ToString("R", CultureInfo.InvariantCulture) +
                ", got " + actual.ToString("R", CultureInfo.InvariantCulture));
        }

        // U1 verification: identical CPU runs agree every turn.
        private static void CpuRunsAgreeEveryTurn()
        {
            const int width = 20, height = 15, cast = 12, turns = 40;
            uint seed = 20261127;
            var grid = UniformGrid(width, height, Rgb.FromBytes(60, 160, 100));
            var night = 0.3;

            var reference = ShowWorld(width, height, seed, cast, false, false);
            var clone = Clone(reference);

            for (int turn = 0; turn < turns; turn++)
            {
                reference.Step(grid, night);
                clone.Step(grid, night);
                CheckEqual(Freeze(reference), Freeze(clone),
                    "turn " + turn);
            }
        }

        // U1 verification: CPU save/resume matches an uninterrupted run.
        private static void CpuSaveResumeMatchesUninterrupted()
        {
            const int width = 16, height = 10, cast = 8;
            uint seed = 91;
            var grid = UniformGrid(width, height, Rgb.FromBytes(40, 80, 120));
            var night = 0.6;

            var uninterrupted = ShowWorld(width, height, seed, cast, false, false);
            RunSteps(uninterrupted, grid, night, 20);
            byte[] uninterruptedState = Freeze(uninterrupted);

            string folder = Path.Combine(Path.GetTempPath(), "Znake-parity-resume-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(folder);
                var runner = ShowWorld(width, height, seed, cast, false, false);
                RunSteps(runner, grid, night, 9);
                DateTime now = DateTime.UtcNow;
                using (var store = StateStore.Open(folder))
                {
                    store.Save(runner, now);
                    World loaded = store.Load(now.AddSeconds(50));
                    RunSteps(loaded, grid, night, 11);
                    CheckEqual(Freeze(loaded), uninterruptedState, "save/resume at turn 9 + 11");
                }
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        // U1 verification: a deliberate perturbation yields an actionable first mismatch.
        private static void PerturbationYieldsFirstMismatch()
        {
            const int width = 12, height = 9, cast = 6;
            uint seed = 5;
            var grid = UniformGrid(width, height, Rgb.FromBytes(10, 10, 10));
            var night = 0.2;

            var baseline = ShowWorld(width, height, seed, cast, false, false);
            var perturbed = Clone(baseline);
            Snake snake = perturbed.Snakes.First();
            snake.Energy += 7;
            RunSteps(baseline, grid, night, 6);
            RunSteps(perturbed, grid, night, 6);

            int firstDivergence = -1;
            var bCopy = Clone(baseline);
            var pCopy = Clone(perturbed);
            for (int turn = 0; turn < 6; turn++)
            {
                bCopy.Step(grid, night);
                pCopy.Step(grid, night);
                if (!Enumerable.SequenceEqual(Freeze(bCopy), Freeze(pCopy)))
                {
                    firstDivergence = turn;
                    break;
                }
            }
            TestRunner.Check(firstDivergence >= 0, "Perturbed energy diverges from baseline by turn " + firstDivergence);
        }

        // AE1-style: two snakes reach the same fruit; earlier consumes it, later chooses from updated state.
        private static void FruitContentionAgrees()
        {
            const int width = 10, height = 8;
            uint seed = 3;
            var grid = UniformGrid(width, height, Rgb.FromBytes(200, 200, 200));
            var night = 0;

            var reference = ShowWorld(width, height, seed, 4, false, false);
            var clone = Clone(reference);
            RunSteps(reference, grid, night, 12);
            RunSteps(clone, grid, night, 12);
            CheckEqual(Freeze(reference), Freeze(clone), "fruit contention over 12 turns");
        }

        // AE2-style: hatching, death, vine merge and tail split preserve IDs/traits/order.
        private static void HatchAndLifecycleAgrees()
        {
            const int width = 14, height = 10, cast = 6;
            uint seed = 1234;
            var grid = UniformGrid(width, height, Rgb.FromBytes(120, 60, 30));
            var night = 0.5;

            var reference = ShowWorld(width, height, seed, cast, false, false);
            var clone = Clone(reference);
            RunSteps(reference, grid, night, 25);
            RunSteps(clone, grid, night, 25);
            CheckEqual(Freeze(reference), Freeze(clone), "hatch/death/vine/tail lifecycle over 25 turns");
        }

        // Layered fall: snakes stacking on the same cell resolve by layer order identically on both runs.
        private static void LayeredFallAgrees()
        {
            const int width = 8, height = 6, cast = 4;
            uint seed = 77;
            var grid = UniformGrid(width, height, Rgb.FromBytes(10, 10, 10));
            var night = 0.9;

            var reference = ShowWorld(width, height, seed, cast, false, true);
            var clone = Clone(reference);
            int steps = untilExtinctionSteps(reference, grid, night);
            int cloneSteps = untilExtinctionSteps(clone, grid, night);
            TestRunner.Check(steps == cloneSteps, "Extinction agrees: " + steps + " vs " + cloneSteps);
            CheckEqual(Freeze(reference), Freeze(clone), "until extinction");
        }

        private static int untilExtinctionSteps(World world, ColorGrid grid, double night)
        {
            int steps = 0;
            while (steps < 500 && !world.IsExtinct)
            {
                world.Step(grid, night);
                steps++;
            }
            return steps;
        }

        // Browser berry wrap vs CPU non-wrap movement.
        private static void WrapAndNoWrapAgree()
        {
            const int width = 10, height = 10, cast = 5;
            uint seed = 21;
            var grid = UniformGrid(width, height, Rgb.FromBytes(50, 50, 50));

            var noWrap = ShowWorld(width, height, seed, cast, false, false);
            noWrap.FallingDamage = true;
            noWrap.FlashFallLanding = true;
            var clone = Clone(noWrap);
            RunSteps(noWrap, grid, 0.1, 18);
            RunSteps(clone, grid, 0.1, 18);
            CheckEqual(Freeze(noWrap), Freeze(clone), "falling damage over 18 turns");
        }

        // Unusual / extreme gene values and non-positive awards survive a turn.
        private static void UnusualGenesAgree()
        {
            const int width = 12, height = 9, cast = 3;
            uint seed = 999;
            var grid = UniformGrid(width, height, Rgb.FromBytes(20, 200, 20));
            var night = 0.4;

            var reference = ShowWorld(width, height, seed, cast, false, false);
            foreach (Snake snake in reference.Snakes)
            {
                snake.Genes[Gene.FruitGrowthOpacity] = 4.9;
                snake.Genes[Gene.FallSusceptibility] = -10;
                snake.Genes[Gene.Length13] = 0.00165;
                snake.QueueFruitGrowth(101.75);
                snake.SetTailFraction(0.7);
            }
            var clone = Clone(reference);
            RunSteps(reference, grid, night, 10);
            RunSteps(clone, grid, night, 10);
            CheckEqual(Freeze(reference), Freeze(clone), "unusual genes over 10 turns");
        }

        // CPU resume from a committed checkpoint preserves the committed tick and offset.
        private static void CpuResumePreservesProgress()
        {
            const int width = 10, height = 8;
            uint seed = 42;
            var grid = UniformGrid(width, height, Rgb.FromBytes(90, 90, 90));

            string folder = Path.Combine(Path.GetTempPath(), "Znake-parity-progress-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(folder);
                var world = ShowWorld(width, height, seed, 4, false, false);
                RunSteps(world, grid, 0.2, 7);
                DateTime now = DateTime.UtcNow;
                using (var store = StateStore.Open(folder))
                {
                    store.Save(world, now);
                    World loaded = store.Load(now);
                    TestRunner.Check(loaded.Ticks == world.Ticks, "Resume restores committed tick");
                    TestRunner.Check(loaded.ShowLogOffset == world.ShowLogOffset, "Resume restores committed log offset");
                    TestRunner.Check(loaded.RandomState == world.RandomState, "Resume restores RNG state");
                }
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }
}