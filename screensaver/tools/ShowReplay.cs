using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading.Tasks;

namespace Znake.Replay
{
#pragma warning disable 0649
    [DataContract]
    internal sealed class Record
    {
        [DataMember(Name = "type")] public string Type;
        [DataMember(Name = "version")] public int Version;
        [DataMember(Name = "show")] public string Show;
        [DataMember(Name = "utcTicks")] public long UtcTicks;
        [DataMember(Name = "seed")] public uint Seed;
        [DataMember(Name = "width")] public int Width;
        [DataMember(Name = "height")] public int Height;
        [DataMember(Name = "square")] public int Square;
        [DataMember(Name = "cast")] public int Cast;
        [DataMember(Name = "target")] public long Target;
        [DataMember(Name = "untilExtinction")] public bool UntilExtinction;
        [DataMember(Name = "browserBerryAi")] public BrowserBerryOptions BrowserBerryRules;
        [DataMember(Name = "initialTick")] public long InitialTick;
        [DataMember(Name = "sourceFolder")] public string SourceFolder;
        [DataMember(Name = "sourceTick")] public long? SourceTick;
        [DataMember(Name = "fallFlash")] public FallFlash FallFlash;
        [DataMember(Name = "flashFallLanding")] public bool FlashFallLanding;
        [DataMember(Name = "runSeconds")] public double RunSeconds;
        [DataMember(Name = "timeScale")] public double TimeScale;
        [DataMember(Name = "genes")] public Dictionary<string, double> Genes;
        [DataMember(Name = "display")] public ShowRect Display;
        [DataMember(Name = "gridOffsetX")] public int GridOffsetX;
        [DataMember(Name = "gridOffsetY")] public int GridOffsetY;
        [DataMember(Name = "background")] public string Background;
        [DataMember(Name = "notes")] public string Notes;
        [DataMember(Name = "visibleSeconds")] public double VisibleSeconds;
        [DataMember(Name = "night")] public double Night;
        [DataMember(Name = "tick")] public long Tick;
        [DataMember(Name = "moves")] public long Moves;
        [DataMember(Name = "population")] public int Population;
        [DataMember(Name = "movesPerSecond")] public double MovesPerSecond;
        [DataMember(Name = "complete")] public bool Complete;
        [DataMember(Name = "bodies")] public List<Body> Bodies;
        [DataMember(Name = "fruits")] public List<Mark> Fruits;
        [DataMember(Name = "eggs")] public List<Mark> Eggs;
        [DataMember(Name = "vines")] public List<Mark> Vines;

        internal Record WithFallFlash(FallFlash flash)
        {
            var result = (Record)MemberwiseClone();
            result.FallFlash = flash;
            return result;
        }

        internal IEnumerable<RectangleF> VisionCircles(Body body, double square, PointF offset)
        {
            if (body.Points == null || body.Points.Count == 0) return Enumerable.Empty<RectangleF>();
            double radius = BrowserBerryRules == null ? body.VisionRadius : body.BabyRadius.GetValueOrDefault();
            Mark head = body.Points[0];
            if (!(radius > 0) || (BrowserBerryRules != null &&
                (head.X < 0 || head.Y < 0 || head.X >= Width || head.Y >= Height)))
                return Enumerable.Empty<RectangleF>();
            return ShowLog.VisionCircles(new Cell(head.X, head.Y), Math.Min(100, radius), Width, Height,
                square, offset, BrowserBerryRules != null && !BrowserBerryRules.Walls);
        }
    }

    [DataContract]
    internal sealed class Body
    {
        [DataMember(Name = "id")] public long Id;
        [DataMember(Name = "resident")] public bool Resident;
        [DataMember(Name = "entering")] public bool Entering;
        [DataMember(Name = "heading")] public int Heading;
        [DataMember(Name = "visionRadius")] public double VisionRadius;
        [DataMember(Name = "babyRadius")] public double? BabyRadius;
        [DataMember(Name = "opacities")] public List<double> Opacities;
        [DataMember(Name = "tailFraction")] public double? TailFraction;
        [DataMember(Name = "red")] public int Red;
        [DataMember(Name = "green")] public int Green;
        [DataMember(Name = "blue")] public int Blue;
        [DataMember(Name = "points")] public List<Mark> Points;

        internal double Opacity(int index)
        {
            if (TailFraction.HasValue)
            {
                if (!(TailFraction.Value > 0 && TailFraction.Value <= 1)) throw new InvalidDataException("Invalid canonical tail fraction.");
                return index == Points.Count-1 ? TailFraction.Value : 1;
            }
            return Opacities == null || index >= Opacities.Count ? 1 : Numbers.Unit(Opacities[index]);
        }
    }

    [DataContract]
    internal struct Mark
    {
        [DataMember(Name = "x")] public int X;
        [DataMember(Name = "y")] public int Y;
        [DataMember(Name = "red")] public int Red;
        [DataMember(Name = "green")] public int Green;
        [DataMember(Name = "blue")] public int Blue;
    }

    [DataContract]
    internal sealed class ShowRect
    {
        [DataMember(Name = "x")] public int X;
        [DataMember(Name = "y")] public int Y;
        [DataMember(Name = "width")] public int Width;
        [DataMember(Name = "height")] public int Height;
    }
#pragma warning restore 0649

    [DataContract]
    internal sealed class ReplayRenderMetadata
    {
        [DataMember(Name = "timeline")] public string Timeline = "";
        [DataMember(Name = "fps")] public double Fps;
        [DataMember(Name = "ticksPerFrame")] public string TicksPerFrame = "";
        [DataMember(Name = "initialTick")] public long InitialTick;
        [DataMember(Name = "finalTick")] public long FinalTick;
        [DataMember(Name = "frameCount")] public long FrameCount;
        [DataMember(Name = "requestedEncoder")] public string RequestedEncoder = "";
        [DataMember(Name = "actualEncoder")] public string ActualEncoder = "";
        [DataMember(Name = "renderer")] public string Renderer = "";
        [DataMember(Name = "fallback", EmitDefaultValue = false)] public bool Fallback;
        [DataMember(Name = "fallbackReason", EmitDefaultValue = false)] public string FallbackReason;
        [DataMember(Name = "mp4File", EmitDefaultValue = false)] public string Mp4File;
        [DataMember(Name = "validationSeconds", EmitDefaultValue = false)] public double ValidationSeconds;
        [DataMember(Name = "encodeSeconds", EmitDefaultValue = false)] public double EncodeSeconds;
        [DataMember(Name = "paintSeconds", EmitDefaultValue = false)] public double PaintSeconds;
        [DataMember(Name = "readbackSeconds", EmitDefaultValue = false)] public double ReadbackSeconds;
        [DataMember(Name = "pipeSeconds", EmitDefaultValue = false)] public double PipeSeconds;
        [DataMember(Name = "publishSeconds", EmitDefaultValue = false)] public double? PublishSeconds;
        [DataMember(Name = "totalSeconds", EmitDefaultValue = false)] public double? TotalSeconds;
        [DataMember(Name = "renderedUtc")] public string RenderedUtc = "";
    }

    // Cooperative cancellation shared by the replay executable and the panel.
    // The file is polled between frames and while waiting for FFmpeg to exit.
    internal sealed class ExportCancellation
    {
        private readonly string path;
        internal ExportCancellation(string path)
        {
            this.path = String.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path);
        }
        internal bool IsCancellationRequested
        {
            get { return Program.ConsoleCanceled || (path != null && File.Exists(path)); }
        }
        internal void ThrowIfCancellationRequested()
        {
            if (IsCancellationRequested) throw new OperationCanceledException("Export canceled.");
        }
    }

    internal sealed class StreamResult
    {
        internal int ExitCode;
        internal long FramesWritten;
        internal double ElapsedSeconds;
        internal double PaintSeconds;
        internal double ReadbackSeconds;
        internal double PipeSeconds;
    }

    internal static class Program
    {
        internal static volatile bool ConsoleCanceled;

        private static int Main(string[] args)
        {
            Console.CancelKeyPress += delegate(object sender, ConsoleCancelEventArgs e)
            {
                e.Cancel = true;
                ConsoleCanceled = true;
            };
            return Run(args);
        }

        internal static int Run(string[] args)
        {
            string log = null, output = null, frames = null, backgroundOverride = null, cancelFile = null;
            string encoder = "auto";
            double hold = 1.0, fps = 30.0, speed = 1.0;
            FrameRatio ratio = FrameRatio.Parse("1");
            bool ratioSet = false, legacy = false, fpsSet = false, legacyHints = false;
            bool keepFrames = false, visionOverlay = false, gameTime = false, allowLargeExport = false;
            int statsOpacity = 0;
            ConsoleCanceled = false;

            try
            {
                for (int index = 0; index < args.Length; index++)
                {
                    switch (args[index])
                    {
                        case "--log": log = Next(args, ref index); break;
                        case "--out": output = Next(args, ref index); break;
                        case "--frames": frames = Next(args, ref index); break;
                        case "--background": backgroundOverride = Next(args, ref index); break;
                        case "--hold": hold = Double.Parse(Next(args, ref index), CultureInfo.InvariantCulture); legacyHints = true; break;
                        case "--fps": fps = Double.Parse(Next(args, ref index), CultureInfo.InvariantCulture); fpsSet = true; break;
                        case "--speed":
                        case "--legacy-speed": speed = Double.Parse(Next(args, ref index), CultureInfo.InvariantCulture); legacy = true; break;
                        case "--ticks-per-frame": ratio = FrameRatio.Parse(Next(args, ref index)); ratioSet = true; break;
                        case "--game-time": gameTime = true; legacyHints = true; break;
                        case "--encoder": encoder = Next(args, ref index).ToLowerInvariant(); break;
                        case "--vision": visionOverlay = true; break;
                        case "--stats-background-opacity": statsOpacity = Int32.Parse(Next(args, ref index), CultureInfo.InvariantCulture); if(statsOpacity<0 || statsOpacity>100) throw new ArgumentOutOfRangeException("stats-background-opacity"); break;
                        case "--keep-frames": keepFrames = true; break;
                        case "--cancel-file": cancelFile = Next(args, ref index); break;
                        case "--allow-large-export": allowLargeExport = true; break;
                        default:
                            Console.Error.WriteLine("Unknown argument: " + args[index]);
                            return 2;
                    }
                }
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.Message);
                return 2;
            }

            if (log == null)
            {
                log = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Znake", "Widget", "Show", "show.log.jsonl");
            }
            if (!File.Exists(log))
            {
                Console.Error.WriteLine("No show log at " + log);
                return 1;
            }
            if (ratioSet && legacy) { Console.Error.WriteLine("Choose --ticks-per-frame or --legacy-speed, not both."); return 2; }
            legacy |= !ratioSet && legacyHints;
            if (legacy && !fpsSet) fps = 12.5;
            if (!FrameRatio.PositiveFinite(fps) || !FrameRatio.PositiveFinite(speed) || !FrameRatio.PositiveFinite(hold))
            { Console.Error.WriteLine("FPS, hold and legacy speed must be positive and finite."); return 2; }
            if (legacy) Console.WriteLine("Legacy playback compatibility mode; missing recorded states are not reconstructed.");

            string folder = Path.GetDirectoryName(Path.GetFullPath(log));
            if (output == null) output = Path.Combine(folder, "show-replay.mp4");

            IEnumerable<Record> records = ReadLog(log);
            Record start = records.FirstOrDefault(record => record.Type == "start");
            if (start == null)
            {
                Console.Error.WriteLine("The log has no start record.");
                return 1;
            }
            IEnumerable<Record> snapshots = records.Where(record => record.Type == "snapshot" || record.Type == "complete");
            string backgroundPath = backgroundOverride != null
                ? (backgroundOverride == "none" ? null : backgroundOverride)
                : (start.Background == null ? null : Path.Combine(folder, start.Background));
            try { output = ValidateOutputPath(log, output, backgroundPath); }
            catch (Exception error) { Console.Error.WriteLine(error.Message); return 2; }
            if (!legacy)
                return EncodeFrameReplay(log,start,backgroundPath,output,fps,ratio,encoder,visionOverlay,statsOpacity,allowLargeExport,cancelFile);
            if (start.UntilExtinction && !keepFrames)
                return EncodeExtinctionReplay(snapshots, start, backgroundPath, output, fps, speed, encoder, visionOverlay,statsOpacity,cancelFile);

            List<Record> scenes = snapshots
                .OrderBy(record => record.VisibleSeconds)
                .ToList();
            if (scenes.Count == 0)
            {
                Console.Error.WriteLine("The log has no scene snapshots.");
                return 1;
            }

            long frameLimit = 0;
            long[] sceneFrames = null;
            gameTime |= start.UntilExtinction;
            List<FallFlash> flashes = records.Where(record => record.Type == "fall" && record.FallFlash != null)
                .Select(record => record.FallFlash).ToList();
            double effectiveHold = ComputeHold(hold, speed);
            if (gameTime)
            {
                double startSeconds = scenes[0].VisibleSeconds;
                double elapsed = scenes[scenes.Count - 1].VisibleSeconds - startSeconds;
                frameLimit = Math.Max(1L, (long)Math.Round(ComputeHold(elapsed, speed) * fps));
                var timeline = scenes.Select(scene => new
                    {
                        Scene = scene,
                        Frame = Math.Min(frameLimit - 1,
                            (long)Math.Round(ComputeHold(scene.VisibleSeconds - startSeconds, speed) * fps))
                    })
                    .GroupBy(scene => scene.Frame).Select(atFrame => atFrame.Last()).ToList();
                scenes = timeline.Select(scene => scene.Scene).ToList();
                sceneFrames = timeline.Select(scene => scene.Frame).ToArray();
            }
            bool frameTimed = gameTime;
            if (flashes.Count > 0)
            {
                if (!gameTime)
                {
                    frameLimit = Math.Max(1, (long)Math.Round(effectiveHold * fps * scenes.Count));
                    sceneFrames = Enumerable.Range(0, scenes.Count).Select(index =>
                        Math.Min(frameLimit - 1, (long)Math.Round(effectiveHold * fps * index))).ToArray();
                }
                AddFallFrames(ref scenes, ref sceneFrames, frameLimit, flashes, fps, speed, gameTime, start.InitialTick);
                frameTimed = true;
            }
            try
            {
            using (Bitmap background = LoadBackground(backgroundPath, start))
            {
                string frameRoot = frames == null ? folder : Path.GetFullPath(frames);
                frames = Path.Combine(frameRoot, "replay-frames-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(frames);

                Console.WriteLine("show " + start.Show + " seed " + start.Seed + " cast " + start.Cast +
                    " target " + start.Target + " scenes " + scenes.Count +
                    " fps " + fps.ToString("0.###", CultureInfo.InvariantCulture) +
                    " speed " + speed.ToString("0.###", CultureInfo.InvariantCulture) + "x");
                long outlines = 0;
                var renderClock = Stopwatch.StartNew();
                var cancellation = new ExportCancellation(cancelFile);
                for (int index = 0; index < scenes.Count; index++)
                {
                    if (index % 25 == 0) cancellation.ThrowIfCancellationRequested();
                    string path = FramePath(frames, index);
                    using (Bitmap frame = new Bitmap(background.Width, background.Height, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics graphics = Graphics.FromImage(frame))
                            outlines += PaintFrame(graphics, background, start, scenes[index], visionOverlay);
                        PaintNumericHud(frame,start,scenes[index],statsOpacity);
                        frame.Save(path, ImageFormat.Png);
                    }
                    if (index % 100 == 0 || index == scenes.Count - 1)
                        Console.WriteLine("frame " + (index + 1) + "/" + scenes.Count + " t=" +
                            scenes[index].VisibleSeconds.ToString("F1", CultureInfo.InvariantCulture) + "s");
                }
                Console.WriteLine("Drawn vision outlines: " + outlines + "; frame render seconds: " +
                    renderClock.Elapsed.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture));

                string list = Path.Combine(frames, "frames.txt");
                using (var writer = new StreamWriter(list, false, new UTF8Encoding(false)))
                {
                    for (int index = 0; index < scenes.Count; index++)
                    {
                        WriteConcatFrame(writer, FramePath(frames, index), frameTimed);
                        double duration = effectiveHold;
                        if (frameTimed)
                        {
                            long nextFrame = index + 1 < scenes.Count ? sceneFrames[index + 1] : frameLimit;
                            duration = (nextFrame - sceneFrames[index]) / fps;
                        }
                        writer.WriteLine("duration " + duration.ToString("0.######", CultureInfo.InvariantCulture));
                    }
                    WriteConcatFrame(writer, FramePath(frames, scenes.Count - 1), frameTimed);
                }

                string ffmpeg = FindFfmpeg();
                if (ffmpeg == null)
                {
                    Console.WriteLine("Frames written to " + frames + "; ffmpeg was not found, so no mp4 was encoded.");
                    return 0;
                }

                string selectedCodec = SelectCodec(ffmpeg, encoder);
                Console.WriteLine("encoding with " + selectedCodec);
                var encodeClock = Stopwatch.StartNew();
                int encodeExit = RunFfmpegEncode(ffmpeg, list, fps, frameLimit, selectedCodec, output, cancellation);
                if (encodeExit != 0 && selectedCodec != "libx264")
                {
                    Console.WriteLine("GPU encoder " + selectedCodec + " failed (exit " + encodeExit + "); falling back to libx264.");
                    encodeExit = RunFfmpegEncode(ffmpeg, list, fps, frameLimit, "libx264", output, cancellation);
                }
                Console.WriteLine("Encode seconds: " + encodeClock.Elapsed.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture));
                if (encodeExit != 0) return encodeExit;

                Console.WriteLine("wrote " + output);
                if (keepFrames)
                    Console.WriteLine("Frames kept in " + frames);
                else
                {
                    try { Directory.Delete(frames, true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            }
            catch (OperationCanceledException) { Console.Error.WriteLine("Export canceled."); return 3; }
            catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
            return 0;
        }

        // Collapse duplicate snapshots of the same tick (regular finalization/resume), retaining the last state.
        // Never reconstruct a missing tick from sparse recordings.
        internal static IEnumerable<Record> FrameScenes(IEnumerable<Record> records, long initialTick)
        {
            Record pending = null;
            FallFlash flash = null;
            foreach (Record record in records)
            {
                if (record.Type == "fall") { flash = record.FallFlash; continue; }
                if (record.Type != "snapshot" && record.Type != "complete") continue;
                if (pending == null)
                {
                    if (record.Tick != initialTick) throw new InvalidDataException("Missing initial tick " + initialTick + ".");
                }
                else if (record.Tick != pending.Tick)
                {
                    if (record.Tick != pending.Tick + 1)
                        throw new InvalidDataException("Sparse or out-of-order recording: missing tick after " + pending.Tick +
                            ". Use --legacy-speed for sparse logs; missing states cannot be reconstructed.");
                    // A completed segment followed by a resumed tick is no longer the final scene.
                    pending.Complete = false;
                    yield return pending;
                }
                else if (record.FallFlash == null) record.FallFlash = pending.FallFlash;
                if (record.FallFlash == null && flash != null && flash.Tick == record.Tick) record.FallFlash = flash;
                pending = record;
            }
            if (pending == null) throw new InvalidDataException("The log has no scene snapshots.");
            yield return pending;
        }

        internal static long FrameTimeline(IEnumerable<Record> scenes, long initialTick, FrameRatio ratio,
            Action<Record,long> writeFrames)
        {
            Record last = null;
            long count = 0;
            foreach (Record scene in scenes)
            {
                if (last != null)
                {
                    long next = ratio.FirstFrame(checked(scene.Tick - initialTick));
                    long copies = next - count;
                    if (copies > 0) writeFrames(last,copies);
                    count = next;
                }
                last = scene;
            }
            if (last == null) throw new InvalidDataException("No frame scenes.");
            // The final recorded state is always emitted exactly once, even when the ratio skips it.
            writeFrames(last,1);
            return checked(count+1);
        }

        private static int EncodeFrameReplay(string log, Record start, string backgroundPath,
            string output, double fps, FrameRatio ratio, string encoder, bool visionOverlay, int statsOpacity,
            bool allowLargeExport, string cancelFile)
        {
            string temporary = null, temporarySidecar = null;
            var totalClock = Stopwatch.StartNew();
            try
            {
                output = ValidateOutputPath(log, output, backgroundPath);
                string sidecar = output + ".render.json";
                string suffix = Guid.NewGuid().ToString("N");
                temporary = output + "." + suffix + ".mp4";
                temporarySidecar = sidecar + "." + suffix + ".tmp";
                var cancellation = new ExportCancellation(cancelFile);

                // Refuse a live writer and hold the read lock across validation and streaming.
                using (var stable = new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.Read))
                {
                    cancellation.ThrowIfCancellationRequested();
                    RenderProgress.Emit("validate",0,0,"",0);
                    var validationClock=Stopwatch.StartNew();
                    // Decode the log once. Validation, first encode and any CPU retry
                    // share the same scene objects and therefore the same exact continuity.
                    List<Record> scenes = FrameScenes(ReadLog(log,true,cancellation),start.InitialTick).ToList();
                    if (scenes.Count == 0) throw new InvalidDataException("The log has no scene snapshots.");
                    Record last = scenes[scenes.Count-1];
                    long count = ratio.FrameCount(checked(last.Tick-start.InitialTick));
                    CheckLargeExportPolicy(count, allowLargeExport);
                    double validationSeconds=validationClock.Elapsed.TotalSeconds;
                    Console.WriteLine("Replay validation seconds: "+validationSeconds.ToString("F3",CultureInfo.InvariantCulture));
                    Console.WriteLine("Frame-relative replay: " + count + " frames, ticks/frame " + ratio +
                        ", " + fps.ToString("R",CultureInfo.InvariantCulture) + " FPS; final tick " + last.Tick);
                    if (count > RenderLimits.WarnExportFrameLimit || fps > 120)
                        Console.Error.WriteLine("Warning: large export; rendering may take substantial time and disk space.");
                    cancellation.ThrowIfCancellationRequested();
                    string ffmpeg = FindFfmpeg();
                    if (ffmpeg == null) throw new InvalidOperationException("ffmpeg is required for frame-relative replay.");
                    string codec;
                    bool fallback=false;
                    string fallbackReason=null;
                    double encodeSeconds=0, paintSeconds=0, readbackSeconds=0, pipeSeconds=0;
                    long framesWritten=0;
                    using (Bitmap background = LoadBackground(backgroundPath,start))
                    {
                        RenderProgress.Emit("select",0,count,encoder,0);
                        codec = SelectCodec(ffmpeg,encoder);
                        if (IsRequestedHardware(encoder) &&
                            !String.Equals(codec,RequestedCodec(encoder),StringComparison.OrdinalIgnoreCase))
                        {
                            fallback=true;
                            fallbackReason="probe-unavailable";
                        }
                        var encodeClock=Stopwatch.StartNew();
                        StreamResult result = StreamEncode(ffmpeg,scenes,start,
                            background,temporary,fps,1,codec,visionOverlay,statsOpacity,ratio,count,cancellation);
                        encodeSeconds+=result.ElapsedSeconds;
                        paintSeconds+=result.PaintSeconds;
                        readbackSeconds+=result.ReadbackSeconds;
                        pipeSeconds+=result.PipeSeconds;
                        framesWritten=result.FramesWritten;
                        if (result.ExitCode != 0 && codec != "libx264")
                        {
                            codec="libx264";
                            fallback=true;
                            fallbackReason=String.IsNullOrEmpty(fallbackReason) ? "encode-error" : fallbackReason+"+encode-error";
                            Console.WriteLine("Encoder exited with " + result.ExitCode + ". Retrying with libx264.");
                            RenderProgress.Emit("retry",0,count,codec,0);
                            TryDelete(temporary);
                            result = StreamEncode(ffmpeg,scenes,start,
                                background,temporary,fps,1,codec,visionOverlay,statsOpacity,ratio,count,cancellation);
                            encodeSeconds+=result.ElapsedSeconds;
                            paintSeconds+=result.PaintSeconds;
                            readbackSeconds+=result.ReadbackSeconds;
                            pipeSeconds+=result.PipeSeconds;
                            framesWritten=result.FramesWritten;
                        }
                        if (result.ExitCode != 0) return result.ExitCode;
                        if (framesWritten != count) throw new InvalidDataException("Frame count changed during export.");
                        RenderProgress.Emit("finalize",count,count,codec,encodeClock.ElapsedMilliseconds);
                        var metadata = new ReplayRenderMetadata
                        {
                            Timeline="ticks-per-frame",
                            Fps=fps,
                            TicksPerFrame=ratio.ToString(),
                            InitialTick=start.InitialTick,
                            FinalTick=last.Tick,
                            FrameCount=count,
                            RequestedEncoder=encoder,
                            ActualEncoder=codec,
                            Renderer="gdi-cpu",
                            Fallback=fallback,
                            FallbackReason=fallbackReason,
                            Mp4File=Path.GetFileName(output),
                            ValidationSeconds=validationSeconds,
                            EncodeSeconds=encodeSeconds,
                            PaintSeconds=paintSeconds,
                            ReadbackSeconds=readbackSeconds,
                            PipeSeconds=pipeSeconds,
                            RenderedUtc=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)
                        };
                        WriteRenderMetadata(temporarySidecar,metadata);
                        cancellation.ThrowIfCancellationRequested();
                        var publishClock=Stopwatch.StartNew();
                        PublishRenderPair(temporary,temporarySidecar,output,sidecar);
                        double publishSeconds=publishClock.Elapsed.TotalSeconds;
                        metadata.PublishSeconds=publishSeconds;
                        metadata.TotalSeconds=totalClock.Elapsed.TotalSeconds;
                        try { UpdatePublicationTimings(sidecar,publishSeconds,metadata.TotalSeconds.Value); }
                        catch (Exception updateError)
                        {
                            Console.Error.WriteLine("Warning: could not update publication timing metadata: "+updateError.Message);
                        }
                        RenderProgress.Emit("complete",count,count,codec,totalClock.ElapsedMilliseconds);
                        Console.WriteLine("wrote " + output);
                    }
                }
                return 0;
            }
            catch (OperationCanceledException) { Console.Error.WriteLine("Export canceled."); return 3; }
            catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
            finally { TryDelete(temporary); TryDelete(temporarySidecar); }
        }

        private static int EncodeExtinctionReplay(IEnumerable<Record> scenes, Record start, string backgroundPath,
            string output, double fps, double speed, string encoder, bool visionOverlay, int statsOpacity,
            string cancelFile)
        {
            string ffmpeg = FindFfmpeg();
            if (ffmpeg == null)
            {
                Console.Error.WriteLine("ffmpeg is required to stream the extinction replay.");
                return 1;
            }

            string temporary = null;
            try
            {
                output = ValidateOutputPath(null, output, backgroundPath);
                temporary = output + "." + Guid.NewGuid().ToString("N") + ".mp4";
                var cancellation = new ExportCancellation(cancelFile);
                cancellation.ThrowIfCancellationRequested();
                using (Bitmap background = LoadBackground(backgroundPath, start))
                {
                    string codec = SelectCodec(ffmpeg, encoder);
                    Console.WriteLine("Streaming " + start.Cast + "-snake replay with " + codec);
                    StreamResult result = StreamEncode(ffmpeg, scenes, start, background, temporary, fps, speed, codec, visionOverlay,statsOpacity,null,0,cancellation);
                    if (result.ExitCode != 0 && codec != "libx264")
                    {
                        Console.WriteLine("GPU encoder exited with " + result.ExitCode + ". Retrying with libx264.");
                        TryDelete(temporary);
                        result = StreamEncode(ffmpeg, scenes, start, background, temporary, fps, speed, "libx264", visionOverlay,statsOpacity,null,0,cancellation);
                    }
                    if (result.ExitCode != 0) return result.ExitCode;
                }
                PublishSingleFile(temporary, output);
                Console.WriteLine("wrote " + output);
                return 0;
            }
            catch (OperationCanceledException) { Console.Error.WriteLine("Export canceled."); return 3; }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.Message);
                return 1;
            }
            finally
            {
                TryDelete(temporary);
            }
        }

        private static StreamResult StreamEncode(string ffmpeg, IEnumerable<Record> scenes, Record start, Bitmap background,
            string output, double fps, double speed, string codec, bool visionOverlay, int statsOpacity,
            FrameRatio ratio, long expectedFrames, ExportCancellation cancellation)
        {
            string dimensions = background.Width + "x" + background.Height;
            string filter = ratio != null && !start.UntilExtinction ? " -vf \"pad=ceil(iw/2)*2:ceil(ih/2)*2\"" : dimensions == "1920x1080" ? "" :
                " -vf \"scale=1920:1080:force_original_aspect_ratio=decrease,pad=1920:1080:(ow-iw)/2:(oh-ih)/2,setsar=1\"";
            string arguments = "-hide_banner -loglevel error -y -f rawvideo -pixel_format bgra -video_size " + dimensions +
                " -framerate " + fps.ToString("R", CultureInfo.InvariantCulture) + " -i pipe:0" + filter +
                " -pix_fmt yuv420p " + String.Join(" ", BuildEncoderArgs(codec)) + " -movflags +faststart \"" + output + "\"";
            var info = new ProcessStartInfo(ffmpeg, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardError = true
            };
            var result = new StreamResult();
            var renderClock=Stopwatch.StartNew();
            using (Process process = Process.Start(info))
            {
                var errorText = new StringBuilder();
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    lock (errorText)
                    {
                        if (errorText.Length > 4096) errorText.Remove(0, errorText.Length - 4096);
                        errorText.AppendLine(e.Data);
                    }
                };
                process.BeginErrorReadLine();
                IOException pipeError = null;
                long paintTicks=0, copyTicks=0, pipeTicks=0, lastReport=0;
                long framesWritten = 0;
                bool canceled=false;
                if(ratio!=null) RenderProgress.Emit("frames",0,expectedFrames,codec,0);
                try
                {
                    using (Stream input = process.StandardInput.BaseStream)
                    using (var frame = new Bitmap(background.Width, background.Height, PixelFormat.Format32bppArgb))
                    {
                        var pixels = new byte[checked(frame.Width * frame.Height * 4)];
                        Record painted = null;
                        long outlines = 0;
                        Action<Record,long> emit = (scene, copies) =>
                        {
                            cancellation.ThrowIfCancellationRequested();
                            if (painted != scene)
                            {
                                long begin=Stopwatch.GetTimestamp();
                                using (Graphics graphics = Graphics.FromImage(frame))
                                    outlines += PaintFrame(graphics, background, start, scene, visionOverlay);
                                PaintNumericHud(frame,start,scene,statsOpacity);
                                paintTicks+=Stopwatch.GetTimestamp()-begin;
                                begin=Stopwatch.GetTimestamp();
                                CopyPixels(frame, pixels);
                                copyTicks+=Stopwatch.GetTimestamp()-begin;
                                painted = scene;
                            }
                            for (long copy = 0; copy < copies; copy++)
                            {
                                cancellation.ThrowIfCancellationRequested();
                                long begin=Stopwatch.GetTimestamp();
                                input.Write(pixels, 0, pixels.Length);
                                pipeTicks+=Stopwatch.GetTimestamp()-begin;
                                framesWritten++;
                                long elapsed=renderClock.ElapsedMilliseconds;
                                if(ratio!=null && (elapsed-lastReport>=250 || framesWritten==expectedFrames))
                                {
                                    RenderProgress.Emit("frames",framesWritten,expectedFrames,codec,elapsed);
                                    lastReport=elapsed;
                                }
                            }
                            if (framesWritten % 250 < copies || scene.Complete)
                                Console.WriteLine("streamed " + framesWritten + " frames through tick " + scene.Tick);
                        };
                        if (ratio == null) StreamTimeline(scenes,fps,speed,emit,start.InitialTick);
                        else if (FrameTimeline(scenes,start.InitialTick,ratio,emit) != expectedFrames || framesWritten != expectedFrames)
                            throw new InvalidDataException("Frame count changed during export.");
                        Console.WriteLine("Drawn vision outlines: " + outlines);
                    }
                }
                catch (IOException error) { pipeError = error; }
                catch (OperationCanceledException) { canceled = true; }
                finally
                {
                    if (!canceled && cancellation.IsCancellationRequested) canceled = true;
                    if (!canceled) canceled = !WaitForEncoderExit(process,cancellation);
                    if (canceled)
                    {
                        TryKill(process);
                        try { process.WaitForExit(5000); } catch (Exception) { }
                    }
                    else process.WaitForExit();
                }
                result.FramesWritten=framesWritten;
                result.ElapsedSeconds=renderClock.Elapsed.TotalSeconds;
                result.PaintSeconds=(double)paintTicks/Stopwatch.Frequency;
                result.ReadbackSeconds=(double)copyTicks/Stopwatch.Frequency;
                result.PipeSeconds=(double)pipeTicks/Stopwatch.Frequency;
                Console.WriteLine(String.Format(CultureInfo.InvariantCulture,
                    "Replay timing seconds: total={0:F3} paint={1:F3} readback={2:F3} pipe={3:F3} frames={4} codec={5}",
                    result.ElapsedSeconds,result.PaintSeconds,result.ReadbackSeconds,result.PipeSeconds,framesWritten,codec));
                if (canceled) throw new OperationCanceledException("Export canceled.");
                try { result.ExitCode=process.ExitCode; } catch (InvalidOperationException) { result.ExitCode=1; }
                if (pipeError != null && result.ExitCode == 0) throw pipeError;
                if (result.ExitCode != 0)
                {
                    string detail;
                    lock (errorText) detail=errorText.ToString().Trim();
                    if (!String.IsNullOrEmpty(detail)) Console.Error.WriteLine(detail);
                }
                return result;
            }
        }

        private static bool WaitForEncoderExit(Process process, ExportCancellation cancellation)
        {
            while (!process.WaitForExit(200))
            {
                // The caller's cancellation check happens between frames; while the
                // encoder drains, poll the same flag so a cancel cannot hang here.
                if (cancellation != null && cancellation.IsCancellationRequested) return false;
            }
            return true;
        }

        private static void TryKill(Process process)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            catch (NotSupportedException) { }
        }

        private static void StreamTimeline(IEnumerable<Record> scenes, double fps, double speed,
            Action<Record, long> writeFrames, long initialTick)
        {
            Record lastScene = null;
            Record pendingFrame = null;
            long frameCount = 0;
            foreach (Record scene in scenes)
            {
                if (scene.Tick != (lastScene == null ? initialTick : lastScene.Tick + 1) ||
                    Math.Abs(scene.VisibleSeconds - (scene.Tick - initialTick) * World.StepSeconds) > 1e-6)
                    throw new InvalidDataException("Missing or out-of-order extinction replay step at tick " + scene.Tick + ".");
                long framesAtStep = (long)Math.Round(ComputeHold(scene.VisibleSeconds, speed) * fps);
                if (lastScene != null && framesAtStep > frameCount)
                {
                    // Reserve the last frame so extinction can replace it even at low playback frame rates.
                    if (pendingFrame != null) writeFrames(pendingFrame, 1);
                    long copies = framesAtStep - frameCount - 1;
                    if (copies > 0) writeFrames(lastScene, copies);
                    pendingFrame = lastScene;
                    frameCount = framesAtStep;
                }
                lastScene = scene;
                if (scene.Complete) break;
            }
            if (lastScene == null) throw new InvalidDataException("The log has no scene snapshots.");
            writeFrames(lastScene, 1);
        }

        internal static void AddFallFrames(ref List<Record> scenes, ref long[] sceneFrames, long frameLimit,
            List<FallFlash> flashes, double fps, double speed, bool gameTime, long initialTick)
        {
            var layers = new SortedDictionary<long, Record>();
            for (int index = 0; index < scenes.Count; index++) layers[sceneFrames[index]] = scenes[index];
            var marks = new Dictionary<long, FallFlash>();
            int snapshotIndex = 0;
            foreach (FallFlash flash in flashes.OrderBy(item => item.Tick))
            {
                long begin, end;
                if (gameTime)
                {
                    begin = (long)Math.Round((flash.Tick - initialTick) * World.StepSeconds * fps / speed);
                    end = (long)Math.Round((flash.Tick - initialTick + 1) * World.StepSeconds * fps / speed);
                }
                else
                {
                    while (snapshotIndex + 1 < scenes.Count && scenes[snapshotIndex + 1].Tick <= flash.Tick) snapshotIndex++;
                    long step = scenes[snapshotIndex].Tick;
                    long firstFrame = sceneFrames[snapshotIndex];
                    long nextFrame = snapshotIndex + 1 < scenes.Count ? sceneFrames[snapshotIndex + 1] : frameLimit;
                    long nextTick = snapshotIndex + 1 < scenes.Count ? scenes[snapshotIndex + 1].Tick : step + 1;
                    double framesPerTick = (nextFrame - firstFrame) / (double)Math.Max(1, nextTick - step);
                    begin = firstFrame + (long)Math.Round((flash.Tick - step) * framesPerTick);
                    end = firstFrame + (long)Math.Round((flash.Tick - step + 1) * framesPerTick);
                }
                if (begin >= frameLimit && flash.Tick == scenes[scenes.Count - 1].Tick)
                {
                    begin = frameLimit - 1;
                    end = frameLimit;
                }
                if (begin < 0 || begin >= frameLimit || end <= begin) continue;
                marks[begin] = flash;
                if (!marks.ContainsKey(end)) marks[end] = null;
                if (!layers.ContainsKey(begin)) layers[begin] = null;
                if (end < frameLimit && !layers.ContainsKey(end)) layers[end] = null;
            }
            var active = scenes[0];
            FallFlash current = null;
            scenes = new List<Record>(layers.Count);
            sceneFrames = layers.Keys.ToArray();
            foreach (var layer in layers)
            {
                if (layer.Value != null) active = layer.Value;
                FallFlash changed;
                if (marks.TryGetValue(layer.Key, out changed)) current = changed;
                scenes.Add(active.WithFallFlash(current));
            }
        }

        private static int PaintFrame(Graphics graphics, Bitmap background, Record start, Record scene, bool visionOverlay)
        {
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.DrawImageUnscaled(background, 0, 0);
            graphics.CompositingMode = CompositingMode.SourceOver;
            return DrawScene(graphics, start, scene, visionOverlay);
        }

        private static void CopyPixels(Bitmap frame, byte[] pixels)
        {
            var bounds = new Rectangle(0, 0, frame.Width, frame.Height);
            BitmapData data = frame.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int rowBytes = frame.Width * 4;
                if (data.Stride == rowBytes) Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                else
                    for (int row = 0; row < frame.Height; row++)
                        Marshal.Copy(IntPtr.Add(data.Scan0, row * data.Stride), pixels, row * rowBytes, rowBytes);
            }
            finally { frame.UnlockBits(data); }
        }

        private static string FramePath(string folder, int index)
        {
            return Path.Combine(folder, "frame-" + index.ToString("D6", CultureInfo.InvariantCulture) + ".png");
        }

        private static void WriteConcatFrame(StreamWriter writer, string path, bool gameTime)
        {
            writer.WriteLine("file '" + path.Replace("'", "'\\''") + "'");
            // The image demuxer's default 25 fps time base rounds short holds before the output fps filter.
            if (gameTime) writer.WriteLine("option framerate 1000");
        }

        internal static double ComputeHold(double hold, double speed)
        {
            return hold / Math.Max(1e-6, speed);
        }

        internal static string FormatFilter(double fps)
        {
            return "fps=" + fps.ToString("0.###", CultureInfo.InvariantCulture) + ",format=yuv420p";
        }

        internal static string[] BuildEncoderArgs(string codec)
        {
            if (codec == "h264_nvenc")
                return new[] { "-c:v", "h264_nvenc", "-preset", "p4", "-cq", "19" };
            if (codec == "h264_amf")
                return new[] { "-c:v", "h264_amf", "-quality", "balanced" };
            if (codec == "h264_qsv")
                return new[] { "-c:v", "h264_qsv", "-preset", "medium" };
            return new[] { "-c:v", "libx264", "-preset", "medium", "-crf", "18" };
        }

        private static string SelectCodec(string ffmpeg, string requested)
        {
            if (requested == "cpu" || requested == "libx264") return "libx264";
            string encodersOutput = QueryEncoders(ffmpeg);
            string[] candidates;
            if (requested == "nvenc") candidates = new[] { "h264_nvenc" };
            else if (requested == "amf") candidates = new[] { "h264_amf" };
            else if (requested == "qsv") candidates = new[] { "h264_qsv" };
            else candidates = new[] { "h264_nvenc", "h264_amf", "h264_qsv" };

            foreach (string candidate in candidates)
            {
                if (encodersOutput.IndexOf(candidate, StringComparison.OrdinalIgnoreCase) >= 0 &&
                    ProbeEncoder(ffmpeg, candidate))
                    return candidate;
            }
            return "libx264";
        }

        internal static bool IsRequestedHardware(string requested)
        {
            return requested == "nvenc" || requested == "amf" || requested == "qsv";
        }

        internal static string RequestedCodec(string requested)
        {
            if (requested == "nvenc") return "h264_nvenc";
            if (requested == "amf") return "h264_amf";
            if (requested == "qsv") return "h264_qsv";
            return null;
        }

        private static string QueryEncoders(string ffmpeg)
        {
            try
            {
                string stdout, stderr;
                RunProcessBounded(ffmpeg, "-hide_banner -encoders", 3000, out stdout, out stderr);
                return stdout ?? "";
            }
            catch (Exception) { return ""; }
        }

        private static bool ProbeEncoder(string ffmpeg, string codec)
        {
            try
            {
                string stdout, stderr;
                return RunProcessBounded(ffmpeg,
                    "-hide_banner -y -f lavfi -i color=c=black:s=128x128:d=0.08 -frames:v 1 -pix_fmt yuv420p -c:v " +
                    codec + " -f null -", 5000, out stdout, out stderr) == 0;
            }
            catch (Exception) { return false; }
        }

        // Drain stdout and stderr concurrently before waiting so a chatty child
        // cannot fill a pipe buffer and deadlock the probe.
        private static int RunProcessBounded(string executable, string arguments, int timeoutMilliseconds,
            out string stdout, out string stderr)
        {
            stdout = "";
            stderr = "";
            var info = new ProcessStartInfo(executable, arguments)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (Process process = Process.Start(info))
            {
                Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
                Task<string> errorTask = process.StandardError.ReadToEndAsync();
                bool exited = process.WaitForExit(timeoutMilliseconds);
                if (!exited)
                {
                    TryKill(process);
                    try { process.WaitForExit(1000); } catch (Exception) { }
                }
                try { Task.WaitAll(new[] { outputTask, errorTask }, 2000); }
                catch (AggregateException) { }
                if (outputTask.Status == TaskStatus.RanToCompletion) stdout = outputTask.Result;
                if (errorTask.Status == TaskStatus.RanToCompletion) stderr = errorTask.Result;
                return exited ? process.ExitCode : -1;
            }
        }

        private static int RunFfmpegEncode(string ffmpeg, string list, double fps, long frameLimit, string codec,
            string output, ExportCancellation cancellation)
        {
            if (cancellation != null) cancellation.ThrowIfCancellationRequested();
            string encoderArgs = String.Join(" ", BuildEncoderArgs(codec));
            string limitArgs = frameLimit > 0 ? " -frames:v " + frameLimit.ToString(CultureInfo.InvariantCulture) : "";
            string arguments = "-y -f concat -safe 0 -i \"" + list + "\" -vf \"" + FormatFilter(fps) +
                "\" " + encoderArgs + limitArgs + " -movflags +faststart \"" + output + "\"";
            var info = new ProcessStartInfo(ffmpeg, arguments)
            {
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (Process process = Process.Start(info))
            {
                var errorText = new StringBuilder();
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    lock (errorText)
                    {
                        if (errorText.Length > 4096) errorText.Remove(0, errorText.Length - 4096);
                        errorText.AppendLine(e.Data);
                    }
                };
                process.BeginErrorReadLine();
                while (!process.WaitForExit(200))
                {
                    if (cancellation != null && cancellation.IsCancellationRequested)
                    {
                        TryKill(process);
                        try { process.WaitForExit(5000); } catch (Exception) { }
                        throw new OperationCanceledException("Export canceled.");
                    }
                }
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    string detail;
                    lock (errorText) detail = errorText.ToString().Trim();
                    if (!String.IsNullOrEmpty(detail)) Console.Error.WriteLine(detail);
                }
                return process.ExitCode;
            }
        }

        private static string Next(string[] args, ref int index)
        {
            if (index + 1 >= args.Length) throw new ArgumentException("Missing value after " + args[index]);
            return args[++index];
        }

        internal static IEnumerable<Record> ReadLog(string path, bool strict = false, ExportCancellation cancellation = null)
        {
            var serializer = new DataContractJsonSerializer(typeof(Record));
            int seen = 0;
            foreach (string line in ReplayLogBlock.ReadLines(path))
            {
                    if ((++seen & 63) == 0 && cancellation != null) cancellation.ThrowIfCancellationRequested();
                    if (String.IsNullOrWhiteSpace(line)) continue;
                    Record record;
                    try
                    {
                        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(line)))
                            record = (Record)serializer.ReadObject(stream);
                    }
                    catch (SerializationException)
                    {
                        // A live writer can leave the final line incomplete; legacy keeps what is complete.
                        if (strict) throw new InvalidDataException("Malformed frame-relative replay record.");
                        continue;
                    }
                    if (record != null) yield return record;
            }
        }

        private static Bitmap LoadBackground(string path, Record start)
        {
            int width = start.Display == null || start.Display.Width <= 0 ? 1920 : start.Display.Width;
            int height = start.Display == null || start.Display.Height <= 0 ? 1080 : start.Display.Height;
            var background = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            if (path != null && File.Exists(path))
            {
                using (var source = new Bitmap(path))
                using (Graphics graphics = Graphics.FromImage(background))
                {
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(source, 0, 0, width, height);
                }
            }
            else
            {
                using (Graphics graphics = Graphics.FromImage(background))
                    graphics.Clear(Color.FromArgb(255, 12, 16, 18));
            }
            return background;
        }

        internal static int DrawScene(Graphics graphics, Record start, Record scene, bool visionOverlay = false)
        {
            int square = start.Square > 0 ? start.Square : 24;
            int offsetX = start.GridOffsetX;
            int offsetY = start.GridOffsetY;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            int outlines = visionOverlay ? DrawVisionOverlay(graphics, start, scene, offsetX, offsetY, square) : 0;

            if (scene.Vines != null)
                foreach (Mark mark in scene.Vines)
                    using (var brush = new SolidBrush(Color.FromArgb(110, Clamp(mark.Red), Clamp(mark.Green), Clamp(mark.Blue))))
                        graphics.FillRectangle(brush, offsetX + mark.X * square, offsetY + mark.Y * square, square - 1, square - 1);

            if (scene.Fruits != null)
                foreach (Mark mark in scene.Fruits)
                    using (var brush = new SolidBrush(Color.FromArgb(255, Clamp(mark.Red), Clamp(mark.Green), Clamp(mark.Blue))))
                        graphics.FillEllipse(brush, offsetX + mark.X * square + square * 0.18f,
                            offsetY + mark.Y * square + square * 0.18f, square * 0.64f, square * 0.64f);

            if (scene.Eggs != null)
                foreach (Mark mark in scene.Eggs)
                {
                    var bounds = new RectangleF(offsetX + mark.X * square + square * 0.16f,
                        offsetY + mark.Y * square + square * 0.16f, square * 0.68f, square * 0.68f);
                    using (var brush = new SolidBrush(Color.FromArgb(235, 236, 226, 190)))
                        graphics.FillEllipse(brush, bounds);
                    using (var pen = new Pen(Color.FromArgb(220, Clamp(mark.Red), Clamp(mark.Green), Clamp(mark.Blue)), 2))
                        graphics.DrawEllipse(pen, bounds);
                }

            if (scene.Bodies != null)
                foreach (Body body in scene.Bodies)
                {
                    if (body.Points == null || body.Points.Count == 0) continue;
                    Color skin = Color.FromArgb(255, Clamp(body.Red), Clamp(body.Green), Clamp(body.Blue));
                    Color head = body.TailFraction.HasValue ? skin : Lighten(skin, 0.25f);
                    for (int index = 0; index < body.Points.Count; index++)
                    {
                        Mark point = body.Points[index];
                        var bounds = new RectangleF(offsetX + point.X * square + 0.5f,
                            offsetY + point.Y * square + 0.5f, square - 1, square - 1);
                        using (var brush = new SolidBrush(Color.FromArgb((int)Math.Round(255 * body.Opacity(index)),
                            index == 0 ? head : skin)))
                            graphics.FillRectangle(brush, bounds);
                    }
                    if (body.Resident)
                    {
                        Mark headPoint = body.Points[0];
                        using (var pen = new Pen(Color.FromArgb((int)Math.Round(235 * body.Opacity(0)), 250, 236, 160), 2))
                            graphics.DrawRectangle(pen, offsetX + headPoint.X * square, offsetY + headPoint.Y * square,
                                square - 1, square - 1);
                    }
                    DrawEyes(graphics, body, offsetX, offsetY, square);
                }

            if (scene.FallFlash != null)
                foreach (Cell landing in scene.FallFlash.Landings)
                    graphics.FillRectangle(Brushes.White, offsetX + landing.X * square, offsetY + landing.Y * square, square, square);
            return outlines;
        }

        private static int DrawVisionOverlay(Graphics graphics, Record start, Record scene, int offsetX, int offsetY, int square)
        {
            if (scene.Bodies == null || scene.Bodies.Count == 0) return 0;
            GraphicsState saved = graphics.Save();
            int outlines = 0;
            try
            {
                if (start.Width > 0 && start.Height > 0)
                    graphics.SetClip(new Rectangle(offsetX, offsetY, start.Width * square, start.Height * square));
                foreach (Body body in scene.Bodies)
                {
                    int r = Clamp(body.Red), g = Clamp(body.Green), b = Clamp(body.Blue);
                    foreach (RectangleF bounds in start.VisionCircles(body, square, new PointF(offsetX, offsetY)))
                    {
                        if (start.BrowserBerryRules == null)
                            using (var fill = new SolidBrush(Color.FromArgb(24, r, g, b)))
                                graphics.FillEllipse(fill, bounds);
                        using (var ring = new Pen(Color.FromArgb(78, r, g, b), 1.25f))
                            graphics.DrawEllipse(ring, bounds);
                        outlines++;
                    }
                }
            }
            finally
            {
                graphics.Restore(saved);
            }
            return outlines;
        }

        private static void DrawEyes(Graphics graphics, Body body, int offsetX, int offsetY, int square)
        {
            if (body.Points == null || body.Points.Count == 0) return;
            Mark head = body.Points[0];
            float x = offsetX + head.X * square;
            float y = offsetY + head.Y * square;
            float size = Math.Max(2, square * 0.16f);
            float near = square * 0.28f;
            float far = square * 0.62f;
            PointF first, second;
            switch (body.Heading)
            {
                case 0: first = new PointF(x + far, y + near); second = new PointF(x + far, y + far); break;
                case 1: first = new PointF(x + near, y + far); second = new PointF(x + far, y + far); break;
                case 2: first = new PointF(x + near, y + near); second = new PointF(x + near, y + far); break;
                default: first = new PointF(x + near, y + near); second = new PointF(x + far, y + near); break;
            }
            using (var brush = new SolidBrush(Color.FromArgb(240, 20, 24, 22)))
            {
                graphics.FillEllipse(brush, first.X - size / 2, first.Y - size / 2, size, size);
                graphics.FillEllipse(brush, second.X - size / 2, second.Y - size / 2, size, size);
            }
        }

        internal static void PaintNumericHud(Bitmap frame, Record start, Record scene, int opacity)
        {
            int x = Math.Max(0, start.Display == null ? 14 : start.Display.X + 14);
            int y = Math.Max(0, start.Display == null ? 12 : start.Display.Y + 12);
            if (x >= frame.Width || y >= frame.Height) return;
            float size = Math.Max(14, start.Square * 0.82f);
            string[] lines = {
                scene.Moves.ToString("N0", CultureInfo.InvariantCulture) + "    " + scene.Population,
                scene.MovesPerSecond.ToString("F1", CultureInfo.InvariantCulture) + "    " + scene.Tick.ToString("N0", CultureInfo.InvariantCulture),
                FormatTime(scene.VisibleSeconds) + (start.RunSeconds > 0 ? " / " + FormatTime(start.RunSeconds) : "")
            };
            using(var font = new Font("Consolas",size,FontStyle.Bold,GraphicsUnit.Pixel))
            {
                int w=1, h=(int)Math.Ceiling(size*1.5f)*lines.Length+12;
                using(var g=Graphics.FromImage(frame))
                    foreach(string line in lines) w=Math.Max(w,(int)Math.Ceiling(g.MeasureString(line,font).Width)+16);
                w=Math.Min(w,frame.Width-x);h=Math.Min(h,frame.Height-y);
                if(w<=0||h<=0)return;
                using(var mask=new Bitmap(w,h,PixelFormat.Format32bppArgb))
                {
                    using(var g=Graphics.FromImage(mask))
                    {
                        g.Clear(Color.Black);
                        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        for(int i=0;i<lines.Length;i++)g.DrawString(lines[i],font,Brushes.White,8,6+i*(int)Math.Ceiling(size*1.5f));
                    }
                    var dest=frame.LockBits(new Rectangle(x,y,w,h),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
                    try {
                        var m=mask.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                        try {
                            unsafe {
                                int a=Math.Max(0,Math.Min(100,opacity));
                                for(int row=0;row<h;row++){
                                    byte* d=(byte*)dest.Scan0+row*dest.Stride;
                                    byte* p=(byte*)m.Scan0+row*m.Stride;
                                    for(int col=0;col<w;col++,d+=4,p+=4){
                                        int k=p[0];
                                        for(int c=0;c<3;c++){
                                            int v=(d[c]*(100-a)+(c==2?8:12)*a+50)/100;
                                            d[c]=(byte)((v*(255-k)+(255-v)*k+127)/255);
                                        }
                                    }
                                }
                            }
                        } finally { mask.UnlockBits(m); }
                    } finally { frame.UnlockBits(dest); }
                }
            }
        }

        private static string FormatTime(double seconds)
        {
            var span = TimeSpan.FromSeconds(Math.Max(0, seconds));
            if (span.TotalHours >= 24)
                return ((int)span.TotalDays) + "d " + span.Hours.ToString("00", CultureInfo.InvariantCulture) + ":" +
                    span.Minutes.ToString("00", CultureInfo.InvariantCulture) + ":" +
                    span.Seconds.ToString("00", CultureInfo.InvariantCulture);
            return span.Hours.ToString("00", CultureInfo.InvariantCulture) + ":" +
                span.Minutes.ToString("00", CultureInfo.InvariantCulture) + ":" +
                span.Seconds.ToString("00", CultureInfo.InvariantCulture);
        }

        private static int Clamp(int value)
        {
            return value < 0 ? 0 : value > 255 ? 255 : value;
        }

        private static Color Lighten(Color color, float amount)
        {
            return Color.FromArgb(color.A,
                color.R + (int)((255 - color.R) * amount),
                color.G + (int)((255 - color.G) * amount),
                color.B + (int)((255 - color.B) * amount));
        }

        private static readonly string[] ReservedRunFiles = new[]
        {
            "show.log.jsonl", "world.json", "world.previous.json", "world.lock",
            "progress.json", "render.json", "series.jsonl", "status.log",
            "run-info.txt", "show.first-frame.png", "replay.ps1", "run.ps1", "status.ps1",
            "background.png", "stop.signal"
        };

        internal static string ValidateOutputPath(string logPath, string outputPath, string backgroundPath)
        {
            if (String.IsNullOrWhiteSpace(outputPath)) throw new ArgumentException("An output path is required.");
            string outputFull;
            try { outputFull = Path.GetFullPath(outputPath); }
            catch (Exception error) { throw new ArgumentException("Invalid output path: " + error.Message, error); }
            if (Directory.Exists(outputFull))
                throw new InvalidDataException("The output path is a directory: " + outputFull);
            string parent = Path.GetDirectoryName(outputFull);
            if (String.IsNullOrEmpty(parent) || !Directory.Exists(parent))
                throw new InvalidDataException("The output directory does not exist: " + parent);
            if (outputFull.EndsWith(".render.json", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The output path cannot be a render metadata file: " + outputFull);

            string outputKey = PathKey(outputFull);
            if (!String.IsNullOrWhiteSpace(logPath))
            {
                string logFull = Path.GetFullPath(logPath);
                if (outputKey == PathKey(logFull))
                    throw new InvalidDataException("The output path cannot be the recording log: " + outputFull);
                string folder = Path.GetDirectoryName(logFull);
                foreach (string reserved in ReservedRunFiles)
                {
                    if (outputKey == PathKey(Path.Combine(folder, reserved)))
                        throw new InvalidDataException("The output path is reserved by the run recording: " + outputFull);
                    if (PathKey(outputFull + ".render.json") == PathKey(Path.Combine(folder, reserved)))
                        throw new InvalidDataException("The render metadata path is reserved by the run recording: " + outputFull);
                }
            }
            if (!String.IsNullOrWhiteSpace(backgroundPath))
            {
                string backgroundFull = Path.GetFullPath(backgroundPath);
                if (outputKey == PathKey(backgroundFull))
                    throw new InvalidDataException("The output path cannot be the replay background: " + outputFull);
                if (PathKey(outputFull + ".render.json") == PathKey(backgroundFull))
                    throw new InvalidDataException("The render metadata path cannot be the replay background: " + backgroundFull);
            }
            return outputFull;
        }

        // Lexical canonicalization catches relative, case and trailing-dot aliases.
        private static string PathKey(string path)
        {
            string full = Path.GetFullPath(path);
            string root = Path.GetPathRoot(full) ?? "";
            string[] parts = full.Substring(root.Length).Split(
                new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                StringSplitOptions.RemoveEmptyEntries);
            for (int index = 0; index < parts.Length; index++)
                parts[index] = parts[index].TrimEnd('.', ' ');
            return (root + String.Join(Path.DirectorySeparatorChar.ToString(), parts)).ToUpperInvariant();
        }

        internal static void CheckLargeExportPolicy(long frameCount, bool allowLargeExport)
        {
            if (frameCount < 0) throw new InvalidDataException("Export frame count is invalid.");
            if (frameCount > RenderLimits.LargeExportFrameLimit && !allowLargeExport)
                throw new InvalidDataException("This export has " + frameCount.ToString(CultureInfo.InvariantCulture) +
                    " frames, above the " + RenderLimits.LargeExportFrameLimit.ToString(CultureInfo.InvariantCulture) +
                    "-frame safety limit. Re-run with --allow-large-export after confirming the time and disk space.");
        }

        internal static void WriteRenderMetadata(string path, ReplayRenderMetadata metadata)
        {
            var serializer = new DataContractJsonSerializer(typeof(ReplayRenderMetadata));
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                serializer.WriteObject(stream, metadata);
        }

        internal static ReplayRenderMetadata TryReadRenderMetadata(string path)
        {
            try
            {
                if (String.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                var serializer = new DataContractJsonSerializer(typeof(ReplayRenderMetadata));
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    return serializer.ReadObject(stream) as ReplayRenderMetadata;
            }
            catch (Exception) { return null; }
        }

        private static void UpdatePublicationTimings(string sidecar, double publishSeconds, double totalSeconds)
        {
            ReplayRenderMetadata metadata = TryReadRenderMetadata(sidecar);
            if (metadata == null) throw new InvalidDataException("Render metadata could not be read for timing update.");
            metadata.PublishSeconds = publishSeconds;
            metadata.TotalSeconds = totalSeconds;
            string temporary = sidecar + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                WriteRenderMetadata(temporary, metadata);
                if (File.Exists(sidecar)) File.Replace(temporary, sidecar, null);
                else File.Move(temporary, sidecar);
            }
            finally { TryDelete(temporary); }
        }

        internal static void PublishSingleFile(string temporary, string output)
        {
            if (File.Exists(output)) File.Replace(temporary, output, null);
            else File.Move(temporary, output);
        }

        // Publish the MP4 and its metadata as one recoverable pair. If metadata
        // publication fails, the previous MP4 is restored and the previous
        // metadata is left untouched.
        internal static void PublishRenderPair(string temporaryMp4, string temporarySidecar, string output, string sidecar)
        {
            string backupMp4 = null, backupSidecar = null;
            bool mp4Published = false, sidecarPublished = false;
            string suffix = Guid.NewGuid().ToString("N");
            try
            {
                if (File.Exists(output))
                {
                    backupMp4 = output + "." + suffix + ".bak";
                    File.Replace(temporaryMp4, output, backupMp4);
                }
                else
                {
                    File.Move(temporaryMp4, output);
                }
                mp4Published = true;

                if (File.Exists(sidecar))
                {
                    backupSidecar = sidecar + "." + suffix + ".bak";
                    File.Replace(temporarySidecar, sidecar, backupSidecar);
                }
                else
                {
                    File.Move(temporarySidecar, sidecar);
                }
                sidecarPublished = true;

                if (backupMp4 != null) { TryDelete(backupMp4); backupMp4 = null; }
                if (backupSidecar != null) { TryDelete(backupSidecar); backupSidecar = null; }
            }
            catch (Exception publishError)
            {
                Exception rollbackError = null;
                try
                {
                    if (sidecarPublished)
                    {
                        if (backupSidecar != null && File.Exists(backupSidecar))
                            File.Replace(backupSidecar, sidecar, null);
                        else if (File.Exists(sidecar))
                            File.Delete(sidecar);
                        backupSidecar = null;
                    }
                    else if (backupSidecar != null && File.Exists(backupSidecar))
                    {
                        TryDelete(backupSidecar);
                        backupSidecar = null;
                    }
                    if (mp4Published)
                    {
                        if (backupMp4 != null && File.Exists(backupMp4))
                            File.Replace(backupMp4, output, null);
                        else if (File.Exists(output))
                            File.Delete(output);
                        backupMp4 = null;
                    }
                    else if (backupMp4 != null && File.Exists(backupMp4))
                    {
                        TryDelete(backupMp4);
                        backupMp4 = null;
                    }
                }
                catch (Exception error) { rollbackError = error; }
                if (rollbackError != null)
                    throw new IOException("Could not publish the render pair and could not restore the previous pair. Backups: " +
                        (backupMp4 ?? "none") + ", " + (backupSidecar ?? "none"),
                        new AggregateException(publishError, rollbackError));
                throw;
            }
        }

        private static void TryDelete(string path)
        {
            if (String.IsNullOrEmpty(path)) return;
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal static string FindFfmpeg()
        {
            string path = Environment.GetEnvironmentVariable("PATH");
            if (path != null)
                foreach (string folder in path.Split(Path.PathSeparator))
                {
                    try
                    {
                        string candidate = Path.Combine(folder, "ffmpeg.exe");
                        if (File.Exists(candidate)) return candidate;
                    }
                    catch (ArgumentException) { }
                }
            return null;
        }
    }
}
