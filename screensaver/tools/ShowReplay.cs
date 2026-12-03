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
        [DataMember(Name = "red")] public int Red;
        [DataMember(Name = "green")] public int Green;
        [DataMember(Name = "blue")] public int Blue;
        [DataMember(Name = "points")] public List<Mark> Points;

        internal double Opacity(int index)
        {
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

    internal static class Program
    {
        private static int Main(string[] args)
        {
            return Run(args);
        }

        internal static int Run(string[] args)
        {
            string log = null, output = null, frames = null, backgroundOverride = null;
            string encoder = "auto";
            double hold = 1.0, fps = 12.5, speed = 1.0;
            bool keepFrames = false, visionOverlay = false, gameTime = false;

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
                        case "--hold": hold = Double.Parse(Next(args, ref index), CultureInfo.InvariantCulture); break;
                        case "--fps": fps = Double.Parse(Next(args, ref index), CultureInfo.InvariantCulture); break;
                        case "--speed": speed = Double.Parse(Next(args, ref index), CultureInfo.InvariantCulture); break;
                        case "--game-time": gameTime = true; break;
                        case "--encoder": encoder = Next(args, ref index).ToLowerInvariant(); break;
                        case "--vision": visionOverlay = true; break;
                        case "--keep-frames": keepFrames = true; break;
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
            if (hold <= 0) hold = 1;
            if (fps <= 0) fps = 12.5;
            if (speed <= 0) speed = 1.0;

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
            if (start.UntilExtinction && !keepFrames)
                return EncodeExtinctionReplay(snapshots, start, backgroundPath, output, fps, speed, encoder, visionOverlay);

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
                for (int index = 0; index < scenes.Count; index++)
                {
                    string path = FramePath(frames, index);
                    using (Bitmap frame = new Bitmap(background.Width, background.Height, PixelFormat.Format32bppArgb))
                    using (Graphics graphics = Graphics.FromImage(frame))
                    {
                        outlines += PaintFrame(graphics, background, start, scenes[index], visionOverlay);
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
                int encodeExit = RunFfmpegEncode(ffmpeg, list, fps, frameLimit, selectedCodec, output);
                if (encodeExit != 0 && selectedCodec != "libx264")
                {
                    Console.WriteLine("GPU encoder " + selectedCodec + " failed (exit " + encodeExit + "); falling back to libx264.");
                    encodeExit = RunFfmpegEncode(ffmpeg, list, fps, frameLimit, "libx264", output);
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
            return 0;
        }

        private static int EncodeExtinctionReplay(IEnumerable<Record> scenes, Record start, string backgroundPath,
            string output, double fps, double speed, string encoder, bool visionOverlay)
        {
            string ffmpeg = FindFfmpeg();
            if (ffmpeg == null)
            {
                Console.Error.WriteLine("ffmpeg is required to stream the extinction replay.");
                return 1;
            }

            string temporary = output + "." + Guid.NewGuid().ToString("N") + ".mp4";
            try
            {
                using (Bitmap background = LoadBackground(backgroundPath, start))
                {
                    string codec = SelectCodec(ffmpeg, encoder);
                    Console.WriteLine("Streaming " + start.Cast + "-snake replay with " + codec);
                    int exit = StreamEncode(ffmpeg, scenes, start, background, temporary, fps, speed, codec, visionOverlay);
                    if (exit != 0 && codec != "libx264")
                    {
                        Console.WriteLine("GPU encoder exited with " + exit + ". Retrying with libx264.");
                        exit = StreamEncode(ffmpeg, scenes, start, background, temporary, fps, speed, "libx264", visionOverlay);
                    }
                    if (exit != 0) return exit;
                }
                if (File.Exists(output)) File.Replace(temporary, output, null);
                else File.Move(temporary, output);
                Console.WriteLine("wrote " + output);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.Message);
                return 1;
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static int StreamEncode(string ffmpeg, IEnumerable<Record> scenes, Record start, Bitmap background,
            string output, double fps, double speed, string codec, bool visionOverlay)
        {
            string dimensions = background.Width + "x" + background.Height;
            string filter = dimensions == "1920x1080" ? "" :
                " -vf \"scale=1920:1080:force_original_aspect_ratio=decrease,pad=1920:1080:(ow-iw)/2:(oh-ih)/2,setsar=1\"";
            string arguments = "-hide_banner -loglevel error -y -f rawvideo -pixel_format bgra -video_size " + dimensions +
                " -framerate " + fps.ToString("0.###", CultureInfo.InvariantCulture) + " -i pipe:0" + filter +
                " -pix_fmt yuv420p " + String.Join(" ", BuildEncoderArgs(codec)) + " -movflags +faststart \"" + output + "\"";
            var info = new ProcessStartInfo(ffmpeg, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true
            };
            using (Process process = Process.Start(info))
            {
                IOException pipeError = null;
                try
                {
                    using (Stream input = process.StandardInput.BaseStream)
                    using (var frame = new Bitmap(background.Width, background.Height, PixelFormat.Format32bppArgb))
                    {
                        var pixels = new byte[checked(frame.Width * frame.Height * 4)];
                        Record painted = null;
                        long framesWritten = 0;
                        long outlines = 0;
                        StreamTimeline(scenes, fps, speed, (scene, copies) =>
                        {
                            if (painted != scene)
                            {
                                using (Graphics graphics = Graphics.FromImage(frame))
                                    outlines += PaintFrame(graphics, background, start, scene, visionOverlay);
                                CopyPixels(frame, pixels);
                                painted = scene;
                            }
                            for (long copy = 0; copy < copies; copy++) input.Write(pixels, 0, pixels.Length);
                            framesWritten += copies;
                            if (framesWritten % 250 < copies || scene.Complete)
                                Console.WriteLine("streamed " + framesWritten + " frames through tick " + scene.Tick);
                        }, start.InitialTick);
                        Console.WriteLine("Drawn vision outlines: " + outlines);
                    }
                }
                catch (IOException error) { pipeError = error; }
                finally { process.WaitForExit(); }
                if (pipeError != null && process.ExitCode == 0) throw pipeError;
                return process.ExitCode;
            }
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

        private static string QueryEncoders(string ffmpeg)
        {
            try
            {
                var info = new ProcessStartInfo(ffmpeg, "-hide_banner -encoders")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (Process proc = Process.Start(info))
                {
                    string text = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(3000);
                    return text ?? "";
                }
            }
            catch (Exception) { return ""; }
        }

        private static bool ProbeEncoder(string ffmpeg, string codec)
        {
            try
            {
                var info = new ProcessStartInfo(ffmpeg,
                    "-hide_banner -y -f lavfi -i color=c=black:s=128x128:d=0.08 -frames:v 1 -pix_fmt yuv420p -c:v " +
                    codec + " -f null -")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (Process proc = Process.Start(info))
                {
                    proc.StandardError.ReadToEnd();
                    if (!proc.WaitForExit(5000))
                    {
                        try { proc.Kill(); } catch (Exception) { }
                        return false;
                    }
                    return proc.ExitCode == 0;
                }
            }
            catch (Exception) { return false; }
        }

        private static int RunFfmpegEncode(string ffmpeg, string list, double fps, long frameLimit, string codec, string output)
        {
            string encoderArgs = String.Join(" ", BuildEncoderArgs(codec));
            string limitArgs = frameLimit > 0 ? " -frames:v " + frameLimit.ToString(CultureInfo.InvariantCulture) : "";
            string arguments = "-y -f concat -safe 0 -i \"" + list + "\" -vf \"" + FormatFilter(fps) +
                "\" " + encoderArgs + limitArgs + " -movflags +faststart \"" + output + "\"";
            var info = new ProcessStartInfo(ffmpeg, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using (Process process = Process.Start(info))
            {
                process.WaitForExit();
                return process.ExitCode;
            }
        }

        private static string Next(string[] args, ref int index)
        {
            if (index + 1 >= args.Length) throw new ArgumentException("Missing value after " + args[index]);
            return args[++index];
        }

        private static IEnumerable<Record> ReadLog(string path)
        {
            var serializer = new DataContractJsonSerializer(typeof(Record));
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(file, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (String.IsNullOrWhiteSpace(line)) continue;
                    Record record;
                    try
                    {
                        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(line)))
                            record = (Record)serializer.ReadObject(stream);
                    }
                    catch (SerializationException)
                    {
                        // A live writer can leave the final line incomplete; keep what is complete.
                        continue;
                    }
                    if (record != null) yield return record;
                }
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
                    Color head = Lighten(skin, 0.25f);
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

            DrawHud(graphics, start, scene, square);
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

        private static void DrawHud(Graphics graphics, Record start, Record scene, int square)
        {
            int x = start.Display == null ? 24 : start.Display.X + 24;
            int y = start.Display == null ? 20 : start.Display.Y + 20;
            float size = Math.Max(14, square * 0.82f);
            using (var panel = new SolidBrush(Color.FromArgb(170, 8, 12, 12)))
                graphics.FillRectangle(panel, x - 10, y - 8, 640, 124);
            using (var titleFont = new Font("Consolas", size + 2, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var font = new Font("Consolas", size, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var muted = new SolidBrush(Color.FromArgb(190, 220, 226, 210)))
            using (var bright = new SolidBrush(Color.FromArgb(245, 238, 244, 232)))
            using (var accent = new SolidBrush(Color.FromArgb(255, 150, 224, 168)))
            {
                int cast = start.Cast > 0 ? start.Cast : 55;
                string outcome = scene.Complete ? (start.UntilExtinction ? " EXTINCT" : " COMPLETE") : "";
                graphics.DrawString(cast + "-SNAKE SHOW" + outcome,
                    titleFont, accent, x, y);
                graphics.DrawString("MOVES " + scene.Moves.ToString("N0", CultureInfo.InvariantCulture) +
                    "    SNAKES " + scene.Population, font, bright, x, y + 28);
                graphics.DrawString(scene.MovesPerSecond.ToString("F1", CultureInfo.InvariantCulture) +
                    " MOVES/S    TICK " + scene.Tick.ToString("N0", CultureInfo.InvariantCulture),
                    font, bright, x, y + 54);
                string time = "TIME " + FormatTime(scene.VisibleSeconds);
                if (start.RunSeconds > 0) time += " / " + FormatTime(start.RunSeconds);
                graphics.DrawString(time, font, muted, x, y + 80);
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
