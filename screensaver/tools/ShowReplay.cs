using System;
using System.Collections.Concurrent;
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
using System.Threading;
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
        [DataMember(Name = "hudSeconds", EmitDefaultValue = false)] public double HudSeconds;
        [DataMember(Name = "queueWaitSeconds", EmitDefaultValue = false)] public double QueueWaitSeconds;
        [DataMember(Name = "overlappedSeconds", EmitDefaultValue = false)] public double OverlappedSeconds;
        [DataMember(Name = "encodeMuxFinalizeSeconds", EmitDefaultValue = false)] public double EncodeMuxFinalizeSeconds;
        [DataMember(Name = "renderCpuSeconds", EmitDefaultValue = false)] public double RenderCpuSeconds;
        [DataMember(Name = "encoderCpuSeconds", EmitDefaultValue = false)] public double EncoderCpuSeconds;
        [DataMember(Name = "renderCpuUtilizationPercent", EmitDefaultValue = false)] public double RenderCpuUtilizationPercent;
        [DataMember(Name = "encoderCpuCores", EmitDefaultValue = false)] public double EncoderCpuCores;
        [DataMember(Name = "encoderCpuSource", EmitDefaultValue = false)] public string EncoderCpuSource;
        [DataMember(Name = "encoderProcesses", EmitDefaultValue = false)] public int EncoderProcesses;
        [DataMember(Name = "throughputFps", EmitDefaultValue = false)] public double ThroughputFps;
        [DataMember(Name = "outputDurationSeconds", EmitDefaultValue = false)] public double OutputDurationSeconds;
        [DataMember(Name = "realtimeFactor", EmitDefaultValue = false)] public double RealtimeFactor;
        [DataMember(Name = "pipelineDepth", EmitDefaultValue = false)] public int PipelineDepth;
        [DataMember(Name = "encoderProbeSeconds", EmitDefaultValue = false)] public double EncoderProbeSeconds;
        [DataMember(Name = "ffmpegVersion", EmitDefaultValue = false)] public string FfmpegVersion;
        [DataMember(Name = "encoderProbe", EmitDefaultValue = false)] public string EncoderProbe;
        [DataMember(Name = "colorConversion", EmitDefaultValue = false)] public string ColorConversion;
        [DataMember(Name = "renderedUtc")] public string RenderedUtc = "";
    }

    // A single bounded encoder probe. Stderr is retained only for the explicit
    // diagnostics report; render metadata keeps a compact summary.
    [DataContract]
    internal sealed class EncoderProbeResult
    {
        [DataMember(Name = "codec")] public string Codec = "";
        [DataMember(Name = "advertised")] public bool Advertised;
        [DataMember(Name = "status")] public string Status = "";
        [DataMember(Name = "exitCode", EmitDefaultValue = false)] public int ExitCode;
        [DataMember(Name = "seconds", EmitDefaultValue = false)] public double Seconds;
        [DataMember(Name = "stderr", EmitDefaultValue = false)] public string Stderr;
        [DataMember(Name = "reason", EmitDefaultValue = false)] public string Reason;
    }

    [DataContract]
    internal sealed class EncoderDiagnosticsReport
    {
        [DataMember(Name = "schema")] public int Schema = 1;
        [DataMember(Name = "generatedUtc")] public string GeneratedUtc = "";
        [DataMember(Name = "ffmpeg")] public string Ffmpeg = "";
        [DataMember(Name = "ffmpegVersion", EmitDefaultValue = false)] public string FfmpegVersion;
        [DataMember(Name = "encoders", EmitDefaultValue = false)] public string[] Encoders;
        [DataMember(Name = "hwaccels", EmitDefaultValue = false)] public string[] Hwaccels;
        [DataMember(Name = "probe")] public string Probe = "none";
        [DataMember(Name = "probes", EmitDefaultValue = false)] public List<EncoderProbeResult> Probes;
        [DataMember(Name = "selected", EmitDefaultValue = false)] public string Selected;
        [DataMember(Name = "fallbackReason", EmitDefaultValue = false)] public string FallbackReason;
        [DataMember(Name = "deviceSelection")] public string DeviceSelection = "ffmpeg-default";
    }

    internal sealed class EncoderSelection
    {
        internal string Codec = "libx264";
        internal bool Fallback;
        internal string FallbackReason;
        internal string FfmpegVersion;
        internal string ProbeSummary;
        internal List<EncoderProbeResult> Probes = new List<EncoderProbeResult>();
    }

    internal sealed class FrameBlock
    {
        internal readonly byte[] Pixels;
        internal readonly long Copies;
        internal FrameBlock(byte[] pixels, long copies) { Pixels = pixels; Copies = copies; }
    }

    internal sealed class PipelineState
    {
        internal volatile Exception WriterError;
        internal long FramesWritten;
        internal long PipeTicks;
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

    // An exclusive, cross-process claim on one destination. The lock file is
    // created exclusively and held (open with no sharing) until the export
    // finishes, so two exports cannot interleave their publication renames.
    internal sealed class RenderDestinationLock : IDisposable
    {
        private readonly string path;
        private FileStream stream;

        private RenderDestinationLock(string path, FileStream stream)
        {
            this.path = path;
            this.stream = stream;
        }

        internal static RenderDestinationLock Acquire(string output)
        {
            string path = output + ".render.lock";
            for (int attempt = 0; attempt < 2; attempt++)
            {
                FileStream stream;
                try
                {
                    stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                }
                catch (IOException)
                {
                    // The lock may be left behind by a killed export. It is only
                    // stale when its owner is gone.
                    if (attempt == 0 && TryReleaseStaleLock(path)) continue;
                    throw new InvalidDataException("Another export is already writing to " + output + ".");
                }
                catch (UnauthorizedAccessException)
                {
                    throw new InvalidDataException("Another export is already writing to " + output + ".");
                }
                try
                {
                    byte[] owner = Encoding.UTF8.GetBytes(
                        Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture));
                    stream.Write(owner, 0, owner.Length);
                    stream.Flush();
                }
                catch (Exception) { }
                return new RenderDestinationLock(path, stream);
            }
            throw new InvalidDataException("Another export is already writing to " + output + ".");
        }

        // A lock whose recorded owner is no longer running cannot block a
        // later export. A lock that is still open belongs to a live export.
        private static bool TryReleaseStaleLock(string path)
        {
            try
            {
                string owner;
                using (var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var text = new StreamReader(reader, Encoding.UTF8))
                    owner = text.ReadToEnd();
                int pid;
                if (!Int32.TryParse(owner.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out pid))
                    return false;
                if (IsProcessRunning(pid)) return false;
                File.Delete(path);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static bool IsProcessRunning(int pid)
        {
            try
            {
                using (Process process = Process.GetProcessById(pid)) return !process.HasExited;
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        public void Dispose()
        {
            if (stream != null)
            {
                try { stream.Dispose(); } catch (Exception) { }
                stream = null;
            }
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    // A durable marker for a publication that was interrupted between its two
    // renames. The next export to the same destination reconciles it.
    [DataContract]
    internal sealed class RenderPublishJournal
    {
        [DataMember(Name = "output")] public string Output;
        [DataMember(Name = "sidecar")] public string Sidecar;
        [DataMember(Name = "stagedMp4")] public string StagedMp4;
        [DataMember(Name = "stagedSidecar")] public string StagedSidecar;
        [DataMember(Name = "backupMp4")] public string BackupMp4;
        [DataMember(Name = "backupSidecar")] public string BackupSidecar;
        [DataMember(Name = "mp4Pending")] public bool Mp4Pending;
        [DataMember(Name = "sidecarPending")] public bool SidecarPending;
        [DataMember(Name = "mp4Published")] public bool Mp4Published;
        [DataMember(Name = "sidecarPublished")] public bool SidecarPublished;
        [DataMember(Name = "completed")] public bool Completed;
    }

    internal sealed class StreamResult
    {
        internal int ExitCode;
        internal long FramesWritten;
        internal double ElapsedSeconds;
        internal double PaintSeconds;
        internal double HudSeconds;
        internal double ReadbackSeconds;
        internal double PipeSeconds;
        internal double QueueWaitSeconds;
        internal double OverlappedSeconds;
        internal double EncodeMuxFinalizeSeconds;
        internal double RenderCpuSeconds;
        internal double EncoderCpuSeconds;
        internal string EncoderCpuSource;
        internal int EncoderProcesses;
        internal int PipelineDepth;
    }

    // Windows job accounting measures the whole encoder process tree. A
    // configured ffmpeg path may be a launcher (for example a Chocolatey
    // shim) that runs the real encoder as a child, so the started process
    // alone would under-report encoder CPU. The job also carries the
    // kill-on-close limit, so terminating it reaps the real encoder instead
    // of only the launcher.
    internal sealed class EncoderJob : IDisposable
    {
        private const int JobObjectBasicAccountingInformationClass = 1;
        private const int JobObjectExtendedLimitInformationClass = 9;
        private const uint JobObjectLimitKillOnJobClose = 0x2000;
        private IntPtr handle;

        private EncoderJob(IntPtr handle) { this.handle = handle; }

        internal static EncoderJob TryCreate()
        {
            IntPtr job = CreateJobObject(IntPtr.Zero, null);
            if (job == IntPtr.Zero) return null;
            var limits = new JobObjectExtendedLimitInformation();
            limits.BasicLimitInformation.LimitFlags = JobObjectLimitKillOnJobClose;
            int length = Marshal.SizeOf(typeof(JobObjectExtendedLimitInformation));
            IntPtr buffer = Marshal.AllocHGlobal(length);
            try
            {
                Marshal.StructureToPtr(limits, buffer, false);
                if (!SetInformationJobObject(job, JobObjectExtendedLimitInformationClass, buffer, (uint)length))
                {
                    CloseHandle(job);
                    return null;
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
            return new EncoderJob(job);
        }

        internal bool TryAssign(Process process)
        {
            if (process == null || handle == IntPtr.Zero) return false;
            try { return AssignProcessToJobObject(handle, process.Handle); }
            catch (Exception) { return false; }
        }

        // Terminate every process in the encoder tree, including a real encoder
        // started by a launcher shim.
        internal bool TryTerminate()
        {
            if (handle == IntPtr.Zero) return false;
            try { return TerminateJobObject(handle, 1); }
            catch (Exception) { return false; }
        }

        internal bool TryGetCpuSeconds(out double seconds, out int totalProcesses)
        {
            seconds = 0;
            totalProcesses = 0;
            if (handle == IntPtr.Zero) return false;
            var information = new JobObjectBasicAccountingInformation();
            int length = Marshal.SizeOf(typeof(JobObjectBasicAccountingInformation));
            if (!QueryInformationJobObject(handle, JobObjectBasicAccountingInformationClass,
                    ref information, (uint)length, IntPtr.Zero)) return false;
            seconds = (information.TotalUserTime + information.TotalKernelTime) / 10000000.0;
            totalProcesses = (int)information.TotalProcesses;
            return true;
        }

        public void Dispose()
        {
            IntPtr current = handle;
            handle = IntPtr.Zero;
            if (current != IntPtr.Zero) CloseHandle(current);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JobObjectBasicAccountingInformation
        {
            public long TotalUserTime;
            public long TotalKernelTime;
            public long ThisPeriodTotalUserTime;
            public long ThisPeriodTotalKernelTime;
            public uint TotalPageFaultCount;
            public uint TotalProcesses;
            public uint ActiveProcesses;
            public uint TotalTerminatedProcesses;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JobObjectBasicLimitInformation
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IoCounters
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JobObjectExtendedLimitInformation
        {
            public JobObjectBasicLimitInformation BasicLimitInformation;
            public IoCounters IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObject(IntPtr jobAttributes, string name);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(IntPtr job, int informationClass, IntPtr information, uint length);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool TerminateJobObject(IntPtr job, uint exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool QueryInformationJobObject(IntPtr job, int informationClass,
            ref JobObjectBasicAccountingInformation information, uint length, IntPtr returnLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);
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
            string encoder = "auto", ffmpegPath = null, reportPath = null, probe = "none";
            double hold = 1.0, fps = 30.0, speed = 1.0;
            FrameRatio ratio = FrameRatio.Parse("1");
            bool ratioSet = false, legacy = false, fpsSet = false, legacyHints = false;
            bool keepFrames = false, visionOverlay = false, gameTime = false, allowLargeExport = false;
            bool encoderDiagnostics = false;
            int statsOpacity = 0, pipelineDepth = 2;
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
                        case "--ffmpeg": ffmpegPath = Next(args, ref index); break;
                        case "--vision": visionOverlay = true; break;
                        case "--stats-background-opacity": statsOpacity = Int32.Parse(Next(args, ref index), CultureInfo.InvariantCulture); if(statsOpacity<0 || statsOpacity>100) throw new ArgumentOutOfRangeException("stats-background-opacity"); break;
                        case "--keep-frames": keepFrames = true; break;
                        case "--cancel-file": cancelFile = Next(args, ref index); break;
                        case "--allow-large-export": allowLargeExport = true; break;
                        case "--pipeline-depth": pipelineDepth = Int32.Parse(Next(args, ref index), CultureInfo.InvariantCulture); if(pipelineDepth<1 || pipelineDepth>8) throw new ArgumentOutOfRangeException("pipeline-depth"); break;
                        case "--encoder-diagnostics": encoderDiagnostics = true; break;
                        case "--probe": probe = Next(args, ref index).ToLowerInvariant(); break;
                        case "--report": reportPath = Next(args, ref index); break;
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

            if (encoderDiagnostics)
            {
                if (probe != "none" && probe != "nvenc" && probe != "amf" && probe != "qsv" && probe != "all")
                {
                    Console.Error.WriteLine("--probe must be none, nvenc, amf, qsv or all.");
                    return 2;
                }
                return RunEncoderDiagnostics(ffmpegPath, probe, reportPath);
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
                return EncodeFrameReplay(log,start,backgroundPath,output,fps,ratio,encoder,visionOverlay,statsOpacity,allowLargeExport,cancelFile,ffmpegPath,pipelineDepth);
            if (start.UntilExtinction && !keepFrames)
                return EncodeExtinctionReplay(snapshots, start, backgroundPath, output, fps, speed, encoder, visionOverlay,statsOpacity,cancelFile,ffmpegPath,pipelineDepth);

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
            string legacyTemporary = null, legacyFrames = null;
            bool keepLegacyFrames = false;
            RenderDestinationLock destinationLock = null;
            try
            {
            destinationLock = AcquireDestination(output);
            using (Bitmap background = LoadBackground(backgroundPath, start))
            {
                string frameRoot = frames == null ? folder : Path.GetFullPath(frames);
                frames = Path.Combine(frameRoot, "replay-frames-" + Guid.NewGuid().ToString("N"));
                legacyFrames = frames;
                Directory.CreateDirectory(frames);

                Console.WriteLine("show " + start.Show + " seed " + start.Seed + " cast " + start.Cast +
                    " target " + start.Target + " scenes " + scenes.Count +
                    " fps " + fps.ToString("0.###", CultureInfo.InvariantCulture) +
                    " speed " + speed.ToString("0.###", CultureInfo.InvariantCulture) + "x");
                long outlines = 0;
                var renderClock = Stopwatch.StartNew();
                var cancellation = new ExportCancellation(cancelFile);
                using (var hud = new HudPainter(start))
                {
                    for (int index = 0; index < scenes.Count; index++)
                    {
                        if (index % 25 == 0) cancellation.ThrowIfCancellationRequested();
                        string path = FramePath(frames, index);
                        using (Bitmap frame = new Bitmap(background.Width, background.Height, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics graphics = Graphics.FromImage(frame))
                                outlines += PaintFrame(graphics, background, start, scenes[index], visionOverlay);
                            hud.Paint(frame,start,scenes[index],statsOpacity);
                            frame.Save(path, ImageFormat.Png);
                        }
                        if (index % 100 == 0 || index == scenes.Count - 1)
                            Console.WriteLine("frame " + (index + 1) + "/" + scenes.Count + " t=" +
                                scenes[index].VisibleSeconds.ToString("F1", CultureInfo.InvariantCulture) + "s");
                    }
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

                string ffmpeg = FindFfmpeg(ffmpegPath);
                if (ffmpeg == null)
                {
                    keepLegacyFrames = true;
                    Console.WriteLine("Frames written to " + frames + "; ffmpeg was not found, so no mp4 was encoded.");
                    return 0;
                }

                EncoderSelection selection = SelectEncoder(ffmpeg, encoder);
                string selectedCodec = selection.Codec;
                Console.WriteLine("encoding with " + selectedCodec +
                    (String.IsNullOrEmpty(selection.FallbackReason) ? "" : " (" + selection.FallbackReason + ")"));
                // Encode into a staged file so a canceled or failed run leaves the
                // previously published movie untouched.
                legacyTemporary = output + "." + Guid.NewGuid().ToString("N") + ".mp4";
                var encodeClock = Stopwatch.StartNew();
                int encodeExit = RunFfmpegEncode(ffmpeg, list, fps, frameLimit, selectedCodec, legacyTemporary, cancellation);
                if (encodeExit != 0 && selectedCodec != "libx264")
                {
                    Console.WriteLine("GPU encoder " + selectedCodec + " failed (exit " + encodeExit + "); falling back to libx264.");
                    TryDelete(legacyTemporary);
                    encodeExit = RunFfmpegEncode(ffmpeg, list, fps, frameLimit, "libx264", legacyTemporary, cancellation);
                }
                Console.WriteLine("Encode seconds: " + encodeClock.Elapsed.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture));
                if (encodeExit != 0) return encodeExit;

                PublishSingleFile(legacyTemporary, output);
                legacyTemporary = null;
                Console.WriteLine("wrote " + output);
                if (keepFrames)
                    Console.WriteLine("Frames kept in " + frames);
            }
            }
            catch (OperationCanceledException) { Console.Error.WriteLine("Export canceled."); return 3; }
            catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
            finally
            {
                if (destinationLock != null) destinationLock.Dispose();
                TryDelete(legacyTemporary);
                // Staged frames are removed whether the export succeeded, failed,
                // or was canceled.
                if (!keepFrames && !keepLegacyFrames && !String.IsNullOrEmpty(legacyFrames))
                {
                    try { Directory.Delete(legacyFrames, true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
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
            bool allowLargeExport, string cancelFile, string ffmpegPath, int pipelineDepth)
        {
            string temporary = null, temporarySidecar = null;
            RenderDestinationLock destinationLock = null;
            var totalClock = Stopwatch.StartNew();
            try
            {
                output = ValidateOutputPath(log, output, backgroundPath);
                destinationLock = AcquireDestination(output);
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
                    string ffmpeg = FindFfmpeg(ffmpegPath);
                    if (ffmpeg == null) throw new InvalidOperationException("ffmpeg is required for frame-relative replay.");
                    string codec;
                    bool fallback=false;
                    string fallbackReason=null, encoderProbe=null, ffmpegVersion=null, encoderCpuSource=null;
                    double encodeSeconds=0, paintSeconds=0, hudSeconds=0, readbackSeconds=0, pipeSeconds=0;
                    double queueWaitSeconds=0, overlappedSeconds=0, encodeMuxSeconds=0;
                    double renderCpuSeconds=0, encoderCpuSeconds=0, probeSeconds=0;
                    long framesWritten=0;
                    int actualPipelineDepth=0, encoderProcesses=0;
                    using (Bitmap background = LoadBackground(backgroundPath,start))
                    {
                        RenderProgress.Emit("select",0,count,encoder,0);
                        EncoderSelection selection = SelectEncoder(ffmpeg,encoder);
                        codec = selection.Codec;
                        encoderProbe = selection.ProbeSummary;
                        ffmpegVersion = selection.FfmpegVersion;
                        foreach (EncoderProbeResult probe in selection.Probes) probeSeconds += probe.Seconds;
                        if (IsRequestedHardware(encoder) &&
                            !String.Equals(codec,RequestedCodec(encoder),StringComparison.OrdinalIgnoreCase))
                        {
                            fallback=true;
                            fallbackReason=String.IsNullOrEmpty(selection.FallbackReason) ? "probe-unavailable" : selection.FallbackReason;
                        }
                        Action<StreamResult> addResult = delegate(StreamResult streamResult)
                        {
                            encodeSeconds+=streamResult.ElapsedSeconds;
                            paintSeconds+=streamResult.PaintSeconds;
                            hudSeconds+=streamResult.HudSeconds;
                            readbackSeconds+=streamResult.ReadbackSeconds;
                            pipeSeconds+=streamResult.PipeSeconds;
                            queueWaitSeconds+=streamResult.QueueWaitSeconds;
                            overlappedSeconds+=streamResult.OverlappedSeconds;
                            encodeMuxSeconds+=streamResult.EncodeMuxFinalizeSeconds;
                            renderCpuSeconds+=streamResult.RenderCpuSeconds;
                            encoderCpuSeconds+=streamResult.EncoderCpuSeconds;
                            encoderCpuSource=streamResult.EncoderCpuSource;
                            encoderProcesses=streamResult.EncoderProcesses;
                            actualPipelineDepth=streamResult.PipelineDepth;
                            framesWritten=streamResult.FramesWritten;
                        };
                        var encodeClock=Stopwatch.StartNew();
                        StreamResult result = StreamEncode(ffmpeg,scenes,start,
                            background,temporary,fps,1,codec,visionOverlay,statsOpacity,ratio,count,cancellation,pipelineDepth);
                        addResult(result);
                        if (result.ExitCode != 0 && codec != "libx264")
                        {
                            codec="libx264";
                            fallback=true;
                            fallbackReason=String.IsNullOrEmpty(fallbackReason) ? "encode-error" : fallbackReason+"; encode-error";
                            Console.WriteLine("Encoder exited with " + result.ExitCode + ". Retrying with libx264.");
                            RenderProgress.Emit("retry",0,count,codec,0);
                            TryDelete(temporary);
                            result = StreamEncode(ffmpeg,scenes,start,
                                background,temporary,fps,1,codec,visionOverlay,statsOpacity,ratio,count,cancellation,pipelineDepth);
                            addResult(result);
                        }
                        if (result.ExitCode != 0) return result.ExitCode;
                        if (framesWritten != count) throw new InvalidDataException("Frame count changed during export.");
                        RenderProgress.Emit("finalize",count,count,codec,encodeClock.ElapsedMilliseconds);
                        double outputDuration = count/fps;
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
                            HudSeconds=hudSeconds,
                            ReadbackSeconds=readbackSeconds,
                            PipeSeconds=pipeSeconds,
                            QueueWaitSeconds=queueWaitSeconds,
                            OverlappedSeconds=overlappedSeconds,
                            EncodeMuxFinalizeSeconds=encodeMuxSeconds,
                            RenderCpuSeconds=renderCpuSeconds,
                            EncoderCpuSeconds=encoderCpuSeconds,
                            RenderCpuUtilizationPercent=encodeSeconds>0 ?
                                100.0*renderCpuSeconds/(encodeSeconds*Environment.ProcessorCount) : 0,
                            EncoderCpuCores=encodeSeconds>0 ? encoderCpuSeconds/encodeSeconds : 0,
                            EncoderCpuSource=encoderCpuSource,
                            EncoderProcesses=encoderProcesses,
                            ThroughputFps=encodeSeconds>0 ? count/encodeSeconds : 0,
                            OutputDurationSeconds=outputDuration,
                            RealtimeFactor=encodeSeconds>0 ? outputDuration/encodeSeconds : 0,
                            PipelineDepth=actualPipelineDepth,
                            EncoderProbeSeconds=probeSeconds,
                            FfmpegVersion=ffmpegVersion,
                            EncoderProbe=encoderProbe,
                            ColorConversion="ffmpeg-swscale",
                            RenderedUtc=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)
                        };
                        WriteRenderMetadata(temporarySidecar,metadata);
                        cancellation.ThrowIfCancellationRequested();
                        // The publication window: the pair is renamed into place
                        // and the journal records the phases for recovery.
                        RenderProgress.Emit("publish",count,count,codec,totalClock.ElapsedMilliseconds);
                        var publishClock=Stopwatch.StartNew();
                        PublishRenderPair(temporary,temporarySidecar,output,sidecar,cancellation);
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
            finally
            {
                if (destinationLock != null) destinationLock.Dispose();
                TryDelete(temporary);
                TryDelete(temporarySidecar);
            }
        }

        private static int EncodeExtinctionReplay(IEnumerable<Record> scenes, Record start, string backgroundPath,
            string output, double fps, double speed, string encoder, bool visionOverlay, int statsOpacity,
            string cancelFile, string ffmpegPath, int pipelineDepth)
        {
            string ffmpeg = FindFfmpeg(ffmpegPath);
            if (ffmpeg == null)
            {
                Console.Error.WriteLine("ffmpeg is required to stream the extinction replay.");
                return 1;
            }

            string temporary = null;
            RenderDestinationLock destinationLock = null;
            try
            {
                output = ValidateOutputPath(null, output, backgroundPath);
                destinationLock = AcquireDestination(output);
                temporary = output + "." + Guid.NewGuid().ToString("N") + ".mp4";
                var cancellation = new ExportCancellation(cancelFile);
                cancellation.ThrowIfCancellationRequested();
                using (Bitmap background = LoadBackground(backgroundPath, start))
                {
                    EncoderSelection selection = SelectEncoder(ffmpeg, encoder);
                    string codec = selection.Codec;
                    Console.WriteLine("Streaming " + start.Cast + "-snake replay with " + codec +
                        (String.IsNullOrEmpty(selection.FallbackReason) ? "" : " (" + selection.FallbackReason + ")"));
                    StreamResult result = StreamEncode(ffmpeg, scenes, start, background, temporary, fps, speed, codec, visionOverlay,statsOpacity,null,0,cancellation,pipelineDepth);
                    if (result.ExitCode != 0 && codec != "libx264")
                    {
                        Console.WriteLine("GPU encoder exited with " + result.ExitCode + ". Retrying with libx264.");
                        TryDelete(temporary);
                        result = StreamEncode(ffmpeg, scenes, start, background, temporary, fps, speed, "libx264", visionOverlay,statsOpacity,null,0,cancellation,pipelineDepth);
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
                if (destinationLock != null) destinationLock.Dispose();
                TryDelete(temporary);
            }
        }

        private static StreamResult StreamEncode(string ffmpeg, IEnumerable<Record> scenes, Record start, Bitmap background,
            string output, double fps, double speed, string codec, bool visionOverlay, int statsOpacity,
            FrameRatio ratio, long expectedFrames, ExportCancellation cancellation, int pipelineDepth)
        {
            string dimensions = background.Width + "x" + background.Height;
            string filter = ratio != null && !start.UntilExtinction ? " -vf \"pad=ceil(iw/2)*2:ceil(ih/2)*2\"" : dimensions == "1920x1080" ? "" :
                " -vf \"scale=1920:1080:force_original_aspect_ratio=decrease,pad=1920:1080:(ow-iw)/2:(oh-ih)/2,setsar=1\"";
            string arguments = "-hide_banner -loglevel error -y -f rawvideo -pixel_format bgra -video_size " + dimensions +
                " -framerate " + fps.ToString("R", CultureInfo.InvariantCulture) + " -i pipe:0" + filter +
                " -pix_fmt yuv420p " + String.Join(" ", BuildEncoderArgs(codec)) + " -movflags +faststart \"" + output + "\"";
            var info = CreateProcessInfo(ffmpeg, arguments, true, false, true);
            var result = new StreamResult();
            int depth = Math.Max(1, Math.Min(8, pipelineDepth));
            result.PipelineDepth = depth;
            TimeSpan renderCpuStart;
            try { renderCpuStart = Process.GetCurrentProcess().TotalProcessorTime; }
            catch (Exception) { renderCpuStart = TimeSpan.Zero; }
            var renderClock=Stopwatch.StartNew();
            EncoderJob job = EncoderJob.TryCreate();
            bool jobAssigned = false;
            Process process;
            try { process = Process.Start(info); }
            catch (Exception) { if (job != null) job.Dispose(); throw; }
            using (process)
            {
                jobAssigned = job != null && job.TryAssign(process);
                double jobCpuSeconds = -1;
                int jobProcessCount = 0;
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
                var state = new PipelineState();
                IOException pipeError = null;
                long drawTicks=0, hudTicks=0, copyTicks=0, queueWaitTicks=0, lastReport=0;
                long framesSubmitted = 0;
                bool canceled=false, pipelineFailed=false;
                Thread writer = null;
                if(ratio!=null) RenderProgress.Emit("frames",0,expectedFrames,codec,0);
                try
                {
                    using (var hud = new HudPainter(start))
                    using (Stream input = process.StandardInput.BaseStream)
                    using (var frame = new Bitmap(background.Width, background.Height, PixelFormat.Format32bppArgb))
                    {
                        var frameBytes = checked(frame.Width * frame.Height * 4);
                        var free = new BlockingCollection<byte[]>(depth);
                        var full = new BlockingCollection<FrameBlock>(depth);
                        try
                        {
                            for (int index = 0; index < depth; index++) free.Add(new byte[frameBytes]);
                            writer = new Thread(delegate()
                            {
                                try
                                {
                                    foreach (FrameBlock block in full.GetConsumingEnumerable())
                                    {
                                        for (long copy = 0; copy < block.Copies; copy++)
                                        {
                                            long begin=Stopwatch.GetTimestamp();
                                            input.Write(block.Pixels, 0, block.Pixels.Length);
                                            Interlocked.Add(ref state.PipeTicks, Stopwatch.GetTimestamp()-begin);
                                        }
                                        Interlocked.Add(ref state.FramesWritten, block.Copies);
                                        free.Add(block.Pixels);
                                    }
                                }
                                catch (Exception error)
                                {
                                    state.WriterError = error;
                                    try { full.CompleteAdding(); } catch (ObjectDisposedException) { }
                                }
                            });
                            writer.IsBackground=true;
                            writer.Name="znake-replay-writer";
                            writer.Start();
                            long outlines = 0;
                            Action<Record,long> emit = (scene, copies) =>
                            {
                                cancellation.ThrowIfCancellationRequested();
                                if (copies <= 0) return;
                                long begin=Stopwatch.GetTimestamp();
                                using (Graphics graphics = Graphics.FromImage(frame))
                                    outlines += PaintFrame(graphics, background, start, scene, visionOverlay);
                                drawTicks+=Stopwatch.GetTimestamp()-begin;
                                begin=Stopwatch.GetTimestamp();
                                hud.Paint(frame,start,scene,statsOpacity);
                                hudTicks+=Stopwatch.GetTimestamp()-begin;
                                // Copy the composed frame straight into the pipeline
                                // buffer. A staging array plus a second copy made
                                // the readback time under-report the real cost.
                                byte[] buffer = TakePipelineBuffer(free,state,cancellation,ref queueWaitTicks);
                                begin=Stopwatch.GetTimestamp();
                                CopyPixels(frame, buffer);
                                copyTicks+=Stopwatch.GetTimestamp()-begin;
                                FrameBlock block = new FrameBlock(buffer,copies);
                                long queueBegin=Stopwatch.GetTimestamp();
                                while (!full.TryAdd(block,100))
                                {
                                    cancellation.ThrowIfCancellationRequested();
                                    if (state.WriterError != null) throw new IOException("The encoder pipe failed.",state.WriterError);
                                }
                                queueWaitTicks+=Stopwatch.GetTimestamp()-queueBegin;
                                framesSubmitted += copies;
                                long elapsed=renderClock.ElapsedMilliseconds;
                                if(ratio!=null && (elapsed-lastReport>=250 || framesSubmitted>=expectedFrames))
                                {
                                    RenderProgress.Emit("frames",framesSubmitted,expectedFrames,codec,elapsed);
                                    lastReport=elapsed;
                                }
                                if (framesSubmitted % 250 < copies || scene.Complete)
                                    Console.WriteLine("streamed " + framesSubmitted + " frames through tick " + scene.Tick);
                            };
                            if (ratio == null) StreamTimeline(scenes,fps,speed,emit,start.InitialTick);
                            else if (FrameTimeline(scenes,start.InitialTick,ratio,emit) != expectedFrames ||
                                framesSubmitted != expectedFrames)
                                throw new InvalidDataException("Frame count changed during export.");
                            Console.WriteLine("Drawn vision outlines: " + outlines);
                            full.CompleteAdding();
                            while (!writer.Join(200))
                            {
                                cancellation.ThrowIfCancellationRequested();
                                if (state.WriterError != null) break;
                            }
                            long written = Interlocked.Read(ref state.FramesWritten);
                            if (state.WriterError == null && written != framesSubmitted)
                                throw new InvalidDataException("Frame count changed during export.");
                        }
                        catch (Exception)
                        {
                            pipelineFailed = true;
                            throw;
                        }
                        finally
                        {
                            try { full.CompleteAdding(); } catch (ObjectDisposedException) { }
                            if (writer != null)
                            {
                                if (pipelineFailed || state.WriterError != null) TerminateEncoderTree(process,job);
                                if (!writer.Join(10000))
                                {
                                    TerminateEncoderTree(process,job);
                                    writer.Join(2000);
                                }
                            }
                            free.Dispose();
                            full.Dispose();
                        }
                    }
                }
                catch (IOException error) { pipeError = error; }
                catch (OperationCanceledException) { canceled = true; }
                finally
                {
                    if (!canceled && cancellation.IsCancellationRequested) canceled = true;
                    if (!canceled && !pipelineFailed && state.WriterError == null)
                        canceled = !WaitForEncoderExit(process,cancellation);
                    if (canceled || pipelineFailed || state.WriterError != null)
                    {
                        TerminateEncoderTree(process,job);
                        try { process.WaitForExit(5000); } catch (Exception) { }
                    }
                    else process.WaitForExit();
                    if (jobAssigned && job.TryGetCpuSeconds(out jobCpuSeconds, out jobProcessCount) &&
                        jobProcessCount <= 0)
                        jobCpuSeconds = -1;
                    if (job != null) { job.Dispose(); job = null; }
                }
                result.FramesWritten=Interlocked.Read(ref state.FramesWritten);
                result.ElapsedSeconds=renderClock.Elapsed.TotalSeconds;
                result.PaintSeconds=(double)drawTicks/Stopwatch.Frequency;
                result.HudSeconds=(double)hudTicks/Stopwatch.Frequency;
                result.ReadbackSeconds=(double)copyTicks/Stopwatch.Frequency;
                result.PipeSeconds=(double)state.PipeTicks/Stopwatch.Frequency;
                result.QueueWaitSeconds=(double)queueWaitTicks/Stopwatch.Frequency;
                double busySeconds=result.PaintSeconds+result.HudSeconds+result.ReadbackSeconds;
                result.EncodeMuxFinalizeSeconds=Math.Max(0,result.ElapsedSeconds-busySeconds-result.QueueWaitSeconds);
                result.OverlappedSeconds=Math.Max(0,busySeconds+result.PipeSeconds+result.QueueWaitSeconds-result.ElapsedSeconds);
                try
                {
                    result.RenderCpuSeconds=(Process.GetCurrentProcess().TotalProcessorTime-renderCpuStart).TotalSeconds;
                }
                catch (Exception) { result.RenderCpuSeconds=0; }
                if (jobCpuSeconds >= 0)
                {
                    result.EncoderCpuSeconds=jobCpuSeconds;
                    result.EncoderCpuSource="job";
                    result.EncoderProcesses=jobProcessCount;
                }
                else
                {
                    try
                    {
                        result.EncoderCpuSeconds=process.TotalProcessorTime.TotalSeconds;
                        result.EncoderCpuSource="process";
                    }
                    catch (Exception) { result.EncoderCpuSeconds=0; result.EncoderCpuSource="unavailable"; }
                }
                double throughput=result.ElapsedSeconds>0 ? result.FramesWritten/result.ElapsedSeconds : 0;
                Console.WriteLine(String.Format(CultureInfo.InvariantCulture,
                    "Replay timing seconds: total={0:F3} draw={1:F3} hud={2:F3} readback={3:F3} pipe={4:F3} queue={5:F3} encode+mux+finalize={6:F3} overlap={7:F3} frames={8} throughput={9:F2} codec={10} pipeline={11}",
                    result.ElapsedSeconds,result.PaintSeconds,result.HudSeconds,result.ReadbackSeconds,result.PipeSeconds,
                    result.QueueWaitSeconds,result.EncodeMuxFinalizeSeconds,result.OverlappedSeconds,result.FramesWritten,
                    throughput,codec,result.PipelineDepth));
                Console.WriteLine(String.Format(CultureInfo.InvariantCulture,
                    "Replay cpu seconds: render={0:F3} ({1:F1}% of {2} logical cores) encoder={3:F3} ({4:F2} cores, {5}, {6} processes)",
                    result.RenderCpuSeconds,
                    result.ElapsedSeconds>0 ? 100.0*result.RenderCpuSeconds/(result.ElapsedSeconds*Environment.ProcessorCount) : 0,
                    Environment.ProcessorCount,result.EncoderCpuSeconds,
                    result.ElapsedSeconds>0 ? result.EncoderCpuSeconds/result.ElapsedSeconds : 0,
                    result.EncoderCpuSource,result.EncoderProcesses));
                if (canceled) throw new OperationCanceledException("Export canceled.");
                if (pipeError == null && state.WriterError != null)
                    pipeError = new IOException("The encoder pipe failed.",state.WriterError);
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

        private static byte[] TakePipelineBuffer(BlockingCollection<byte[]> free, PipelineState state,
            ExportCancellation cancellation, ref long waitTicks)
        {
            long begin=Stopwatch.GetTimestamp();
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                if (state.WriterError != null) throw new IOException("The encoder pipe failed.",state.WriterError);
                byte[] buffer;
                if (free.TryTake(out buffer,100))
                {
                    waitTicks+=Stopwatch.GetTimestamp()-begin;
                    return buffer;
                }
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

        // Stop the whole encoder tree. The started process may be a launcher
        // shim whose real encoder is a child, so the job is terminated first
        // and the launched process is killed only as a fallback.
        private static void TerminateEncoderTree(Process process, EncoderJob job)
        {
            if (job != null) job.TryTerminate();
            TryKill(process);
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

        internal static EncoderSelection SelectEncoder(string ffmpeg, string requested, int probeTimeoutMilliseconds = 5000)
        {
            var selection = new EncoderSelection();
            selection.FfmpegVersion = QueryVersion(ffmpeg);
            if (requested == "cpu" || requested == "libx264")
            {
                selection.Codec = "libx264";
                selection.ProbeSummary = "cpu:not-probed";
                return selection;
            }

            string encodersOutput = QueryEncoders(ffmpeg);
            string[] candidates;
            if (requested == "nvenc") candidates = new[] { "h264_nvenc" };
            else if (requested == "amf") candidates = new[] { "h264_amf" };
            else if (requested == "qsv") candidates = new[] { "h264_qsv" };
            else candidates = new[] { "h264_nvenc", "h264_amf", "h264_qsv" };

            var reasons = new List<string>();
            foreach (string candidate in candidates)
            {
                EncoderProbeResult probe = new EncoderProbeResult
                {
                    Codec = candidate,
                    Advertised = IsCodecAdvertised(encodersOutput, candidate)
                };
                if (!probe.Advertised)
                {
                    probe.Status = "not-advertised";
                    probe.Reason = "not-advertised";
                }
                else
                {
                    probe = ProbeEncoderDetailed(ffmpeg, candidate, probeTimeoutMilliseconds);
                }
                selection.Probes.Add(probe);
                reasons.Add(ShortCodec(candidate) + ":" + probe.Reason);
                if (probe.Status == "ok")
                {
                    selection.Codec = candidate;
                    break;
                }
            }

            selection.ProbeSummary = Compact(String.Join("; ", reasons.ToArray()), 300);
            if (selection.Codec == "libx264")
            {
                selection.Fallback = IsRequestedHardware(requested);
                selection.FallbackReason = reasons.Count == 0 ? "probe-unavailable" :
                    Compact(String.Join("; ", reasons.ToArray()), 300);
            }
            return selection;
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

        private static string QueryVersion(string ffmpeg)
        {
            try
            {
                string stdout, stderr;
                if (RunProcessBounded(ffmpeg, "-hide_banner -version", 3000, out stdout, out stderr) != 0)
                    return null;
                foreach (string line in (stdout ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    if (!String.IsNullOrWhiteSpace(line)) return Compact(line.Trim(), 200);
            }
            catch (Exception) { }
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

        private static string[] QueryHwaccels(string ffmpeg)
        {
            try
            {
                string stdout, stderr;
                if (RunProcessBounded(ffmpeg, "-hide_banner -hwaccels", 3000, out stdout, out stderr) != 0)
                    return new string[0];
                return (stdout ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(line => line.Trim())
                    .Where(line => line.Length > 0 && line.IndexOf("Hardware acceleration", StringComparison.OrdinalIgnoreCase) < 0)
                    .Take(24).ToArray();
            }
            catch (Exception) { return new string[0]; }
        }

        private static string[] ExtractEncoderLines(string output)
        {
            if (String.IsNullOrEmpty(output)) return new string[0];
            return output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Trim())
                .Where(line => line.IndexOf("h264_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    line.IndexOf("hevc_", StringComparison.OrdinalIgnoreCase) >= 0)
                .Take(24).ToArray();
        }

        private static bool IsCodecAdvertised(string encodersOutput, string codec)
        {
            if (String.IsNullOrEmpty(encodersOutput)) return false;
            foreach (string line in encodersOutput.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                if (line.IndexOf(codec, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static EncoderProbeResult ProbeEncoderDetailed(string ffmpeg, string codec, int timeoutMilliseconds)
        {
            var probe = new EncoderProbeResult { Codec = codec, Advertised = true };
            var clock = Stopwatch.StartNew();
            try
            {
                string stdout, stderr;
                int exit = RunProcessBounded(ffmpeg,
                    "-hide_banner -y -f lavfi -i color=c=black:s=128x128:d=0.08 -frames:v 1 -pix_fmt yuv420p -c:v " +
                    codec + " -f null -", timeoutMilliseconds, out stdout, out stderr);
                probe.Seconds = clock.Elapsed.TotalSeconds;
                probe.ExitCode = exit;
                probe.Stderr = Bound(stderr, 2048);
                if (exit == 0)
                {
                    probe.Status = "ok";
                    probe.Reason = "ok";
                }
                else if (exit == -1)
                {
                    probe.Status = "timeout";
                    probe.Reason = "timeout";
                }
                else
                {
                    probe.Status = "exit";
                    string diagnostic = DiagnosticTail(stderr);
                    probe.Reason = diagnostic.Length == 0 ? "exit-" + exit.ToString(CultureInfo.InvariantCulture) :
                        "exit-" + exit.ToString(CultureInfo.InvariantCulture) + " " + diagnostic;
                }
            }
            catch (Exception error)
            {
                probe.Seconds = clock.Elapsed.TotalSeconds;
                probe.Status = "start-error";
                probe.Reason = "start-error: " + Compact(error.Message, 160);
            }
            return probe;
        }

        private static string DiagnosticTail(string stderr)
        {
            if (String.IsNullOrEmpty(stderr)) return "";
            var lines = stderr.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Trim()).Where(line => line.Length > 0).Reverse().Take(2).Reverse();
            return Compact(String.Join(" | ", lines.ToArray()), 220);
        }

        private static string ShortCodec(string codec)
        {
            if (codec == "h264_nvenc") return "nvenc";
            if (codec == "h264_amf") return "amf";
            if (codec == "h264_qsv") return "qsv";
            return codec;
        }

        private static string Bound(string value, int maximum)
        {
            if (String.IsNullOrEmpty(value)) return value;
            return value.Length <= maximum ? value : value.Substring(0, maximum);
        }

        private static string Compact(string value, int maximum)
        {
            if (String.IsNullOrEmpty(value)) return value;
            string compact = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
            while (compact.IndexOf("  ", StringComparison.Ordinal) >= 0)
                compact = compact.Replace("  ", " ");
            return Bound(compact, maximum);
        }

        internal static EncoderDiagnosticsReport DiagnoseEncoders(string ffmpegPath, string probe,
            int probeTimeoutMilliseconds = 5000)
        {
            string ffmpeg = FindFfmpeg(ffmpegPath);
            if (ffmpeg == null)
                throw new InvalidOperationException(ffmpegPath == null ? "ffmpeg was not found on PATH." :
                    "ffmpeg was not found: " + ffmpegPath);
            var report = new EncoderDiagnosticsReport
            {
                GeneratedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                Ffmpeg = ffmpeg,
                Probe = probe
            };
            report.FfmpegVersion = QueryVersion(ffmpeg);
            string encoders = QueryEncoders(ffmpeg);
            report.Encoders = ExtractEncoderLines(encoders);
            report.Hwaccels = QueryHwaccels(ffmpeg);
            if (probe != "none")
            {
                EncoderSelection selection = SelectEncoder(ffmpeg, probe == "all" ? "auto" : probe,
                    probeTimeoutMilliseconds);
                report.Probes = selection.Probes;
                report.Selected = selection.Codec;
                report.FallbackReason = selection.FallbackReason;
            }
            return report;
        }

        private static int RunEncoderDiagnostics(string ffmpegPath, string probe, string reportPath)
        {
            try
            {
                EncoderDiagnosticsReport report = DiagnoseEncoders(ffmpegPath, probe);
                var serializer = new DataContractJsonSerializer(typeof(EncoderDiagnosticsReport));
                byte[] json;
                using (var stream = new MemoryStream())
                {
                    serializer.WriteObject(stream, report);
                    json = stream.ToArray();
                }
                if (String.IsNullOrWhiteSpace(reportPath))
                {
                    using (Stream stdout = Console.OpenStandardOutput())
                        stdout.Write(json, 0, json.Length);
                    Console.Out.WriteLine();
                }
                else
                {
                    string full = Path.GetFullPath(reportPath);
                    string parent = Path.GetDirectoryName(full);
                    if (String.IsNullOrEmpty(parent) || !Directory.Exists(parent))
                        throw new InvalidDataException("The report directory does not exist: " + parent);
                    File.WriteAllBytes(full, json);
                    Console.WriteLine("wrote " + full);
                }
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.Message);
                return 1;
            }
        }

        private static ProcessStartInfo CreateProcessInfo(string executable, string arguments,
            bool redirectInput, bool redirectOutput, bool redirectError)
        {
            string fileName = executable;
            string argumentLine = arguments;
            if (executable.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
                executable.EndsWith(".bat", StringComparison.OrdinalIgnoreCase))
            {
                string comspec = Environment.GetEnvironmentVariable("ComSpec");
                if (String.IsNullOrEmpty(comspec)) comspec = "cmd.exe";
                argumentLine = "/d /s /c \"\"" + executable + "\" " + arguments + "\"";
                fileName = comspec;
            }
            return new ProcessStartInfo(fileName, argumentLine)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = redirectInput,
                RedirectStandardOutput = redirectOutput,
                RedirectStandardError = redirectError
            };
        }

        // Drain stdout and stderr concurrently before waiting so a chatty child
        // cannot fill a pipe buffer and deadlock the probe.
        private static int RunProcessBounded(string executable, string arguments, int timeoutMilliseconds,
            out string stdout, out string stderr)
        {
            stdout = "";
            stderr = "";
            var info = CreateProcessInfo(executable, arguments, false, true, true);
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
                if (outputTask.Status == TaskStatus.RanToCompletion) stdout = Bound(outputTask.Result, 8192);
                if (errorTask.Status == TaskStatus.RanToCompletion) stderr = Bound(errorTask.Result, 8192);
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
            var info = CreateProcessInfo(ffmpeg, arguments, false, false, true);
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

        // Reuses the font, mask bitmap and mask Graphics across frames. The
        // glyph layout and blend math are unchanged; only the allocations move
        // out of the per-frame path.
        internal sealed class HudPainter : IDisposable
        {
            private readonly float size;
            private readonly int lineHeight;
            private readonly Font font;
            private Bitmap mask;
            private Graphics maskGraphics;
            private Bitmap measureSurface;
            private Graphics measureGraphics;

            internal HudPainter(Record start)
            {
                size=Math.Max(14,start.Square*0.82f);
                lineHeight=(int)Math.Ceiling(size*1.5f);
                font=new Font("Consolas",size,FontStyle.Bold,GraphicsUnit.Pixel);
            }

            internal void Paint(Bitmap frame, Record start, Record scene, int opacity)
            {
                int x = Math.Max(0, start.Display == null ? 14 : start.Display.X + 14);
                int y = Math.Max(0, start.Display == null ? 12 : start.Display.Y + 12);
                if (x >= frame.Width || y >= frame.Height) return;
                string[] lines = {
                    scene.Moves.ToString("N0", CultureInfo.InvariantCulture) + "    " + scene.Population,
                    scene.MovesPerSecond.ToString("F1", CultureInfo.InvariantCulture) + "    " + scene.Tick.ToString("N0", CultureInfo.InvariantCulture),
                    FormatTime(scene.VisibleSeconds) + (start.RunSeconds > 0 ? " / " + FormatTime(start.RunSeconds) : "")
                };
                int w=1, h=lineHeight*lines.Length+12;
                h=Math.Min(h,frame.Height-y);
                if(h<=0)return;
                EnsureMeasureSurface(frame.Width,frame.Height);
                measureGraphics.TextRenderingHint=System.Drawing.Text.TextRenderingHint.SystemDefault;
                foreach(string line in lines) w=Math.Max(w,(int)Math.Ceiling(measureGraphics.MeasureString(line,font).Width)+16);
                w=Math.Min(w,frame.Width-x);
                if(w<=0)return;
                EnsureMask(w,h);
                maskGraphics.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                maskGraphics.Clear(Color.Black);
                for(int i=0;i<lines.Length;i++)maskGraphics.DrawString(lines[i],font,Brushes.White,8,6+i*lineHeight);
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

            private void EnsureMask(int width, int height)
            {
                if (mask != null && mask.Width >= width && mask.Height >= height) return;
                int newWidth = mask == null ? width : Math.Max(width, mask.Width);
                int newHeight = mask == null ? height : Math.Max(height, mask.Height);
                if (maskGraphics != null) { maskGraphics.Dispose(); maskGraphics = null; }
                if (mask != null) { mask.Dispose(); mask = null; }
                mask = new Bitmap(newWidth,newHeight,PixelFormat.Format32bppArgb);
                maskGraphics = Graphics.FromImage(mask);
            }

            // MeasureString keeps the exact metrics of the old per-frame
            // Graphics.FromImage(frame) measurement, but the surface is reused.
            private void EnsureMeasureSurface(int width, int height)
            {
                if (measureSurface != null && measureSurface.Width == width && measureSurface.Height == height) return;
                if (measureGraphics != null) { measureGraphics.Dispose(); measureGraphics = null; }
                if (measureSurface != null) { measureSurface.Dispose(); measureSurface = null; }
                measureSurface = new Bitmap(width,height,PixelFormat.Format32bppArgb);
                measureGraphics = Graphics.FromImage(measureSurface);
            }

            public void Dispose()
            {
                if (maskGraphics != null) { maskGraphics.Dispose(); maskGraphics = null; }
                if (mask != null) { mask.Dispose(); mask = null; }
                if (measureGraphics != null) { measureGraphics.Dispose(); measureGraphics = null; }
                if (measureSurface != null) { measureSurface.Dispose(); measureSurface = null; }
                font.Dispose();
            }
        }

        internal static void PaintNumericHud(Bitmap frame, Record start, Record scene, int opacity)
        {
            using (var painter = new HudPainter(start))
                painter.Paint(frame,start,scene,opacity);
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

        // Names a run recording owns. A movie export may never take one of these
        // names in any folder: the file it replaces may be the live checkpoint,
        // the recovery copy, the lock, the log, or the first frame.
        private static readonly string[] ReservedRunFiles = new[]
        {
            "show.log.jsonl", "world.json", "world.previous.json", StateStore.LockFileName,
            StateStore.RecoveryFileName,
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
            if (IsExtendedPath(outputFull))
                throw new InvalidDataException("The output path cannot use an extended path prefix: " + outputFull);

            // A reserved run artifact may not be replaced whatever folder it lives in.
            string outputName = NormalizedName(Path.GetFileName(outputFull));
            string sidecarName = NormalizedName(Path.GetFileName(outputFull + ".render.json"));
            foreach (string reserved in ReservedRunFiles)
            {
                string reservedName = NormalizedName(reserved);
                if (outputName == reservedName)
                    throw new InvalidDataException("The output path is reserved by a run recording: " + outputFull);
                if (sidecarName == reservedName)
                    throw new InvalidDataException("The render metadata path is reserved by a run recording: " + outputFull);
            }

            // Resolve the destination through links so an alias cannot hide a
            // protected artifact behind a different path.
            string outputResolved = ResolveOutputPath(outputFull);
            string outputKey = PathKey(outputFull);
            string outputResolvedKey = outputResolved == null ? "" : PathKey(outputResolved);
            string sidecarFull = outputFull + ".render.json";
            string sidecarResolved = ResolveOutputPath(sidecarFull);
            string sidecarResolvedKey = sidecarResolved == null ? "" : PathKey(sidecarResolved);

            if (!String.IsNullOrWhiteSpace(logPath))
            {
                string logFull = Path.GetFullPath(logPath);
                string logFinal = ResolveFinalPath(logFull);
                string logKey = PathKey(logFull);
                string logFinalKey = logFinal == null ? "" : PathKey(logFinal);
                if (outputKey == logKey || outputResolvedKey == logKey || outputResolvedKey == logFinalKey)
                    throw new InvalidDataException("The output path cannot be the recording log: " + outputFull);
                if (sidecarResolvedKey == logKey || sidecarResolvedKey == logFinalKey)
                    throw new InvalidDataException("The render metadata path cannot be the recording log: " + sidecarFull);
                string folder = Path.GetDirectoryName(logFull);
                foreach (string reserved in ReservedRunFiles)
                {
                    string candidate = Path.Combine(folder, reserved);
                    string candidateFinal = ResolveFinalPath(candidate);
                    string candidateKey = PathKey(candidate);
                    string candidateFinalKey = candidateFinal == null ? "" : PathKey(candidateFinal);
                    if (outputResolvedKey == candidateKey || outputResolvedKey == candidateFinalKey)
                        throw new InvalidDataException("The output path is reserved by the run recording: " + outputFull);
                    if (sidecarResolvedKey == candidateKey || sidecarResolvedKey == candidateFinalKey)
                        throw new InvalidDataException("The render metadata path is reserved by the run recording: " + outputFull);
                }
            }
            if (!String.IsNullOrWhiteSpace(backgroundPath))
            {
                string backgroundFull = Path.GetFullPath(backgroundPath);
                string backgroundFinal = ResolveFinalPath(backgroundFull);
                string backgroundKey = PathKey(backgroundFull);
                string backgroundFinalKey = backgroundFinal == null ? "" : PathKey(backgroundFinal);
                if (outputKey == backgroundKey || outputResolvedKey == backgroundKey || outputResolvedKey == backgroundFinalKey)
                    throw new InvalidDataException("The output path cannot be the replay background: " + outputFull);
                if (sidecarResolvedKey == backgroundKey || sidecarResolvedKey == backgroundFinalKey)
                    throw new InvalidDataException("The render metadata path cannot be the replay background: " + backgroundFull);
            }

            // An existing target that is the same file as a protected artifact
            // (a hard link, for example) would be overwritten in place.
            if (File.Exists(outputFull))
            {
                string identity = FileIdentity(outputFull);
                if (identity != null)
                {
                    if (!String.IsNullOrWhiteSpace(logPath) && identity == FileIdentity(Path.GetFullPath(logPath)))
                        throw new InvalidDataException("The output path cannot be the recording log: " + outputFull);
                    if (!String.IsNullOrWhiteSpace(backgroundPath) && identity == FileIdentity(Path.GetFullPath(backgroundPath)))
                        throw new InvalidDataException("The output path cannot be the replay background: " + outputFull);
                    foreach (string reserved in ReservedRunFiles)
                    {
                        string candidate = Path.Combine(parent, reserved);
                        if (File.Exists(candidate) && identity == FileIdentity(candidate))
                            throw new InvalidDataException("The output path is reserved by a run recording: " + outputFull);
                    }
                }
            }
            if (File.Exists(sidecarFull))
            {
                string identity = FileIdentity(sidecarFull);
                if (identity != null)
                {
                    if (!String.IsNullOrWhiteSpace(logPath) && identity == FileIdentity(Path.GetFullPath(logPath)))
                        throw new InvalidDataException("The render metadata path cannot be the recording log: " + sidecarFull);
                    if (!String.IsNullOrWhiteSpace(backgroundPath) && identity == FileIdentity(Path.GetFullPath(backgroundPath)))
                        throw new InvalidDataException("The render metadata path cannot be the replay background: " + sidecarFull);
                    foreach (string reserved in ReservedRunFiles)
                    {
                        string candidate = Path.Combine(parent, reserved);
                        if (File.Exists(candidate) && identity == FileIdentity(candidate))
                            throw new InvalidDataException("The render metadata path is reserved by the run recording: " + sidecarFull);
                    }
                }
            }
            return outputFull;
        }

        // Lexical canonicalization catches relative, case and trailing-dot aliases.
        private static string PathKey(string path)
        {
            if (String.IsNullOrEmpty(path)) return "";
            string full;
            try { full = Path.GetFullPath(NormalizeFinalPath(path)); }
            catch (Exception) { full = NormalizeFinalPath(path); }
            string root = Path.GetPathRoot(full) ?? "";
            string[] parts = full.Substring(root.Length).Split(
                new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                StringSplitOptions.RemoveEmptyEntries);
            for (int index = 0; index < parts.Length; index++)
                parts[index] = parts[index].TrimEnd('.', ' ');
            return (root + String.Join(Path.DirectorySeparatorChar.ToString(), parts)).ToUpperInvariant();
        }

        private static string NormalizedName(string name)
        {
            if (name == null) return "";
            return name.TrimEnd('.', ' ').ToUpperInvariant();
        }

        private static bool IsExtendedPath(string path)
        {
            return path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal);
        }

        // Resolve the destination file itself: the existing file's final path
        // when it exists, otherwise the final path of its folder plus the name.
        private static string ResolveOutputPath(string outputFull)
        {
            string existing = ResolveFinalPath(outputFull);
            if (existing != null) return existing;
            string parent = Path.GetDirectoryName(outputFull);
            if (String.IsNullOrEmpty(parent)) return null;
            string finalParent = ResolveFinalPath(parent);
            if (finalParent == null) return null;
            return Path.Combine(finalParent, Path.GetFileName(outputFull));
        }

        // Resolve a path to the final on-disk name so junctions, symlinks, subst
        // drives, and short names cannot hide an alias from the output guard.
        private static string ResolveFinalPath(string path)
        {
            string full;
            try { full = Path.GetFullPath(path); }
            catch (Exception) { return null; }
            bool directory = Directory.Exists(full);
            if (!directory && !File.Exists(full)) return null;
            IntPtr handle = CreateFile(full, FileReadAttributes, FileShareAll, IntPtr.Zero, OpenExisting,
                directory ? FileFlagBackupSemantics : 0, IntPtr.Zero);
            if (handle == IntPtr.Zero || handle == InvalidHandleValue) return null;
            try
            {
                var builder = new StringBuilder(512);
                uint length = GetFinalPathNameByHandle(handle, builder, (uint)builder.Capacity, 0);
                if (length == 0) return null;
                if (length >= builder.Capacity)
                {
                    builder = new StringBuilder((int)length + 1);
                    length = GetFinalPathNameByHandle(handle, builder, (uint)builder.Capacity, 0);
                    if (length == 0) return null;
                }
                return builder.ToString();
            }
            finally { CloseHandle(handle); }
        }

        // Compare two paths after resolving the extended-path prefix the final
        // path API returns.
        private static bool SamePath(string left, string right)
        {
            return PathKey(NormalizeFinalPath(left)) == PathKey(NormalizeFinalPath(right));
        }

        private static string NormalizeFinalPath(string path)
        {
            string value = path ?? "";
            if (value.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
                return @"\\" + value.Substring(8);
            if (value.StartsWith(@"\\?\", StringComparison.Ordinal)) return value.Substring(4);
            return value;
        }

        // Identify a file by volume and index so two names for one file compare
        // equal even when a hard link hides the second name.
        private static string FileIdentity(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            IntPtr handle = CreateFile(path, FileReadAttributes, FileShareAll, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
            if (handle == IntPtr.Zero || handle == InvalidHandleValue) return null;
            try
            {
                var information = new ByHandleFileInformation();
                if (!GetFileInformationByHandle(handle, out information)) return null;
                return information.VolumeSerialNumber.ToString(CultureInfo.InvariantCulture) + ":" +
                    information.FileIndexHigh.ToString(CultureInfo.InvariantCulture) + ":" +
                    information.FileIndexLow.ToString(CultureInfo.InvariantCulture);
            }
            finally { CloseHandle(handle); }
        }

        private const uint FileReadAttributes = 0x0080;
        private const uint FileShareAll = 0x00000007;
        private const uint OpenExisting = 3;
        private const uint FileFlagBackupSemantics = 0x02000000;
        private static readonly IntPtr InvalidHandleValue = new IntPtr(-1);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security,
            uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandle(IntPtr handle, StringBuilder path, uint size, uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(IntPtr handle, out ByHandleFileInformation information);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [StructLayout(LayoutKind.Sequential)]
        private struct ByHandleFileInformation
        {
            public uint FileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
            public uint VolumeSerialNumber;
            public uint FileSizeHigh;
            public uint FileSizeLow;
            public uint NumberOfLinks;
            public uint FileIndexHigh;
            public uint FileIndexLow;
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

        // Journal file that records an interrupted publication so the next
        // export to the same destination can restore the previous pair.
        internal static string RenderPublishJournalPath(string output)
        {
            return output + ".render.commit.json";
        }

        internal static void WritePublishJournal(string path, RenderPublishJournal journal)
        {
            var serializer = new DataContractJsonSerializer(typeof(RenderPublishJournal));
            string temporary = path + ".tmp";
            TryDelete(temporary);
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    serializer.WriteObject(stream, journal);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally { TryDelete(temporary); }
        }

        private static RenderPublishJournal ReadPublishJournal(string path)
        {
            if (!File.Exists(path)) return null;
            var serializer = new DataContractJsonSerializer(typeof(RenderPublishJournal));
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    RenderPublishJournal journal = serializer.ReadObject(stream) as RenderPublishJournal;
                    if (journal == null)
                        throw new IOException("The publication journal is empty.");
                    return journal;
                }
            }
            catch (IOException) { throw; }
            catch (Exception error)
            {
                throw new IOException("The publication journal at " + path +
                    " could not be read. The previous render pair may be incomplete.", error);
            }
        }

        // Reconcile a publication that was interrupted between its two renames.
        // The previous pair is restored so the destination is never left with a
        // new movie beside stale metadata.
        internal static void RecoverInterruptedPublish(string output)
        {
            string path = RenderPublishJournalPath(output);
            RenderPublishJournal journal = ReadPublishJournal(path);
            if (journal == null) return;
            var errors = new List<Exception>();
            if (journal.Completed)
            {
                // Both renames finished; only the bookkeeping is missing.
                TryDelete(journal.StagedMp4);
                TryDelete(journal.StagedSidecar);
                TryDelete(journal.BackupMp4);
                TryDelete(journal.BackupSidecar);
            }
            else
            {
                RestorePublishedFile(journal.BackupMp4, journal.Output, journal.Mp4Pending || journal.Mp4Published, errors);
                RestorePublishedFile(journal.BackupSidecar, journal.Sidecar, journal.SidecarPending || journal.SidecarPublished, errors);
                TryDelete(journal.StagedMp4);
                TryDelete(journal.StagedSidecar);
            }
            if (errors.Count > 0)
                throw new IOException("Could not restore the previous render pair after an interrupted publication.",
                    new AggregateException(errors));
            TryDelete(journal.BackupMp4);
            TryDelete(journal.BackupSidecar);
            TryDelete(path);
        }

        private static void RestorePublishedFile(string backup, string target, bool renamed, List<Exception> errors)
        {
            if (!String.IsNullOrEmpty(backup) && File.Exists(backup))
            {
                try { ReplaceFile(backup, target); }
                catch (Exception error) { errors.Add(error); }
                return;
            }
            if (renamed && !String.IsNullOrEmpty(target))
            {
                try { if (File.Exists(target)) File.Delete(target); }
                catch (Exception error) { errors.Add(error); }
            }
        }

        private static void ReplaceFile(string temporary, string target)
        {
            if (File.Exists(target)) File.Replace(temporary, target, null);
            else File.Move(temporary, target);
        }

        // Claim the destination and reconcile any publication that a previous
        // export left half-finished. The claim is held until the export ends,
        // so two exports cannot interleave their publication renames.
        internal static RenderDestinationLock AcquireDestination(string output)
        {
            RenderDestinationLock destinationLock = RenderDestinationLock.Acquire(output);
            try { RecoverInterruptedPublish(output); }
            catch (Exception) { destinationLock.Dispose(); throw; }
            return destinationLock;
        }

        // Publish the MP4 and its metadata as one recoverable pair. The journal
        // is written before either rename, so a publication interrupted between
        // the two renames is rolled back by the next export to this destination.
        internal static void PublishRenderPair(string temporaryMp4, string temporarySidecar, string output, string sidecar)
        {
            PublishRenderPair(temporaryMp4, temporarySidecar, output, sidecar, null);
        }

        internal static void PublishRenderPair(string temporaryMp4, string temporarySidecar, string output, string sidecar,
            ExportCancellation cancellation)
        {
            string journalPath = RenderPublishJournalPath(output);
            string backupMp4 = null, backupSidecar = null;
            bool mp4Published = false, sidecarPublished = false;
            string suffix = Guid.NewGuid().ToString("N");
            var journal = new RenderPublishJournal
            {
                Output = output,
                Sidecar = sidecar,
                StagedMp4 = temporaryMp4,
                StagedSidecar = temporarySidecar,
                Mp4Published = false,
                SidecarPublished = false,
                Completed = false
            };
            try
            {
                if (File.Exists(output))
                {
                    backupMp4 = output + "." + suffix + ".bak";
                    journal.BackupMp4 = backupMp4;
                }
                if (File.Exists(sidecar))
                {
                    backupSidecar = sidecar + "." + suffix + ".bak";
                    journal.BackupSidecar = backupSidecar;
                }
                WritePublishJournal(journalPath, journal);
                if (cancellation != null) cancellation.ThrowIfCancellationRequested();

                // The pending flag is written before the rename: a publication
                // killed during the rename is still recognized as a rename.
                journal.Mp4Pending = true;
                WritePublishJournal(journalPath, journal);
                if (File.Exists(output))
                    File.Replace(temporaryMp4, output, backupMp4);
                else
                    File.Move(temporaryMp4, output);
                mp4Published = true;
                journal.Mp4Published = true;
                WritePublishJournal(journalPath, journal);

                if (cancellation != null) cancellation.ThrowIfCancellationRequested();

                journal.SidecarPending = true;
                WritePublishJournal(journalPath, journal);
                if (File.Exists(sidecar))
                    File.Replace(temporarySidecar, sidecar, backupSidecar);
                else
                    File.Move(temporarySidecar, sidecar);
                sidecarPublished = true;
                journal.SidecarPublished = true;
                WritePublishJournal(journalPath, journal);

                journal.Completed = true;
                WritePublishJournal(journalPath, journal);

                if (backupMp4 != null) { TryDelete(backupMp4); backupMp4 = null; }
                if (backupSidecar != null) { TryDelete(backupSidecar); backupSidecar = null; }
                TryDelete(journalPath);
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
                {
                    // The journal is kept so the next export can restore the pair.
                    throw new IOException("Could not publish the render pair and could not restore the previous pair. Backups: " +
                        (backupMp4 ?? "none") + ", " + (backupSidecar ?? "none"),
                        new AggregateException(publishError, rollbackError));
                }
                TryDelete(journalPath);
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
            return FindFfmpeg(null);
        }

        internal static string FindFfmpeg(string explicitPath)
        {
            if (!String.IsNullOrWhiteSpace(explicitPath))
            {
                try
                {
                    string full = Path.GetFullPath(explicitPath);
                    return File.Exists(full) ? full : null;
                }
                catch (Exception) { return null; }
            }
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
