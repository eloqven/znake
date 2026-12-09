using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Media;

namespace Znake
{
    /// <summary>
    /// EE level factory: one continuous 320x180 world at a nominal 6px per cell
    /// (1920x1080), black initial field, eight founders with identical inherited
    /// genes and whole initial lengths 3..10, and four centered five-cell vines.
    /// All unspecified experimental choices are fixed here, deterministically,
    /// and recorded by the live form: seed, night=0, common heading/skin/speed,
    /// spawn table, and a seeded independent draw for each vine's fifth cell.
    /// Setup draws never consume the simulation RNG beyond the World constructor.
    /// </summary>
    internal static class EeLevel
    {
        internal const int Width = 320;
        internal const int Height = 180;
        internal const int CellPixels = 6;
        internal const int FounderCount = 8;
        internal const uint DefaultSeed = 20261209;
        internal const double Night = 0;
        internal const double VineNutrients = 2;

        // Heading east for every founder; body trails west from the head cell.
        private static readonly Cell[] FounderHeads =
        {
            new Cell(32, 24), new Cell(96, 36), new Cell(160, 60), new Cell(224, 72),
            new Cell(288, 108), new Cell(64, 120), new Cell(128, 144), new Cell(256, 156)
        };

        internal sealed class Spec
        {
            internal World World;
            internal ColorGrid BlackGrid;
            internal List<Snake> Founders;
            internal List<List<Cell>> VineCells;
            internal double[] GenomeValues;
            internal uint Seed;
        }

        internal static Cell[] VineBlockOrigins()
        {
            return new[]
            {
                new Cell(79, 44), new Cell(239, 44),
                new Cell(79, 134), new Cell(239, 134)
            };
        }

        internal static ColorGrid CreateBlackGrid()
        {
            return ColorGrid.Uniform(Width, Height, new Rgb(0, 0, 0));
        }

        internal static Spec Create(uint seed)
        {
            var world = new World(Width, Height, seed, null, 1);
            double[] original = (double[])world.Snakes[0].Genes.Values.Clone();
            world.Snakes.Clear();
            world.ShowActive = true;
            world.ShowNoRespawn = true;
            world.ShowCastSize = FounderCount;
            world.ShowUntilExtinction = false;
            world.ShowGoal = long.MaxValue / 4;

            var occupied = new HashSet<Cell>();
            var founders = new List<Snake>();
            for (int i = 0; i < FounderCount; i++)
            {
                int length = 3 + i;
                Cell head = FounderHeads[i];
                var body = new List<Cell>();
                for (int j = 0; j < length; j++) body.Add(new Cell(head.X - j, head.Y));
                foreach (Cell cell in body)
                    if (!world.Contains(cell) || !occupied.Add(cell))
                        throw new InvalidOperationException("EE founder spawn is out of bounds or overlapping.");
                var genes = new Genome { Values = (double[])original.Clone() };
                var snake = new Snake(world.NewId(), false, genes, Rgb.StartingGreen, body, 0)
                {
                    Speed = 1,
                    StaysInArena = true
                };
                founders.Add(snake);
                world.Snakes.Add(snake);
            }
            world.ShowFounders = founders.Select(s => s.Id).ToList();

            if (founders.Count != FounderCount
                || !founders.Select(s => s.Body.Count).SequenceEqual(Enumerable.Range(3, FounderCount))
                || founders.Any(s => !s.Genes.Values.SequenceEqual(original))
                || founders.Select(s => s.Genes.Values).Distinct().Count() != FounderCount)
                throw new InvalidOperationException("EE initial conditions failed.");

            var vineCells = new List<List<Cell>>();
            Cell[] origins = VineBlockOrigins();
            for (int quadrant = 0; quadrant < origins.Length; quadrant++)
            {
                Cell origin = origins[quadrant];
                var block = new List<Cell>
                {
                    new Cell(origin.X, origin.Y), new Cell(origin.X + 1, origin.Y),
                    new Cell(origin.X, origin.Y + 1), new Cell(origin.X + 1, origin.Y + 1)
                };
                List<Cell> candidates = EdgeAdjacentCells(block)
                    .Where(cell => world.Contains(cell) && !occupied.Contains(cell))
                    .ToList();
                if (candidates.Count == 0)
                    throw new InvalidOperationException("EE vine has no free edge-adjacent cell.");
                var draw = new SaverRandom(unchecked(seed * 2654435761u + 0x9E3779B9u * (uint)(quadrant + 1)));
                Cell fifth = candidates[draw.Index(candidates.Count)];

                var cells = new List<Cell>(block) { fifth };
                var vine = new Vine(world.NewId(), new Genome { Values = (double[])original.Clone() },
                    Rgb.StartingGreen);
                foreach (Cell cell in cells)
                {
                    if (!occupied.Add(cell))
                        throw new InvalidOperationException("EE vine cells overlap existing actors.");
                    vine.Squares.Add(new VineSquare(cell, Rgb.StartingGreen, VineNutrients));
                }
                world.Vines.Add(vine);
                vineCells.Add(cells);
            }
            world.VineContactsChecked = false;

            return new Spec
            {
                World = world,
                BlackGrid = CreateBlackGrid(),
                Founders = founders,
                VineCells = vineCells,
                GenomeValues = original,
                Seed = seed
            };
        }

        private static List<Cell> EdgeAdjacentCells(List<Cell> block)
        {
            var inside = new HashSet<Cell>(block);
            var adjacent = new List<Cell>();
            var seen = new HashSet<Cell>();
            foreach (Cell cell in block)
                foreach (Cell direction in Cell.Directions)
                {
                    Cell neighbour = cell.Move(direction);
                    if (!inside.Contains(neighbour) && seen.Add(neighbour)) adjacent.Add(neighbour);
                }
            return adjacent;
        }
    }

    /// <summary>Two distinct E key-downs reveal the EE entry; key repeat and
    /// any interleaved non-E key do not advance it. Reveal latches for the session.</summary>
    internal sealed class EeKeySequence
    {
        private int pending;
        internal bool Revealed { get; private set; }

        internal bool Feed(bool isEKey, bool isRepeat)
        {
            if (Revealed) return true;
            if (isRepeat) return false;
            if (!isEKey)
            {
                pending = 0;
                return false;
            }
            pending++;
            if (pending >= 2)
            {
                Revealed = true;
                return true;
            }
            return false;
        }

        internal void Reset()
        {
            pending = 0;
            Revealed = false;
        }

        /// <summary>WM_KEYDOWN LParam bit 30 (previous key state) marks auto-repeat.</summary>
        internal static bool IsKeyRepeat(long lParam)
        {
            return (lParam & 0x40000000L) != 0;
        }
    }

    internal enum EeCue
    {
        Unlock,
        Fruit,
        Growth,
        Vine,
        Death,
        Ambient
    }

    /// <summary>
    /// Procedural EE sound design: generated 16-bit WAVs played through
    /// System.Media.SoundPlayer. Generation uses a private fixed-seed Random,
    /// never the world SaverRandom, so audio cannot perturb simulation or RNG.
    /// </summary>
    internal sealed class EeSoundBank : IDisposable
    {
        private const int SampleRate = 22050;
        private readonly Dictionary<EeCue, byte[]> wavs = new Dictionary<EeCue, byte[]>();
        private readonly Dictionary<EeCue, SoundPlayer> players = new Dictionary<EeCue, SoundPlayer>();
        private readonly Dictionary<EeCue, MemoryStream> streams = new Dictionary<EeCue, MemoryStream>();
        private bool disposed;

        internal bool Muted { get; set; }

        internal EeSoundBank()
        {
            foreach (EeCue cue in Enum.GetValues(typeof(EeCue))) wavs[cue] = CueBytes(cue);
        }

        private static readonly Dictionary<EeCue, byte[]> SharedWavs = new Dictionary<EeCue, byte[]>();

        internal static byte[] CueBytes(EeCue cue)
        {
            byte[] wav;
            if (!SharedWavs.TryGetValue(cue, out wav))
            {
                wav = BuildCue(cue);
                SharedWavs[cue] = wav;
            }
            return wav;
        }

        internal byte[] WavBytes(EeCue cue) { return wavs[cue]; }

        internal double DurationSeconds(EeCue cue)
        {
            return (wavs[cue].Length - 44) / 2.0 / SampleRate;
        }

        internal void Play(EeCue cue)
        {
            if (disposed || Muted) return;
            try
            {
                SoundPlayer player = PlayerFor(cue);
                player.Stop();
                player.Play();
            }
            catch (InvalidOperationException) { }
        }

        internal void StartAmbient()
        {
            if (disposed || Muted) return;
            try { PlayerFor(EeCue.Ambient).PlayLooping(); }
            catch (InvalidOperationException) { }
        }

        internal void StopAmbient()
        {
            SoundPlayer player;
            if (players.TryGetValue(EeCue.Ambient, out player)) player.Stop();
        }

        private SoundPlayer PlayerFor(EeCue cue)
        {
            SoundPlayer player;
            if (players.TryGetValue(cue, out player)) return player;
            var stream = new MemoryStream(wavs[cue], false);
            streams[cue] = stream;
            player = new SoundPlayer(stream);
            players[cue] = player;
            return player;
        }

        private static SoundPlayer lastOncePlayer;
        private static MemoryStream lastOnceStream;

        /// <summary>Fire-and-forget cue (menu unlock) with no owning bank/form.</summary>
        internal static void PlayCueOnce(EeCue cue)
        {
            try
            {
                byte[] wav = CueBytes(cue);
                if (lastOncePlayer != null) { lastOncePlayer.Stop(); lastOncePlayer.Dispose(); }
                if (lastOnceStream != null) lastOnceStream.Dispose();
                lastOnceStream = new MemoryStream(wav, false);
                lastOncePlayer = new SoundPlayer(lastOnceStream);
                lastOncePlayer.Play();
            }
            catch (InvalidOperationException) { }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (SoundPlayer player in players.Values) player.Dispose();
            foreach (MemoryStream stream in streams.Values) stream.Dispose();
            players.Clear();
            streams.Clear();
        }

        private static byte[] BuildCue(EeCue cue)
        {
            double seconds;
            Func<double, double> sample;
            var noise = new Random(1234);
            switch (cue)
            {
                case EeCue.Unlock:
                    seconds = 0.55;
                    sample = delegate(double t)
                    {
                        double envelope = Math.Exp(-5 * t);
                        double tone = t < 0.18 ? Tone(660, t) : Tone(990, t - 0.18);
                        return 0.30 * envelope * tone + 0.10 * envelope * Tone(1320, t);
                    };
                    break;
                case EeCue.Fruit:
                    seconds = 0.16;
                    sample = delegate(double t)
                    {
                        double frequency = 700 + 450 * (t / 0.16);
                        return 0.26 * Math.Exp(-14 * t) * Math.Sin(2 * Math.PI * frequency * t);
                    };
                    break;
                case EeCue.Growth:
                    seconds = 0.24;
                    sample = delegate(double t)
                    {
                        return 0.20 * Math.Exp(-9 * t) * (Tone(440, t) + 0.6 * Tone(660, t));
                    };
                    break;
                case EeCue.Vine:
                    seconds = 0.30;
                    sample = delegate(double t)
                    {
                        double jitter = noise.NextDouble() * 2 - 1;
                        return 0.10 * Math.Exp(-6 * t) * (Tone(196, t) + 0.5 * jitter * Math.Sin(2 * Math.PI * 29 * t));
                    };
                    break;
                case EeCue.Death:
                    seconds = 0.40;
                    sample = delegate(double t)
                    {
                        double frequency = 150 - 95 * (t / 0.40);
                        return 0.30 * Math.Exp(-7 * t) * Math.Sin(2 * Math.PI * frequency * t);
                    };
                    break;
                default: // Ambient: seamless 4-second pad (integer cycles per loop).
                    seconds = 4.0;
                    sample = delegate(double t)
                    {
                        double tremolo = 0.75 + 0.25 * Math.Sin(2 * Math.PI * 0.25 * t);
                        return 0.10 * tremolo * (Tone(110, t) + Tone(165, t) + Tone(220, t) + 0.5 * Tone(330, t));
                    };
                    break;
            }
            int frames = (int)(seconds * SampleRate);
            var buffer = new byte[44 + frames * 2];
            using (var writer = new BinaryWriter(new MemoryStream(buffer)))
            {
                writer.Write(new[] { 'R', 'I', 'F', 'F' });
                writer.Write(buffer.Length - 8);
                writer.Write(new[] { 'W', 'A', 'V', 'E' });
                writer.Write(new[] { 'f', 'm', 't', ' ' });
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(SampleRate);
                writer.Write(SampleRate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(new[] { 'd', 'a', 't', 'a' });
                writer.Write(frames * 2);
                for (int i = 0; i < frames; i++)
                {
                    double value = Math.Max(-1, Math.Min(1, sample(i / (double)SampleRate)));
                    writer.Write((short)Math.Round(value * short.MaxValue));
                }
            }
            return buffer;
        }

        private static double Tone(double frequency, double t)
        {
            return Math.Sin(2 * Math.PI * frequency * t);
        }
    }
}
