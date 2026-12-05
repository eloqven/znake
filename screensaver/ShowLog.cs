using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Znake
{
    /// <summary>
    /// Append-only JSON Lines record of an endurance show. One start record, an initial
    /// scene snapshot, a scene snapshot every minute of visible runtime, and one complete
    /// record. The saved first frame is the only desktop sample a later renderer needs.
    /// </summary>
    internal sealed class ShowLog : IDisposable
    {
        internal const int Version = 1;
        private const double DefaultSnapshotSeconds = 60;
        private readonly string folder;
        private readonly StreamWriter writer;
        private readonly string show;
        private readonly double snapshotSeconds;
        private bool EveryTick { get { return snapshotSeconds <= World.StepSeconds; } }
        private double nextSnapshot;
        private bool completeWritten;
        private long lastFlashTick = -1;
        private readonly MemoryStream batch = new MemoryStream();
        private int batchRecords;
        private readonly Stopwatch batchClock = new Stopwatch();
        private readonly Dictionary<Type, DataContractJsonSerializer> serializers =
            new Dictionary<Type, DataContractJsonSerializer>();

        private ShowLog(string folder, StreamWriter writer, bool startedNew, bool completeWritten,
            double snapshotSeconds)
        {
            this.folder = folder;
            this.writer = writer;
            show = Guid.NewGuid().ToString("N");
            StartedNew = startedNew;
            this.completeWritten = completeWritten;
            this.snapshotSeconds = snapshotSeconds > 0 ? snapshotSeconds : DefaultSnapshotSeconds;
            nextSnapshot = this.snapshotSeconds;
        }

        internal bool StartedNew { get; private set; }
        internal string BackgroundPath { get { return Path.Combine(folder, "show.first-frame.png"); } }
        internal string LogPath { get { return Path.Combine(folder, "show.log.jsonl"); } }

        internal static ShowLog Open(string folder, double snapshotSeconds = DefaultSnapshotSeconds,
            bool appendCompletion = false, long checkpointOffset = 0)
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "show.log.jsonl");
            bool startedNew = !File.Exists(path) || new FileInfo(path).Length == 0;
            bool completeWritten = !appendCompletion && HasCompleteRecord(path);
            var stream = new FileStream(path, checkpointOffset == 0 ? FileMode.Append : FileMode.Open,
                FileAccess.Write, FileShare.Read);
            try
            {
                if (checkpointOffset > 0)
                {
                    if (stream.Length < checkpointOffset)
                        throw new InvalidDataException("The replay log is shorter than the saved checkpoint.");
                    stream.SetLength(checkpointOffset);
                    stream.Position = checkpointOffset;
                }
                var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
                return new ShowLog(folder, writer, startedNew, completeWritten, snapshotSeconds);
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        private static bool HasCompleteRecord(string path)
        {
            try
            {
                foreach (string line in File.ReadLines(path))
                    if (line.Contains("\"type\":\"complete\"")) return true;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return false;
        }

        internal static void Clear(string folder)
        {
            foreach (string name in new[] { "show.log.jsonl", "show.first-frame.png" })
            {
                string path = Path.Combine(folder, name);
                if (File.Exists(path)) File.Delete(path);
            }
        }

        internal void Start(World world, SaverSettings settings, Rectangle display, Image background,
            Point gridOffset, double runSeconds = 0)
        {
            bool saved = false;
            if (background != null && StartedNew)
            {
                try
                {
                    background.Save(BackgroundPath, ImageFormat.Png);
                    saved = true;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (ExternalException) { }
            }

            var record = new ShowLogStart
            {
                Show = show,
                UtcTicks = DateTime.UtcNow.Ticks,
                Seed = world.ShowSeed,
                Width = world.Width,
                Height = world.Height,
                Square = world.WidgetSquare,
                Cast = world.ShowCastSize,
                Target = world.ShowGoal,
                UntilExtinction = world.ShowUntilExtinction,
                BrowserBerryRules = world.BrowserBerryRules,
                FallingDamage = world.FallingDamage,
                FlashFallLanding = world.FlashFallLanding,
                InitialTick = world.Ticks,
                PerTick = EveryTick || world.ShowUntilExtinction,
                SourceFolder = world.SourceRunFolder,
                SourceTick = world.SourceRunTick,
                RunSeconds = runSeconds,
                TimeScale = settings.TimeScale ?? 1,
                Genes = settings.Genes == null ? new Dictionary<string, double>() : new Dictionary<string, double>(settings.Genes),
                Display = new ShowLogRect { X = display.X, Y = display.Y, Width = display.Width, Height = display.Height },
                GridOffsetX = gridOffset.X,
                GridOffsetY = gridOffset.Y,
                Background = saved ? Path.GetFileName(BackgroundPath) : null,
                Notes = "Scene snapshots carry snake, fruit, egg and vine geometry with RGB colors. " +
                    "gridOffsetX/Y plus display and square map cell coordinates onto the saved first frame. " +
                    "Desktop-derived imprint tints are omitted; render over the saved first frame."
            };
            Write(record);
        }

        internal void Record(World world, double movesPerSecond, bool force = false, double night = 0)
        {
            if (!world.ShowActive) return;
            RecordFlash(world);
            if (world.ShowComplete)
            {
                if (completeWritten) return;
                completeWritten = true;
            }
            else if (!world.ShowUntilExtinction && !EveryTick)
            {
                if (!force && world.ShowSeconds < nextSnapshot) return;
                while (nextSnapshot <= world.ShowSeconds) nextSnapshot += snapshotSeconds;
            }

            var record = new ShowLogSnapshot
            {
                Type = world.ShowComplete ? "complete" : "snapshot",
                UtcTicks = DateTime.UtcNow.Ticks,
                VisibleSeconds = world.ShowSeconds,
                Night = night,
                Tick = world.Ticks,
                Moves = world.ShowMoves,
                Population = world.Snakes.Count,
                MovesPerSecond = movesPerSecond,
                Complete = world.ShowComplete,
                FallFlash = world.FlashFallLanding ? world.FallLandingFlash : null,
                Bodies = new List<ShowLogSnake>(world.Snakes.Count),
                Fruits = new List<ShowLogMark>(world.Fruits.Count),
                Eggs = new List<ShowLogMark>(world.Eggs == null ? 0 : world.Eggs.Count),
                Vines = new List<ShowLogMark>()
            };

            foreach (Snake snake in world.Snakes)
            {
                var body = new ShowLogSnake
                {
                    Id = snake.Id,
                    Resident = snake.IsResident,
                    Entering = snake.Entering,
                    Heading = snake.Heading,
                    VisionRadius = world.BrowserBerryRules == null ? snake.EffectiveGene(Gene.VisionRadius, night) : 0,
                    BabyRadius = world.BabyForagingRadius(snake),
                    Red = Byte(snake.Skin.R),
                    Green = Byte(snake.Skin.G),
                    Blue = Byte(snake.Skin.B),
                    Points = new List<ShowLogPoint>(snake.Body.Count)
                };
                foreach (Cell point in snake.Body)
                    body.Points.Add(new ShowLogPoint { X = point.X, Y = point.Y });
                body.TailFraction = snake.TailFraction;
                if (snake.PartialTail.HasValue)
                {
                    body.Opacities = new List<double>(snake.Body.Count);
                    for (int index = 0; index < snake.Body.Count; index++)
                        body.Opacities.Add(snake.RenderOpacityAt(index, 1));
                }
                record.Bodies.Add(body);
            }

            foreach (Fruit fruit in world.Fruits)
                record.Fruits.Add(Mark(fruit.Position, fruit.Tone));
            if (world.Eggs != null)
                foreach (Egg egg in world.Eggs.Values)
                    record.Eggs.Add(Mark(egg.Position, egg.Parent.BirthColor));
            foreach (Vine vine in world.Vines)
                foreach (VineSquare square in vine.Squares)
                    record.Vines.Add(Mark(square.Position, square.Tone));

            if (force || world.ShowComplete || (!EveryTick && !world.ShowUntilExtinction))
                Write(record);
            else BufferSnapshot(record);
        }

        internal void RecordFlash(World world)
        {
            FallFlash flash = world.FallLandingFlash;
            if (!world.FlashFallLanding || flash == null || flash.Tick == lastFlashTick) return;
            Write(new ShowLogFall { Tick = flash.Tick, FallFlash = flash });
            lastFlashTick = flash.Tick;
        }

        internal static IEnumerable<RectangleF> VisionCircles(Cell head, double radius, int width, int height,
            double square, PointF offset, bool wrap)
        {
            double centerX = head.X + 0.5, centerY = head.Y + 0.5;
            int firstX = wrap && centerX + radius > width ? -width : 0;
            int lastX = wrap && centerX < radius ? width : 0;
            int firstY = wrap && centerY + radius > height ? -height : 0;
            int lastY = wrap && centerY < radius ? height : 0;
            for (int y = firstY; y <= lastY; y += Math.Max(1, height))
                for (int x = firstX; x <= lastX; x += Math.Max(1, width))
                    yield return new RectangleF((float)(offset.X + (centerX + x - radius) * square),
                        (float)(offset.Y + (centerY + y - radius) * square),
                        (float)(2 * radius * square), (float)(2 * radius * square));
        }

        internal long CheckpointOffset()
        {
            FlushSnapshots();
            writer.Flush();
            var file = (FileStream)writer.BaseStream;
            file.Flush(true);
            return file.Position;
        }

        private static ShowLogMark Mark(Cell point, Rgb tone)
        {
            return new ShowLogMark
            {
                X = point.X,
                Y = point.Y,
                Red = Byte(tone.R),
                Green = Byte(tone.G),
                Blue = Byte(tone.B)
            };
        }

        private static int Byte(double value)
        {
            return (int)Math.Round(Math.Max(0, Math.Min(1, value)) * 255);
        }

        private byte[] Serialize<T>(T record)
        {
            DataContractJsonSerializer serializer;
            if(!serializers.TryGetValue(typeof(T),out serializer))
            {
                serializer = new DataContractJsonSerializer(typeof(T),
                    new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
                serializers.Add(typeof(T),serializer);
            }
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, record);
                return stream.ToArray();
            }
        }

        private void BufferSnapshot(ShowLogSnapshot record)
        {
            byte[] raw=Serialize(record);
            if(raw.Length+1>ReplayLogBlock.MaxRawBytes)
            {
                FlushSnapshots();
                writer.WriteLine(Encoding.UTF8.GetString(raw));
                return;
            }
            if(batch.Length+raw.Length+1>ReplayLogBlock.MaxRawBytes) FlushSnapshots();
            if(batchRecords==0) batchClock.Restart();
            batch.Write(raw,0,raw.Length);
            batch.WriteByte(10);
            batchRecords++;
            // Bound live preview latency and memory, even at unrestricted simulation pace.
            if(batchRecords>=ReplayLogBlock.MaxRecords || batchClock.ElapsedMilliseconds>=80)
                FlushSnapshots();
        }

        private void FlushSnapshots()
        {
            if(batchRecords==0) return;
            byte[] raw=batch.ToArray();
            // Tiny batches are cheaper as ordinary JSONL; keep both formats readable.
            string block=batchRecords>=8?ReplayLogBlock.Encode(raw,batchRecords):null;
            if(block!=null && Encoding.UTF8.GetByteCount(block)+2<raw.Length)
                writer.WriteLine(block);
            else writer.Write(Encoding.UTF8.GetString(raw));
            batch.SetLength(0);
            batchRecords=0;
            batchClock.Reset();
        }

        private void Write<T>(T record)
        {
            FlushSnapshots();
            writer.WriteLine(Encoding.UTF8.GetString(Serialize(record)));
        }

        public void Dispose()
        {
            try { FlushSnapshots(); }
            finally { batch.Dispose(); writer.Dispose(); }
        }
    }

    [DataContract]
    internal sealed class ShowLogStart
    {
        [DataMember(Name = "type")] public string Type = "start";
        [DataMember(Name = "version")] public int Version = ShowLog.Version;
        [DataMember(Name = "snapshotEncoding")] public string SnapshotEncoding = "mixed-jsonl-deflate-v1";
        [DataMember(Name = "show")] public string Show;
        [DataMember(Name = "utcTicks")] public long UtcTicks;
        [DataMember(Name = "seed")] public uint Seed;
        [DataMember(Name = "width")] public int Width;
        [DataMember(Name = "height")] public int Height;
        [DataMember(Name = "square")] public int Square;
        [DataMember(Name = "cast")] public int Cast;
        [DataMember(Name = "target")] public long Target;
        [DataMember(Name = "untilExtinction", EmitDefaultValue = false)] public bool UntilExtinction;
        [DataMember(Name = "browserBerryAi", EmitDefaultValue = false)] public BrowserBerryOptions BrowserBerryRules;
        [DataMember(Name = "fallingDamage", EmitDefaultValue = false)] public bool FallingDamage;
        [DataMember(Name = "flashFallLanding", EmitDefaultValue = false)] public bool FlashFallLanding;
        [DataMember(Name = "initialTick", EmitDefaultValue = false)] public long InitialTick;
        [DataMember(Name = "perTick", EmitDefaultValue = false)] public bool PerTick;
        [DataMember(Name = "sourceFolder", EmitDefaultValue = false)] public string SourceFolder;
        [DataMember(Name = "sourceTick", EmitDefaultValue = false)] public long? SourceTick;
        [DataMember(Name = "runSeconds", EmitDefaultValue = false)] public double RunSeconds;
        [DataMember(Name = "timeScale")] public double TimeScale;
        [DataMember(Name = "genes")] public Dictionary<string, double> Genes;
        [DataMember(Name = "display")] public ShowLogRect Display;
        [DataMember(Name = "gridOffsetX")] public int GridOffsetX;
        [DataMember(Name = "gridOffsetY")] public int GridOffsetY;
        [DataMember(Name = "background")] public string Background;
        [DataMember(Name = "notes")] public string Notes;
    }

    [DataContract]
    internal sealed class ShowLogFall
    {
        [DataMember(Name = "type")] public string Type = "fall";
        [DataMember(Name = "tick")] public long Tick;
        [DataMember(Name = "fallFlash")] public FallFlash FallFlash;
    }

    [DataContract]
    internal sealed class ShowLogSnapshot
    {
        [DataMember(Name = "type")] public string Type;
        [DataMember(Name = "utcTicks")] public long UtcTicks;
        [DataMember(Name = "visibleSeconds")] public double VisibleSeconds;
        [DataMember(Name = "night", EmitDefaultValue = false)] public double Night;
        [DataMember(Name = "tick")] public long Tick;
        [DataMember(Name = "moves")] public long Moves;
        [DataMember(Name = "population")] public int Population;
        [DataMember(Name = "movesPerSecond")] public double MovesPerSecond;
        [DataMember(Name = "complete")] public bool Complete;
        [DataMember(Name = "fallFlash", EmitDefaultValue = false)] public FallFlash FallFlash;
        [DataMember(Name = "bodies", EmitDefaultValue = false)] public List<ShowLogSnake> Bodies;
        [DataMember(Name = "fruits")] public List<ShowLogMark> Fruits;
        [DataMember(Name = "eggs")] public List<ShowLogMark> Eggs;
        [DataMember(Name = "vines")] public List<ShowLogMark> Vines;
    }

    [DataContract]
    internal sealed class ShowLogSnake
    {
        [DataMember(Name = "id")] public long Id;
        [DataMember(Name = "resident")] public bool Resident;
        [DataMember(Name = "entering")] public bool Entering;
        [DataMember(Name = "heading")] public int Heading;
        [DataMember(Name = "visionRadius")] public double VisionRadius;
        [DataMember(Name = "babyRadius", EmitDefaultValue = false)] public double? BabyRadius;
        [DataMember(Name = "opacities", EmitDefaultValue = false)] public List<double> Opacities;
        [DataMember(Name = "tailFraction", EmitDefaultValue = false)] public double? TailFraction;
        [DataMember(Name = "red")] public int Red;
        [DataMember(Name = "green")] public int Green;
        [DataMember(Name = "blue")] public int Blue;
        [DataMember(Name = "points")] public List<ShowLogPoint> Points;
    }

    [DataContract]
    internal struct ShowLogPoint
    {
        [DataMember(Name = "x")] public int X;
        [DataMember(Name = "y")] public int Y;
    }

    [DataContract]
    internal struct ShowLogMark
    {
        [DataMember(Name = "x")] public int X;
        [DataMember(Name = "y")] public int Y;
        [DataMember(Name = "red")] public int Red;
        [DataMember(Name = "green")] public int Green;
        [DataMember(Name = "blue")] public int Blue;
    }

    [DataContract]
    internal struct ShowLogRect
    {
        [DataMember(Name = "x")] public int X;
        [DataMember(Name = "y")] public int Y;
        [DataMember(Name = "width")] public int Width;
        [DataMember(Name = "height")] public int Height;
    }
}
