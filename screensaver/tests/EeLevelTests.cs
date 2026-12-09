using System;
using System.Collections.Generic;
using System.Linq;

namespace Znake.Tests
{
    internal static class EeLevelTests
    {
        internal static void Run()
        {
            GridIsBlackFullHd();
            FoundersHaveExactLengthsAndIdenticalIndependentGenes();
            VinesAreCenteredFiveCellBlocks();
            SteppingIsDeterministicAndNative();
            KeySequenceRequiresTwoDistinctEPresses();
            FruitEatenStampUsesPreIncrementTick();
            SoundBankProducesValidCuesWithoutTouchingWorldRandom();
        }

        private static void GridIsBlackFullHd()
        {
            EeLevel.Spec spec = EeLevel.Create(EeLevel.DefaultSeed);
            TestRunner.Check(spec.World.Width == 320 && spec.World.Height == 180, "EE world is 320x180 cells");
            TestRunner.Check(spec.BlackGrid.Width == 320 && spec.BlackGrid.Height == 180, "EE black grid matches world");
            bool allBlack = true;
            for (int y = 0; y < spec.BlackGrid.Height && allBlack; y++)
                for (int x = 0; x < spec.BlackGrid.Width; x++)
                {
                    Rgb cell = spec.BlackGrid[new Cell(x, y)];
                    if (cell.R != 0 || cell.G != 0 || cell.B != 0) { allBlack = false; break; }
                }
            TestRunner.Check(allBlack, "EE initial background is black");
            TestRunner.Check(EeLevel.CellPixels == 6 && EeLevel.Width * EeLevel.CellPixels == 1920
                && EeLevel.Height * EeLevel.CellPixels == 1080, "EE nominal output is 1920x1080 at 6px per cell");
        }

        private static void FoundersHaveExactLengthsAndIdenticalIndependentGenes()
        {
            EeLevel.Spec spec = EeLevel.Create(EeLevel.DefaultSeed);
            TestRunner.Check(spec.Founders.Count == 8, "EE has eight founders");
            TestRunner.Check(spec.Founders.Select(s => s.Body.Count).SequenceEqual(Enumerable.Range(3, 8)),
                "EE founder lengths are exactly 3..10");
            TestRunner.Check(spec.World.Snakes.Count == 8, "EE world starts with only the founders");
            TestRunner.Check(spec.Founders.All(s => s.Genes.Values.SequenceEqual(spec.GenomeValues)),
                "EE founders share identical inherited gene values");
            TestRunner.Check(spec.Founders.Select(s => s.Genes.Values).Distinct().Count() == 8,
                "EE founder gene arrays are independent instances");
            TestRunner.Check(spec.Founders.All(s => s.Skin.Equals(Rgb.StartingGreen) && s.Speed == 1 && s.StaysInArena),
                "EE founders share controlled skin, speed and arena bounds");
            var occupied = new HashSet<Cell>();
            bool legal = true;
            foreach (Snake snake in spec.Founders)
                foreach (Cell cell in snake.Body)
                    if (!spec.World.Contains(cell) || !occupied.Add(cell)) legal = false;
            TestRunner.Check(legal, "EE founder bodies are in bounds and non-overlapping");
            TestRunner.Check(spec.World.ShowFounders != null && spec.World.ShowFounders.Count == 8
                && spec.World.ShowNoRespawn && spec.World.ShowActive, "EE world records founder ids with no respawn");
        }

        private static void VinesAreCenteredFiveCellBlocks()
        {
            EeLevel.Spec spec = EeLevel.Create(EeLevel.DefaultSeed);
            TestRunner.Check(spec.World.Vines.Count == 4 && spec.VineCells.Count == 4, "EE has four vines");
            var allCells = new HashSet<Cell>();
            Cell[] centers =
            {
                new Cell(79, 44), new Cell(239, 44), new Cell(79, 134), new Cell(239, 134)
            };
            for (int quadrant = 0; quadrant < 4; quadrant++)
            {
                var block = new HashSet<Cell>
                {
                    new Cell(centers[quadrant].X, centers[quadrant].Y),
                    new Cell(centers[quadrant].X + 1, centers[quadrant].Y),
                    new Cell(centers[quadrant].X, centers[quadrant].Y + 1),
                    new Cell(centers[quadrant].X + 1, centers[quadrant].Y + 1)
                };
                List<Cell> cells = spec.VineCells[quadrant];
                TestRunner.Check(cells.Count == 5 && spec.World.Vines[quadrant].Squares.Count == 5,
                    "EE vine " + quadrant + " has exactly five cells");
                TestRunner.Check(block.All(cells.Contains), "EE vine " + quadrant + " contains its centered 2x2 block");
                List<Cell> fifth = cells.Where(c => !block.Contains(c)).ToList();
                TestRunner.Check(fifth.Count == 1, "EE vine " + quadrant + " has exactly one extra cell");
                bool adjacent = fifth.Count == 1 && block.Any(b =>
                    Math.Abs(b.X - fifth[0].X) + Math.Abs(b.Y - fifth[0].Y) == 1);
                TestRunner.Check(adjacent, "EE vine " + quadrant + " extra cell is edge-connected to the block");
                foreach (Cell cell in cells)
                    TestRunner.Check(allCells.Add(cell), "EE vine cells are all distinct");
            }
            TestRunner.Check(allCells.Count == 20, "EE vines occupy twenty cells in total");
            var snakeCells = new HashSet<Cell>(spec.Founders.SelectMany(s => s.Body));
            TestRunner.Check(!allCells.Overlaps(snakeCells), "EE vine cells do not overlap founder bodies");
        }

        private static void SteppingIsDeterministicAndNative()
        {
            EeLevel.Spec first = EeLevel.Create(EeLevel.DefaultSeed);
            EeLevel.Spec second = EeLevel.Create(EeLevel.DefaultSeed);
            for (int tick = 0; tick < 50; tick++)
            {
                first.World.Step(first.BlackGrid, EeLevel.Night);
                second.World.Step(second.BlackGrid, EeLevel.Night);
            }
            TestRunner.Check(first.World.Ticks == 50 && second.World.Ticks == 50, "EE worlds advance fifty native ticks");
            TestRunner.Check(first.World.RandomState == second.World.RandomState,
                "EE identical seeds keep identical native RNG state");
            string left = Fingerprint(first.World);
            string right = Fingerprint(second.World);
            TestRunner.Check(left == right, "EE identical seeds produce identical trajectories");
            EeLevel.Spec different = EeLevel.Create(EeLevel.DefaultSeed + 1);
            for (int tick = 0; tick < 50; tick++) different.World.Step(different.BlackGrid, EeLevel.Night);
            TestRunner.Check(Fingerprint(different.World) != left, "EE different seed diverges from default seed");
        }

        private static string Fingerprint(World world)
        {
            var parts = new List<string>();
            foreach (Snake snake in world.Snakes.OrderBy(s => s.Id))
                parts.Add(snake.Id + ":" + string.Join(",", snake.Body.Select(c => c.X + "." + c.Y))
                    + ":e" + snake.Energy.ToString("R") + ":s" + snake.Stress.ToString("R")
                    + ":m" + snake.Moves + ":g" + snake.Genes.Values[0].ToString("R"));
            foreach (Vine vine in world.Vines.OrderBy(v => v.Id))
                parts.Add("v" + vine.Id + ":" + string.Join(",", vine.Squares.Select(q => q.Position.X + "." + q.Position.Y + "." + q.Nutrients.ToString("R"))));
            foreach (Fruit fruit in world.Fruits.OrderBy(f => f.Id))
                parts.Add("f" + fruit.Id + ":" + fruit.Position.X + "." + fruit.Position.Y);
            return world.Ticks + "|" + world.RandomState + "|" + world.Fruits.Count + "|" + string.Join(";", parts);
        }

        private static void FruitEatenStampUsesPreIncrementTick()
        {
            EeLevel.Spec spec = EeLevel.Create(EeLevel.DefaultSeed);
            Snake snake = spec.Founders[0];
            Cell cell = snake.Body[0];
            var fruit = new Fruit(spec.World.NewId(), spec.World.Vines[0], cell, 100);
            spec.World.Fruits.Add(fruit);
            long tick = spec.World.Ticks;
            TestRunner.Check(Ecology.Eat(spec.World, snake, cell), "EE fruit at head is eaten natively");
            TestRunner.Check(snake.LastFruitTick.HasValue && snake.LastFruitTick.Value == tick,
                "EE fruit stamp uses the pre-increment tick");
            spec.World.Step(spec.BlackGrid, EeLevel.Night);
            TestRunner.Check(spec.World.Ticks == tick + 1
                && snake.LastFruitTick.HasValue && snake.LastFruitTick.Value == spec.World.Ticks - 1,
                "EE fruit cue compares against Ticks-1 after a step");
        }

        private static void KeySequenceRequiresTwoDistinctEPresses()
        {
            var sequence = new EeKeySequence();
            TestRunner.Check(!sequence.Feed(true, false) && !sequence.Revealed, "EE first E only arms the sequence");
            TestRunner.Check(!sequence.Feed(true, true) && !sequence.Revealed, "EE key repeat does not reveal");
            TestRunner.Check(sequence.Feed(true, false) && sequence.Revealed, "EE second distinct E reveals");
            TestRunner.Check(sequence.Feed(false, false) && sequence.Revealed, "EE reveal stays latched");
            var interrupted = new EeKeySequence();
            interrupted.Feed(true, false);
            interrupted.Feed(false, false);
            TestRunner.Check(!interrupted.Feed(true, false) && !interrupted.Revealed,
                "EE non-E key resets the sequence");
            TestRunner.Check(interrupted.Feed(true, false) && interrupted.Revealed,
                "EE E-E after an interruption reveals");
            interrupted.Reset();
            TestRunner.Check(!interrupted.Revealed, "EE sequence resets explicitly");
            TestRunner.Check(!EeKeySequence.IsKeyRepeat(0), "EE keydown without repeat bit is a fresh press");
            TestRunner.Check(EeKeySequence.IsKeyRepeat(0x40000000L), "EE keydown with bit 30 is auto-repeat");
            TestRunner.Check(!EeKeySequence.IsKeyRepeat(0x3FFFFFFFL), "EE keydown low bits are not auto-repeat");
            TestRunner.Check(EeKeySequence.IsKeyRepeat(-1L), "EE keydown all bits set includes repeat");
        }

        private static void SoundBankProducesValidCuesWithoutTouchingWorldRandom()
        {
            EeLevel.Spec spec = EeLevel.Create(EeLevel.DefaultSeed);
            uint before = spec.World.RandomState;
            using (var bank = new EeSoundBank())
            {
                foreach (EeCue cue in Enum.GetValues(typeof(EeCue)))
                {
                    byte[] wav = bank.WavBytes(cue);
                    TestRunner.Check(wav.Length > 44
                        && wav[0] == 'R' && wav[1] == 'I' && wav[2] == 'F' && wav[3] == 'F'
                        && wav[8] == 'W' && wav[9] == 'A' && wav[10] == 'V' && wav[11] == 'E'
                        && wav[12] == 'f' && wav[13] == 'm' && wav[14] == 't' && wav[15] == ' ',
                        "EE sound cue " + cue + " is a WAV");
                    TestRunner.Check(BitConverter.ToInt16(wav, 20) == 1 && BitConverter.ToInt16(wav, 22) == 1
                        && BitConverter.ToInt32(wav, 24) == 22050 && BitConverter.ToInt16(wav, 34) == 16,
                        "EE sound cue " + cue + " is mono 22050Hz 16-bit PCM");
                    TestRunner.Check(wav[36] == 'd' && wav[37] == 'a' && wav[38] == 't' && wav[39] == 'a'
                        && BitConverter.ToInt32(wav, 40) == wav.Length - 44,
                        "EE sound cue " + cue + " data chunk matches its payload");
                    TestRunner.Check(bank.DurationSeconds(cue) > 0.05 && bank.DurationSeconds(cue) < 10,
                        "EE sound cue " + cue + " has a bounded duration");
                }
                byte[] ambient = bank.WavBytes(EeCue.Ambient);
                TestRunner.Check(ambient.Length > 44, "EE ambient bed is generated");
                bank.Play(EeCue.Fruit);
                bank.Muted = true;
                bank.Play(EeCue.Fruit);
                bank.Muted = false;
            }
            TestRunner.Check(spec.World.RandomState == before, "EE sound generation does not consume world RNG");
        }
    }
}
