using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using Znake.Gpu;

namespace Znake.Headless
{
    [DataContract]
    internal sealed class ProgressRecord
    {
        [DataMember(Name = "show")] public string Show;
        [DataMember(Name = "status")] public string Status;
        [DataMember(Name = "untilExtinction", EmitDefaultValue = false)] public bool UntilExtinction;
        [DataMember(Name = "browserBerryAi", EmitDefaultValue = false)] public BrowserBerryOptions BrowserBerryRules;
        [DataMember(Name = "simulationDevice", EmitDefaultValue = false)] public string SimulationDevice;
        [DataMember(Name = "fallingDamage", EmitDefaultValue = false)] public bool FallingDamage;
        [DataMember(Name = "flashFallLanding", EmitDefaultValue = false)] public bool FlashFallLanding;
        [DataMember(Name = "sourceFolder", EmitDefaultValue = false)] public string SourceFolder;
        [DataMember(Name = "sourceTick", EmitDefaultValue = false)] public long? SourceTick;
        [DataMember(Name = "stopFile", EmitDefaultValue = false)] public string StopFile;
        [DataMember(Name = "startedUtc")] public string StartedUtc;
        [DataMember(Name = "updatedUtc")] public string UpdatedUtc;
        [DataMember(Name = "gameClockStart")] public string GameClockStart;
        [DataMember(Name = "gameSeconds")] public double GameSeconds;
        [DataMember(Name = "totalGameSeconds")] public double TotalGameSeconds;
        [DataMember(Name = "wallSeconds")] public double WallSeconds;
        [DataMember(Name = "percent")] public double Percent;
        [DataMember(Name = "remainingGameSeconds")] public double RemainingGameSeconds;
        [DataMember(Name = "steps")] public long Steps;
        [DataMember(Name = "totalSteps")] public long TotalSteps;
        [DataMember(Name = "moves")] public long Moves;
        [DataMember(Name = "movesPerSecond")] public double MovesPerSecond;
        [DataMember(Name = "population")] public int Population;
        [DataMember(Name = "originalAlive")] public int OriginalAlive;
        [DataMember(Name = "cast")] public int Cast;
        [DataMember(Name = "tick")] public long Tick;
        [DataMember(Name = "seed")] public uint Seed;
        [DataMember(Name = "pace")] public double Pace;
        [DataMember(Name = "square")] public int Square;
        [DataMember(Name = "spawn")] public string Spawn;
        [DataMember(Name = "savedSnakeId", EmitDefaultValue = false)] public long? SavedSnakeId;
        [DataMember(Name = "savedSnakeAlive")] public bool SavedSnakeAlive;
        [DataMember(Name = "background")] public string Background;
        [DataMember(Name = "log")] public string Log;
        [DataMember(Name = "mp4")] public string Mp4;
        [DataMember(Name = "replayScript")] public string ReplayScript;
    }

    [DataContract]
    internal sealed class SeriesEntry
    {
        [DataMember(Name = "utc")] public string Utc;
        [DataMember(Name = "gameSeconds")] public double GameSeconds;
        [DataMember(Name = "wallSeconds")] public double WallSeconds;
        [DataMember(Name = "steps")] public long Steps;
        [DataMember(Name = "moves")] public long Moves;
        [DataMember(Name = "population")] public int Population;
        [DataMember(Name = "originalAlive")] public int OriginalAlive;
        [DataMember(Name = "savedSnakeAlive")] public bool SavedSnakeAlive;
    }

    [DataContract]
    internal sealed class SavedWorld
    {
        [DataMember(Name = "world")] public World World { get; set; }
    }

    internal static class RunDirectory
    {
        // Resolve short names on existing components and reject reparse points, including
        // ancestors of a directory that has not been created yet.
        internal static string Normalize(string path)
        {
            string full = Path.GetFullPath(path);
            string root = Path.GetPathRoot(full);
            string trimmed = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string current = trimmed.Length < root.Length ? root : trimmed;
            var missing = new Stack<string>();
            while (true)
            {
                try
                {
                    RequirePlainDirectory(current);
                    break;
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                string parent = Path.GetDirectoryName(current);
                if (parent == null) throw new DirectoryNotFoundException("Cannot resolve run directory " + full);
                missing.Push(Path.GetFileName(current));
                current = parent;
            }
            for (string parent = Path.GetDirectoryName(current); parent != null; parent = Path.GetDirectoryName(parent))
                RequirePlainDirectory(parent);

            var longPath = new StringBuilder(32768);
            uint length = GetLongPathName(current, longPath, (uint)longPath.Capacity);
            if (length == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
            if (length >= longPath.Capacity) throw new PathTooLongException(current);
            current = longPath.ToString();
            while (missing.Count > 0) current = Path.Combine(current, missing.Pop());
            return current;
        }

        private static void RequirePlainDirectory(string path)
        {
            FileAttributes attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("A run directory cannot use a link or junction: " + path);
            if ((attributes & FileAttributes.Directory) == 0)
                throw new InvalidDataException("A run directory cannot be a file: " + path);
        }

        internal static string ReserveDefault(string parent, string prefix)
        {
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            while (true)
            {
                string folder = Path.Combine(parent, prefix + "-" + stamp + "-" + Guid.NewGuid().ToString("N"));
                if (CreateDirectory(folder, IntPtr.Zero)) return folder;
                int error = Marshal.GetLastWin32Error();
                if (error != 183 && error != 80) throw new Win32Exception(error, "Cannot reserve " + folder);
            }
        }

        internal static void RequireUnclaimed(string folder, string background, string stopFile)
        {
            if (!Directory.Exists(folder)) return;
            string panelStop = Path.Combine(folder, "stop.signal");
            string panelPace = panelStop + ".pace";
            bool panelControls = panelStop.Equals(stopFile, StringComparison.OrdinalIgnoreCase);
            foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
            {
                string name = Path.GetFileName(entry);
                FileAttributes attributes = File.GetAttributes(entry);
                bool input = name.Equals("background.png", StringComparison.OrdinalIgnoreCase) &&
                    entry.Equals(background, StringComparison.OrdinalIgnoreCase);
                // The panel may send its first command while the runner is claiming the directory.
                bool panelSignal = panelControls &&
                    (entry.Equals(panelStop, StringComparison.OrdinalIgnoreCase) ||
                        entry.Equals(panelPace, StringComparison.OrdinalIgnoreCase));
                if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0 &&
                    (input || panelSignal || name.Equals(StateStore.LockFileName, StringComparison.OrdinalIgnoreCase)))
                    continue;
                throw new InvalidDataException("The output folder is already occupied: " + folder +
                    ". Select a new folder or explicitly resume the existing run.");
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateDirectory(string path, IntPtr securityAttributes);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetLongPathName(string path, StringBuilder longPath, uint size);
    }

    internal sealed class ContinuationSource
    {
        internal string Folder;
        internal string Background;
        internal World World;
        internal ProgressRecord Progress;
        internal DateTimeOffset GameClock;
        internal bool ReplacesBackground;

        internal static bool IsFinalStatus(string status)
        {
            return status == "stopped" || status == "complete" || status == "time-limit" || status == "extinct";
        }

        internal string ValidateOutputFolder(string proposed)
        {
            string target = RunDirectory.Normalize(proposed);
            RequireOutsideSource(target);
            if (Directory.Exists(target) || File.Exists(target))
                throw new InvalidDataException("The continuation needs a new output folder.");
            return target;
        }

        internal void RequireOutsideSource(string target)
        {
            string prefix = Folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) +
                Path.DirectorySeparatorChar;
            if (target.Equals(Folder, StringComparison.OrdinalIgnoreCase) ||
                target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The continuation needs an output folder outside the source run.");
        }

        internal static ContinuationSource Load(string folder, string replacement, DateTimeOffset? selectedAt = null)
        {
            folder = RunDirectory.Normalize(folder);
            using (StateStore store = StateStore.OpenCommitted(folder))
            {
                var progress = JsonFiles.Read<ProgressRecord>(Path.Combine(folder, "progress.json"), false);
                if (progress == null)
                    throw new InvalidDataException("The source run's final progress record is missing or corrupt.");
                if (!IsFinalStatus(progress.Status))
                    throw new InvalidDataException(progress.Status == "running" || progress.Status == "starting"
                        ? "The source run is still active." : "The source run did not stop or finish cleanly.");
                World world = store.Load(DateTime.UtcNow, false, false);
                if (!world.ShowActive || world.WidgetSquare < 4 || world.Ticks != progress.Tick ||
                    !Numbers.Nonnegative(progress.GameSeconds) ||
                    Math.Abs(world.ShowSeconds - progress.GameSeconds) > 1e-6 ||
                    world.ShowComplete == (progress.Status == "stopped"))
                    throw new InvalidDataException("The source checkpoint does not match its final progress record.");
                string log = Path.Combine(folder, "show.log.jsonl");
                if (world.ShowLogOffset > 0 && (!File.Exists(log) || new FileInfo(log).Length < world.ShowLogOffset))
                    throw new InvalidDataException("The source replay is shorter than its committed checkpoint.");
                if (world.IsExtinct)
                    throw new InvalidDataException("The source run has no living snakes or viable eggs.");
                DateTimeOffset clock;
                if (!DateTimeOffset.TryParse(progress.GameClockStart, CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out clock))
                    throw new InvalidDataException("The source run has no valid game clock.");

                DateTimeOffset began;
                if (selectedAt.HasValue && (!DateTimeOffset.TryParse(progress.StartedUtc, out began) ||
                    selectedAt.Value <= began)) replacement = null;
                string background = replacement ?? Path.Combine(folder, "show.first-frame.png");
                if (!File.Exists(background))
                    throw new InvalidDataException(replacement == null
                        ? "The source background is missing. Select a replacement in Setup."
                        : "The replacement background does not exist.");
                try
                {
                    using (var image = new Bitmap(background))
                        if ((image.Width + world.WidgetSquare - 1) / world.WidgetSquare != world.Width ||
                            (image.Height + world.WidgetSquare - 1) / world.WidgetSquare != world.Height)
                            throw new InvalidDataException("The background must fit the saved " + world.Width + "×" +
                                world.Height + " grid at " + world.WidgetSquare + " pixels per cell.");
                }
                catch (ArgumentException error) { throw new InvalidDataException("The background image is unreadable.", error); }
                return new ContinuationSource
                {
                    Folder = folder, World = world, Progress = progress, Background = Path.GetFullPath(background),
                    GameClock = clock.AddSeconds(world.ShowSeconds), ReplacesBackground = replacement != null
                };
            }
        }
    }

    internal static class Program
    {
        private static volatile bool stopping;

        [STAThread]
        private static int Main(string[] args)
        {
            return Run(args);
        }

        internal static int Run(string[] args)
        {
            stopping = false;
            string background = null, folder = null, replayExe = null, savedSnakePath = null;
            string stopFile = null, spawn = "edge", sourceFolder = null;
            double seconds = 7200, snapshot = World.StepSeconds, progress = 2, statusEvery = 300, hold = 0.2;
            double pace = 0, fps = 30;
            string ticksPerFrame = "1", encoder = "cpu";
            bool ticksPerFrameSet = false;
            int cast = 89, square = 24;
            uint seed = 20261127;
            bool replay = true, resume = false, validateOnly = false, untilExtinction = false;
            bool probeGpu = false;
            string gpuAdapter = null, simulationDevice = "cpu", verifyBoardFolder = null;
            bool secondsSet = false, castSet = false, squareSet = false, spawnSet = false, snapshotSet = false;
            bool browserBerryAi = false, noWrap = false, preferBerryColors = false, lifelongBond = false;
            bool fallingDamage = false, flashFallLanding = false;
            double vineShrinkRate = 1.0;
            bool vineShrinkRateSet = false;
            bool vineRegeneration = false;
            bool ignoreFullMoonIncubation = false;

            try
            {
                for (int index = 0; index < args.Length; index++)
                {
                    switch (args[index])
                    {
                        case "--background": background = Next(args, ref index); break;
                        case "--folder": folder = Next(args, ref index); break;
                        case "--seconds": seconds = ParseDouble(Next(args, ref index)); secondsSet = true; break;
                        case "--cast": cast = ParseInt(Next(args, ref index)); castSet = true; break;
                        case "--square": square = ParseInt(Next(args, ref index)); squareSet = true; break;
                        case "--seed": seed = ParseUInt(Next(args, ref index)); break;
                        case "--snapshot": snapshot = ParseDouble(Next(args, ref index)); snapshotSet = true; break;
                        case "--per-tick": snapshot = World.StepSeconds; snapshotSet = true; break;
                        case "--progress": progress = ParseDouble(Next(args, ref index)); break;
                        case "--status": statusEvery = ParseDouble(Next(args, ref index)); break;
                        case "--pace": pace = ParseDouble(Next(args, ref index)); break;
                        case "--hold": hold = ParseDouble(Next(args, ref index)); break;
                        case "--fps": fps = ParseDouble(Next(args, ref index)); break;
                        case "--ticks-per-frame": ticksPerFrame = FrameRatio.Parse(Next(args,ref index)).ToString(); ticksPerFrameSet = true; break;
                        case "--encoder": encoder = Next(args,ref index).ToLowerInvariant(); break;
                        case "--replay-exe": replayExe = Next(args, ref index); break;
                        case "--saved-snake": savedSnakePath = Next(args, ref index); break;
                        case "--stop-file": stopFile = Next(args, ref index); break;
                        case "--spawn": spawn = Next(args, ref index).ToLowerInvariant(); spawnSet = true; break;
                        case "--resume": resume = true; break;
                        case "--continue-from": sourceFolder = Next(args, ref index); break;
                        case "--until-extinction": untilExtinction = true; break;
                        case "--browser-berry-ai": browserBerryAi = true; break;
                        case "--no-wrap": noWrap = true; break;
                        case "--prefer-berry-colors": preferBerryColors = true; break;
                        case "--lifelong-bond": lifelongBond = true; break;
                        case "--falling-damage": fallingDamage = true; break;
                        case "--flash-fall-landing": flashFallLanding = true; break;
                        case "--vine-regeneration": vineRegeneration = true; break;
                        case "--ignore-full-moon-incubation": ignoreFullMoonIncubation = true; break;
                        case "--vine-shrink-rate": vineShrinkRate = ParseDouble(Next(args, ref index)); vineShrinkRateSet = true; break;
                        case "--validate-only": validateOnly = true; break;
                        case "--probe-gpu": probeGpu = true; break;
                        case "--gpu-adapter": gpuAdapter = Next(args, ref index); break;
                        case "--verify-board": verifyBoardFolder = Next(args, ref index); break;
                        case "--simulation-device": simulationDevice = Next(args, ref index).ToLowerInvariant(); break;
                        case "--no-replay": replay = false; break;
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

            if (!new[] { "auto", "cpu", "libx264", "nvenc", "amf", "qsv" }.Contains(encoder))
            { Console.Error.WriteLine("Unknown replay encoder: " + encoder); return 2; }
            if (simulationDevice != "cpu" && simulationDevice != "gpu")
            {
                Console.Error.WriteLine("--simulation-device expects cpu or gpu.");
                return 2;
            }
            if (simulationDevice == "gpu") { Console.Error.WriteLine("GPU simulation is unavailable for fractional-tail semantics pending safety and parity validation."); return 1; }
            if (probeGpu && simulationDevice == "gpu")
            {
                Console.Error.WriteLine("--probe-gpu is a diagnostic and cannot be combined with a GPU simulation request.");
                return 2;
            }
            if (verifyBoardFolder != null)
            {
                if (!probeGpu)
                {
                    Console.Error.WriteLine("--verify-board requires --probe-gpu.");
                    return 2;
                }
                try
                {
                    Console.WriteLine(SimulationBoard.VerifyCheckpoint(gpuAdapter ?? SimulationProbe.DefaultAdapter, verifyBoardFolder));
                    return 0;
                }
                catch (EntryPointNotFoundException)
                {
                    Console.Error.WriteLine("Rebuild the GPU bridge with screensaver/gpu/build.ps1 to verify board layers.");
                    return 1;
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine(error.Message);
                    return 1;
                }
            }
            if (probeGpu || simulationDevice == "gpu")
            {
                string report;
                bool success = SimulationProbe.Run(gpuAdapter ?? SimulationProbe.DefaultAdapter, out report);
                (success ? Console.Out : Console.Error).WriteLine(report);
                if (probeGpu) return success ? 0 : 1;
                if (!success) return 1;
                // A successful probe clears the selected adapter for a complete GPU run below.
            }
            if (gpuAdapter != null && !probeGpu && simulationDevice != "gpu")
            {
                Console.Error.WriteLine("--gpu-adapter requires --probe-gpu or --simulation-device gpu.");
                return 2;
            }

            if (spawn != "edge" && spawn != "random")
            {
                Console.Error.WriteLine("Invalid --spawn mode: " + spawn + " (expected edge or random)");
                return 2;
            }
            if (seconds <= 0 || cast < 1 || square < 4 || snapshot <= 0 || progress <= 0 ||
                statusEvery <= 0 || pace < 0 || Double.IsNaN(vineShrinkRate) || Double.IsInfinity(vineShrinkRate) || vineShrinkRate < 0 || hold <= 0 || !FrameRatio.PositiveFinite(fps) || !FrameRatio.PositiveFinite(snapshot))
            {
                Console.Error.WriteLine("Numeric arguments must be positive (and --pace >= 0).");
                return 2;
            }
            if (!browserBerryAi && (noWrap || preferBerryColors || lifelongBond))
            {
                Console.Error.WriteLine("Wrap, berry color preference and lifelong bond require --browser-berry-ai.");
                return 2;
            }
            if (resume && sourceFolder != null)
            {
                Console.Error.WriteLine("--resume and --continue-from are mutually exclusive.");
                return 2;
            }

            if (resume && folder == null)
            {
                Console.Error.WriteLine("--resume requires an explicit --folder.");
                return 2;
            }
            string defaultParent = null;
            try
            {
                if (folder == null) defaultParent = RunDirectory.Normalize(AppDomain.CurrentDomain.BaseDirectory);
                else folder = RunDirectory.Normalize(folder);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("Invalid run destination: " + error.Message);
                return 1;
            }
            replayExe = replayExe ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ShowReplay.exe");

            ContinuationSource continuation = null;
            if (sourceFolder != null)
            {
                try
                {
                    continuation = ContinuationSource.Load(sourceFolder, background);
                    if (folder != null) folder = continuation.ValidateOutputFolder(folder);
                    background = continuation.Background;
                    square = continuation.World.WidgetSquare;
                    cast = continuation.World.ShowCastSize;
                    spawn = continuation.Progress.Spawn;
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine("Cannot continue: " + error.Message);
                    return 1;
                }
            }

            ProgressRecord priorProgress = null;
            Dictionary<string, string> runInfo = null;
            if (resume)
            {
                if (!Directory.Exists(folder))
                {
                    Console.Error.WriteLine("Cannot resume; run folder does not exist: " + folder);
                    return 1;
                }
                priorProgress = JsonFiles.Read<ProgressRecord>(Path.Combine(folder, "progress.json"), false);
                runInfo = ReadRunInfo(Path.Combine(folder, "run-info.txt"));
                string priorSnapshot; double priorCadence;
                if (!snapshotSet && runInfo != null && runInfo.TryGetValue("snapshotSeconds", out priorSnapshot) &&
                    Double.TryParse(priorSnapshot, NumberStyles.Float, CultureInfo.InvariantCulture, out priorCadence) && FrameRatio.PositiveFinite(priorCadence))
                    snapshot = priorCadence;
                string mode;
                untilExtinction |= (priorProgress != null && priorProgress.UntilExtinction) ||
                    (runInfo != null && runInfo.TryGetValue("untilExtinction", out mode) && mode == "true");
                if (background == null)
                {
                    string savedBackground = Path.Combine(folder, "show.first-frame.png");
                    string infoBg;
                    if (File.Exists(savedBackground))
                        background = savedBackground;
                    else if (runInfo != null && runInfo.TryGetValue("background", out infoBg) && File.Exists(infoBg))
                        background = infoBg;
                }
                if (!secondsSet && priorProgress != null && priorProgress.TotalGameSeconds > 0)
                    seconds = priorProgress.TotalGameSeconds;
                if (!squareSet && priorProgress != null && priorProgress.Square >= 4)
                    square = priorProgress.Square;
                if (!spawnSet && priorProgress != null && !String.IsNullOrEmpty(priorProgress.Spawn))
                    spawn = priorProgress.Spawn;
            }

            if (untilExtinction)
            {
                if (continuation == null)
                {
                    if (!castSet) cast = 987;
                    if (!squareSet && (priorProgress == null || priorProgress.Square < 4)) square = 8;
                    if (!spawnSet && (priorProgress == null || String.IsNullOrEmpty(priorProgress.Spawn))) spawn = "random";
                }
                snapshot = World.StepSeconds;
            }
            else if (!resume && continuation == null && savedSnakePath == null)
                savedSnakePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Znake", "Widget", "world.json");

            if (ticksPerFrameSet && snapshot > World.StepSeconds)
            { Console.Error.WriteLine("--ticks-per-frame requires per-tick recording; use --per-tick, not a sparse snapshot interval."); return 2; }
            string defaultName = untilExtinction ? "show-extinction" : "show-89";
            try
            {
                // Older default folders can still supply an input image. They never receive new output.
                background = Path.GetFullPath(background ?? Path.Combine(
                    folder ?? Path.Combine(defaultParent, defaultName), "background.png"));
                if (!String.IsNullOrEmpty(stopFile)) stopFile = Path.GetFullPath(stopFile);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("Invalid background or stop-file path: " + error.Message);
                return 1;
            }
            if (!File.Exists(background))
            {
                Console.Error.WriteLine("No background image at " + background);
                return 1;
            }

            int imageWidth, imageHeight;
            try
            {
                using (var probe = new Bitmap(background))
                {
                    imageWidth = probe.Width;
                    imageHeight = probe.Height;
                }
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("Invalid background image: " + error.Message);
                return 1;
            }

            int gridWidth = (imageWidth + square - 1) / square;
            int gridHeight = (imageHeight + square - 1) / square;
            int freeCells = checked(gridWidth * gridHeight);
            if (!resume && continuation == null)
            {
                if (spawn == "random" && cast > freeCells)
                {
                    Console.Error.WriteLine("Cast " + cast + " exceeds arena free-cell count (" + freeCells + ").");
                    return 1;
                }
                int edgeSlots = 2 * (gridWidth + gridHeight);
                if (spawn == "edge" && cast > edgeSlots)
                {
                    Console.Error.WriteLine("Cast " + cast + " exceeds edge entry slot count (" + edgeSlots + ").");
                    return 1;
                }
            }

            StateStore store;
            try
            {
                if (resume && !File.Exists(Path.Combine(folder, "world.json")))
                    throw new InvalidDataException("No checkpoint found to resume in " + folder);
                if (!resume && folder != null) RunDirectory.RequireUnclaimed(folder, background, stopFile);
                if (continuation != null && folder == null) continuation.RequireOutsideSource(defaultParent);
                if (validateOnly)
                {
                    if (resume) StateStore.ValidateCommitted(folder, DateTime.UtcNow);
                    else if (folder != null) StateStore.ProbeExistingLock(folder);
                    Console.WriteLine("valid grid=" + gridWidth + "x" + gridHeight +
                        " freeCells=" + freeCells + " cast=" + cast + " spawn=" + spawn);
                    return 0;
                }

                if (folder == null)
                {
                    string prefix = continuation != null ? "continued" :
                        untilExtinction ? "show-extinction" : "show";
                    folder = RunDirectory.ReserveDefault(defaultParent, prefix);
                }
                store = StateStore.Open(folder);
                if (store == null)
                    throw new IOException("Another process holds the lock for " + folder);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.Message);
                return 1;
            }

            long totalSteps = untilExtinction ? 0 : Math.Max(1L, (long)Math.Round(seconds / World.StepSeconds));
            seconds = totalSteps * World.StepSeconds;

            string mp4 = Path.Combine(folder, untilExtinction ? "show-extinction.mp4" : "show-89.mp4");
            string replayScript = Path.Combine(folder, "replay.ps1");
            string logPath = Path.Combine(folder, "show.log.jsonl");
            string seriesPath = Path.Combine(folder, "series.jsonl");
            string startedUtc = priorProgress != null && !String.IsNullOrEmpty(priorProgress.StartedUtc)
                ? priorProgress.StartedUtc
                : DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            DateTimeOffset gameClockStart = DateTimeOffset.Now;
            string savedClock = priorProgress == null ? null : priorProgress.GameClockStart;
            if (String.IsNullOrEmpty(savedClock) && runInfo != null)
                runInfo.TryGetValue("gameClockStart", out savedClock);
            DateTimeOffset parsedClock;
            if (DateTimeOffset.TryParse(savedClock, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsedClock))
                gameClockStart = parsedClock;
            if (continuation != null) gameClockStart = continuation.GameClock;

            ConsoleCancelEventHandler cancelHandler = delegate(object sender, ConsoleCancelEventArgs cancel)
            {
                cancel.Cancel = true;
                stopping = true;
            };
            Console.CancelKeyPress += cancelHandler;

            World world = null;
            HashSet<long> initial = null;
            long? savedSnakeId = null;
            string state = "starting";
            long steps = 0;
            double gameSeconds = 0, rate = 0;
            var clock = new Stopwatch();

            bool checkpointCommitted = false;
            using (store)
            {
                try
                {
                    if (!resume) RunDirectory.RequireUnclaimed(folder, background, stopFile);
                    Console.WriteLine("run folder " + folder);

                    using (var source = new Bitmap(background))
                    {
                        ColorGrid grid = Sample(source, square);
                        var settings = new SaverSettings { TimeScale = 1 };
                        if (resume)
                        {
                            world = store.Load(DateTime.UtcNow, false, false);
                            if (store.LoadedLegacyRules) throw new InvalidDataException("Old-rule recordings are historical. Use --continue-from with a new output folder to migrate fractional length.");
                            if (world == null)
                            {
                                Console.Error.WriteLine("No checkpoint found to resume in " + folder);
                                return 1;
                            }
                            if (untilExtinction && !world.ShowUntilExtinction)
                                throw new InvalidDataException("This checkpoint belongs to a timed show.");
                            untilExtinction = world.ShowUntilExtinction;
                            if (untilExtinction)
                            {
                                if (world.ShowLogOffset == 0 || String.IsNullOrEmpty(savedClock))
                                    throw new InvalidDataException("The extinction checkpoint is missing its log offset or game clock.");
                                seconds = 0;
                                totalSteps = 0;
                                mp4 = Path.Combine(folder, "show-extinction.mp4");
                            }
                            if (world.WidgetSquare > 0 && world.WidgetSquare != square)
                            {
                                square = world.WidgetSquare;
                                grid = Sample(source, square);
                            }
                            if (grid.Width != world.Width || grid.Height != world.Height)
                                throw new InvalidDataException("The background does not match the checkpoint's grid.");
                            seed = world.ShowSeed;
                            cast = world.ShowCastSize;
                            steps = (long)Math.Round(world.ShowSeconds / World.StepSeconds);
                            gameSeconds = world.ShowSeconds;
                            if (world.ShowComplete && !world.IsExtinct &&
                                (untilExtinction || (world.ShowMoves < world.ShowGoal && steps < totalSteps)))
                            {
                                world.ShowComplete = false;
                            }
                            savedSnakeId = priorProgress != null && priorProgress.SavedSnakeId.HasValue
                                ? priorProgress.SavedSnakeId
                                : FindResidentId(world);
                        }
                        else
                        {
                            Snake savedSnake = null;
                            if (continuation == null)
                            {
                                world = new World(grid.Width, grid.Height, seed, settings.BirthOverrides(), square);
                                savedSnake = LoadSavedSnake(savedSnakePath);
                                if (savedSnake != null) AdoptSavedSnake(world, savedSnake);
                                world.StartShow(cast, true, spawn == "random", untilExtinction);
                                EnsureDistinctGenomes(world);
                                savedSnakeId = FindResidentId(world);
                            }
                            else
                            {
                                world = continuation.World;
                                world.SourceRunFolder = continuation.Folder;
                                world.SourceRunTick = world.Ticks;
                                world.ShowSeconds = 0;
                                world.ShowMoves = 0;
                                world.ShowComplete = false;
                                world.ShowLogOffset = 0;
                                world.ShowNoRespawn = true;
                                world.ShowUntilExtinction = untilExtinction;
                                world.ShowGoal = untilExtinction ? 0 : World.ShowTarget;
                                seed = world.ShowSeed;
                                savedSnakeId = continuation.Progress.SavedSnakeId;
                            }
                            world.BrowserBerryRules = browserBerryAi ? new BrowserBerryOptions
                            {
                                Walls = noWrap, PreferBerryColors = preferBerryColors, LifelongBond = lifelongBond
                            } : null;
                            world.FallingDamage = fallingDamage;
                            world.FlashFallLanding = flashFallLanding;
                            world.VineRegeneration = vineRegeneration;
                            world.IgnoreFullMoonIncubation = ignoreFullMoonIncubation;

                            Console.WriteLine("background " + background + " " + source.Width + "x" + source.Height);
                            Console.WriteLine("grid " + grid.Width + "x" + grid.Height + " square " + square +
                                " cast " + world.Snakes.Count + " seed " + seed + " spawn " + spawn);
                            if (savedSnakePath != null)
                                Console.WriteLine("saved snake " + (savedSnake == null ? "not found at " + savedSnakePath :
                                    "id " + savedSnake.Id + " adopted as resident"));
                            Console.WriteLine("game clock " + gameClockStart.ToString("o", CultureInfo.InvariantCulture) +
                                (untilExtinction ? " until extinction" : " duration " + Format(seconds) + " steps " + totalSteps) +
                                " pace " + (pace > 0 ? pace.ToString("0.###", CultureInfo.InvariantCulture) + "x" : "unlimited"));
                        }

                        // Explicit CLI input wins. Otherwise Resume/Continue inherit the persisted
                        // effective rate; legacy checkpoints without the field keep the historical 1.0 default.
                        if ((resume || continuation != null) && !vineShrinkRateSet)
                            vineShrinkRate = world.VineShrinkRate ?? 1.0;
                        world.VineShrinkRate = vineShrinkRate;

                        if (!resume)
                        {
                            WriteRunInfo(folder, background, seconds, totalSteps, gameClockStart, cast,
                                seed, square, grid.Width, grid.Height, snapshot, progress, statusEvery, pace,
                                spawn, savedSnakePath, world);
                            WriteScripts(folder, replayExe, mp4, background, seconds, cast, square, seed, snapshot, progress,
                                statusEvery, pace, spawn, hold, fps, savedSnakePath, world, ticksPerFrame, encoder);
                        }

                        initial = new HashSet<long>(world.ShowFounders ??
                            world.Snakes.Where(snake => snake.Id <= cast).Select(snake => snake.Id).ToList());
                        double lastNight = Daylight.NightAt(gameClockStart.AddSeconds(gameSeconds), null, null);
                        using (ShowLog log = ShowLog.Open(folder, snapshot,
                            appendCompletion: untilExtinction || (resume && !world.ShowComplete),
                            checkpointOffset: world.ShowLogOffset))
                        {
                            if (!resume || log.StartedNew)
                            {
                                log.Start(world, settings, new Rectangle(0, 0, source.Width, source.Height),
                                    source, Point.Empty, seconds);
                                log.Record(world, 0, true, lastNight);
                            }

                            state = world.IsExtinct ? "extinct" : "running";
                            SaveCheckpoint(store, world, log);
                            checkpointCommitted = true;
                            WriteProgress(folder, state, startedUtc, gameClockStart, gameSeconds, 0, seconds,
                                totalSteps, steps, pace, rate, square, spawn, world, initial, savedSnakeId,
                                seed, background, logPath, mp4, replayScript, stopFile);
                            AppendSeries(seriesPath, gameSeconds, 0, steps, world, initial, savedSnakeId);
                            WriteStatus(folder, state, 0, gameSeconds, seconds, world, cast, CountOriginal(world, initial), rate);
                            clock.Start();
                            long startingSteps = steps;
                            double paceOrigin = 0;
                            string controlFile = String.IsNullOrEmpty(stopFile) ? null : stopFile + ".pace";
                            bool paused = false;
                            double nextProgress = 0, nextStatus = 0;

                            GpuSimulation.Device gpuDevice = null;
                            GpuSimulation.GpuBuffer snakeBuf = null, cellBuf = null, fieldRawBuf = null,
                                fieldPrevBuf = null, fruitBuf = null, snakeOutBuf = null,
                                cellOutBuf = null, fruitOutBuf = null;
                            string shaderFolder = null;
                            if (simulationDevice == "gpu")
                            {
                                try
                                {
                                    gpuDevice = new GpuSimulation.Device(gpuAdapter ?? SimulationProbe.DefaultAdapter);
                                    shaderFolder = Path.GetFullPath(Path.Combine(
                                        AppDomain.CurrentDomain.BaseDirectory, "..", "..", "screensaver", "gpu"));
                                    int snakeStride = System.Runtime.InteropServices.Marshal.SizeOf(typeof(GpuSnakeCs));
                                    int cellStride = System.Runtime.InteropServices.Marshal.SizeOf(typeof(GpuCellCs));
                                    int snakeOutStride = System.Runtime.InteropServices.Marshal.SizeOf(typeof(GpuSnakeOutCs));
                                    int cellOutStride = System.Runtime.InteropServices.Marshal.SizeOf(typeof(GpuCellOutCs));
                                    int fruitStride = System.Runtime.InteropServices.Marshal.SizeOf(typeof(GpuFruitCs));
                                    int fruitOutStride = System.Runtime.InteropServices.Marshal.SizeOf(typeof(GpuFruitOutCs));
                                    int fieldCells = world.Width * world.Height;
                                    snakeBuf = gpuDevice.CreateGpuBuffer(new byte[world.Snakes.Count * snakeStride],
                                        (uint)snakeStride, GpuSimulation.D3D11_BIND_SHADER_RESOURCE);
                                    cellBuf = gpuDevice.CreateGpuBuffer(new byte[fieldCells * cellStride],
                                        (uint)cellStride, GpuSimulation.D3D11_BIND_SHADER_RESOURCE);
                                    fieldRawBuf = gpuDevice.CreateGpuBuffer(new byte[fieldCells * 3 * 8],
                                        8, GpuSimulation.D3D11_BIND_SHADER_RESOURCE);
                                    fieldPrevBuf = gpuDevice.CreateGpuBuffer(new byte[fieldCells * 3 * 8],
                                        8, GpuSimulation.D3D11_BIND_SHADER_RESOURCE);
                                    fruitBuf = gpuDevice.CreateGpuBuffer(new byte[Math.Max(1, world.Fruits.Count) * fruitStride],
                                        (uint)fruitStride, GpuSimulation.D3D11_BIND_SHADER_RESOURCE);
                                    snakeOutBuf = gpuDevice.CreateGpuBuffer(new byte[world.Snakes.Count * snakeOutStride],
                                        (uint)snakeOutStride, GpuSimulation.D3D11_BIND_UNORDERED_ACCESS);
                                    cellOutBuf = gpuDevice.CreateGpuBuffer(new byte[world.Snakes.Count * cellOutStride],
                                        (uint)cellOutStride, GpuSimulation.D3D11_BIND_UNORDERED_ACCESS);
                                    fruitOutBuf = gpuDevice.CreateGpuBuffer(new byte[world.Snakes.Count * fruitOutStride],
                                        (uint)fruitOutStride, GpuSimulation.D3D11_BIND_UNORDERED_ACCESS);
                                }
                                catch (Exception error)
                                {
                                    Console.Error.WriteLine("GPU init failed, falling back to CPU: " + error.Message);
                                    simulationDevice = "cpu";
                                    gpuDevice = null;
                                }
                            }

                            while (!stopping && state == "running")
                            {
                                if (StopFileExists(stopFile))
                                {
                                    stopping = true;
                                    break;
                                }
                                if (!untilExtinction && steps >= totalSteps)
                                {
                                    state = "time-limit";
                                    break;
                                }

                                string control = ReadPaceControl(controlFile);
                                if (control == "pause")
                                {
                                    if (!paused)
                                    {
                                        paused = true;
                                        SaveCheckpoint(store, world, log);
                                        WriteProgress(folder, "paused", startedUtc, gameClockStart, gameSeconds, clock.Elapsed.TotalSeconds,
                                            seconds, totalSteps, steps, pace, rate, square, spawn, world, initial,
                                            savedSnakeId, seed, background, logPath, mp4, replayScript, stopFile);
                                    }
                                    Thread.Sleep(40);
                                    continue;
                                }
                                double requested;
                                if (Double.TryParse(control, NumberStyles.Float, CultureInfo.InvariantCulture, out requested) &&
                                    requested >= 0 && requested <= 1000 && (paused || requested != pace))
                                {
                                    pace = requested; paused = false;
                                    startingSteps = steps; paceOrigin = clock.Elapsed.TotalSeconds;
                                    WriteProgress(folder, "running", startedUtc, gameClockStart, gameSeconds, paceOrigin,
                                        seconds, totalSteps, steps, pace, rate, square, spawn, world, initial,
                                        savedSnakeId, seed, background, logPath, mp4, replayScript, stopFile);
                                }
                                if (paused) { Thread.Sleep(40); continue; }
                                if (pace > 0)
                                {
                                    double target = paceOrigin + (steps - startingSteps + 1) * World.StepSeconds / pace;
                                    double remaining = target - clock.Elapsed.TotalSeconds;
                                    if (remaining > 0) { Thread.Sleep((int)Math.Min(40, Math.Ceiling(remaining * 1000))); continue; }
                                }

                                int chunk = pace > 0 || controlFile != null ? 1 : 64;
                                for (int index = 0; index < chunk && (untilExtinction || steps < totalSteps); index++)
                                {
                                    steps++;
                                    gameSeconds = steps * World.StepSeconds;
                                    world.ShowSeconds = gameSeconds;
                                    DateTimeOffset now = gameClockStart.AddSeconds(gameSeconds);
                                    lastNight = Daylight.NightAt(now, null, null);

                                    // Snapshot pre-step snake state so CPU movement can be discarded;
                                    // GPU is the authoritative movement backend and moves from pre-step positions.
                                    // LayerOrder / SegmentOpacities / RecentPath must be snapshotted too because
                                    // CPU Advance mutates them in lockstep with Body; restoring only Body leaves
                                    // LayerOrder.Count != Body.Count and crashes HeadLayer / DropTail.
                                    var preStepSnakes = gpuDevice == null ? null : world.Snakes.Select(s => new
                                    {
                                        s.Id,
                                        Body = new List<Cell>(s.Body),
                                        LayerOrder = s.LayerOrder == null ? null : new List<long>(s.LayerOrder),
                                        SegmentOpacities = s.SegmentOpacities == null ? null :
                                            new List<double?>(s.SegmentOpacities),
                                        RecentPath = s.RecentPath == null ? null : new List<Cell>(s.RecentPath),
                                        Heading = s.Heading,
                                        Moves = s.Moves,
                                        LargestLength = s.LargestLength,
                                        Entering = s.Entering,
                                        Genes = s.Genes,
                                        Skin = s.Skin
                                    }).ToList();

                                    world.Step(grid, lastNight, now, null, null);

                                    if (gpuDevice != null)
                                    {
                                        // Restore pre-step state so CPU movement is discarded;
                                        // resurrect snakes killed by CPU movement so GPU can move them.
                                        foreach (var pre in preStepSnakes)
                                        {
                                            var s = world.Snakes.FirstOrDefault(x => x.Id == pre.Id);
                                            if (s == null)
                                            {
                                                // CPU movement killed this snake; resurrect it with pre-step body.
                                                var snake = new Snake(pre.Id, false, pre.Genes, pre.Skin,
                                                    new List<Cell>(pre.Body), pre.Heading);
                                                snake.Moves = pre.Moves;
                                                snake.LargestLength = pre.LargestLength;
                                                snake.Entering = pre.Entering || !pre.Body.All(world.Contains);
                                                if (pre.LayerOrder != null) snake.LayerOrder = new List<long>(pre.LayerOrder);
                                                if (pre.SegmentOpacities != null)
                                                    snake.SegmentOpacities = new List<double?>(pre.SegmentOpacities);
                                                if (pre.RecentPath != null) snake.RecentPath = new List<Cell>(pre.RecentPath);
                                                s = snake;
                                                world.Snakes.Add(s);
                                            }
                                            else
                                            {
                                                s.Body = new List<Cell>(pre.Body);
                                                // Entering must be true if any body cell is outside the grid,
                                                // otherwise ValidSnake fails for entering snakes whose head
                                                // has entered but body is still outside.
                                                s.Entering = pre.Entering || !s.Body.All(world.Contains);
                                                s.LayerOrder = pre.LayerOrder == null ? null : new List<long>(pre.LayerOrder);
                                                s.SegmentOpacities = pre.SegmentOpacities == null ? null :
                                                    new List<double?>(pre.SegmentOpacities);
                                                s.RecentPath = pre.RecentPath == null ? null : new List<Cell>(pre.RecentPath);
                                                s.Heading = pre.Heading;
                                                s.Moves = pre.Moves;
                                                s.LargestLength = pre.LargestLength;
                                            }
                                        }

                                        // GPU authoritative turn: advance movement + fruit consumption on the RTX.
                                        byte[] snakeBytes = GpuWorld.PackSnakes(world.Snakes);
                                        byte[] fieldBytes = GpuWorld.PackField(grid);
                                        byte[] cellBytes = GpuWorld.PackCells(world.Width, world.Height, world.Snakes);
                                        byte[] fruitBytes = GpuWorld.PackFruits(world.Fruits);
                                        snakeBuf.Write(snakeBytes);
                                        cellBuf.Write(cellBytes);
                                        fieldRawBuf.Write(fieldBytes);
                                        fieldPrevBuf.Write(fieldBytes);
                                        fruitBuf.Write(fruitBytes);
                                        double computeMs, readbackMs;
                                        gpuDevice.RunTurn(shaderFolder, snakeBuf, cellBuf, fieldRawBuf,
                                            fieldPrevBuf, fruitBuf, snakeOutBuf, cellOutBuf, fruitOutBuf,
                                            (uint)(world.Width * world.Height), (uint)world.Snakes.Count,
                                            (uint)world.Vines.Count,
                                            (uint)world.Width, (uint)world.Height,
                                            lastNight, world.VineShrinkRate ?? 1.0,
                                            world.RandomState, (uint)world.Fruits.Count,
                                            browserBerryAi ? 1u : 0u, preferBerryColors ? 1u : 0u,
                                            (uint)((world.Snakes.Count + 63) / 64), 1, 1,
                                            out computeMs, out readbackMs);
                                        double readbackUnused, readbackUnused2;
                                        byte[] outBytes = snakeOutBuf.Read(out readbackUnused);
                                        byte[] fruitOutBytes = fruitOutBuf.Read(out readbackUnused2);
                                        GpuWorld.UnpackSnakesOut(outBytes, world.Snakes);
                                        var eatenIndices = new List<uint>();
                                        var antifruitIndices = new List<uint>();
                                        GpuWorld.UnpackFruitOut(fruitOutBytes, world.Fruits, eatenIndices, antifruitIndices);
                                        eatenIndices.Sort();
                                        for (int i = eatenIndices.Count - 1; i >= 0; --i)
                                            world.Fruits.RemoveAt((int)eatenIndices[i]);
                                        world.ShowMoves = world.Snakes.Sum(s => s.Moves);
                                    }

                                    rate = world.ShowMoves / Math.Max(1e-9, gameSeconds);
                                    log.Record(world, rate, false, lastNight);
                                    if (world.ShowComplete)
                                    {
                                        state = world.IsExtinct ? "extinct" : "complete";
                                        break;
                                    }
                                }
                                if (state != "running") break;

                                double wall = clock.Elapsed.TotalSeconds;
                                if (wall >= nextProgress)
                                {
                                    SaveCheckpoint(store, world, log);
                                    WriteProgress(folder, state, startedUtc, gameClockStart, gameSeconds, wall,
                                        seconds, totalSteps, steps, pace, rate, square, spawn, world, initial,
                                        savedSnakeId, seed, background, logPath, mp4, replayScript, stopFile);
                                    AppendSeries(seriesPath, gameSeconds, wall, steps, world, initial, savedSnakeId);
                                    nextProgress = wall + progress;
                                }
                                if (wall >= nextStatus)
                                {
                                    WriteStatus(folder, state, wall, gameSeconds, seconds, world, cast,
                                        CountOriginal(world, initial), rate);
                                    nextStatus = wall + statusEvery;
                                }

                                if (pace == 0) Thread.Sleep(0);
                            }

                            if (stopping && state == "running") state = "stopped";
                            if (state == "time-limit") gameSeconds = seconds;
                            if (untilExtinction && state == "extinct")
                            {
                                seconds = gameSeconds;
                                totalSteps = steps;
                            }
                            double finalWall = clock.Elapsed.TotalSeconds;
                            world.ShowSeconds = gameSeconds;
                            if (state == "stopped")
                                world.ShowComplete = false;
                            else
                                world.ShowComplete = true;

                            if (!untilExtinction) log.Record(world, rate, true, lastNight);
                            SaveCheckpoint(store, world, log);
                            WriteProgress(folder, state, startedUtc, gameClockStart, gameSeconds, finalWall,
                                seconds, totalSteps, steps, pace, rate, square, spawn, world, initial,
                                savedSnakeId, seed, background, logPath, mp4, replayScript, stopFile);
                            AppendSeries(seriesPath, gameSeconds, finalWall, steps, world, initial, savedSnakeId);
                            WriteStatus(folder, state, finalWall, gameSeconds, seconds, world, cast,
                                CountOriginal(world, initial), rate);
                            Console.WriteLine("finished state=" + state + " game=" + Format(gameSeconds) +
                                " wall=" + Format(finalWall) + " moves=" +
                                world.ShowMoves.ToString("N0", CultureInfo.InvariantCulture) +
                                " population=" + world.Snakes.Count);
                        }

                        if (!stopping && replay && File.Exists(replayExe))
                        {
                            Console.WriteLine("rendering replay to " + mp4);
                            var info = new ProcessStartInfo(replayExe,
                                "--log " + Quote(logPath) + " --out " + Quote(mp4) +
                                (snapshot <= World.StepSeconds || untilExtinction ? " --ticks-per-frame " + ticksPerFrame :
                                    " --legacy-speed 1 --hold " + hold.ToString("R", CultureInfo.InvariantCulture)) +
                                " --fps " + fps.ToString("R", CultureInfo.InvariantCulture) + " --encoder " + encoder)
                            {
                                UseShellExecute = false,
                                CreateNoWindow = true
                            };
                            using (Process process = Process.Start(info))
                            {
                                process.WaitForExit();
                                if (process.ExitCode != 0)
                                {
                                    Console.Error.WriteLine("ShowReplay exited with " + process.ExitCode);
                                    return 1;
                                }
                            }
                        }
                        else if (!stopping && replay)
                        {
                            Console.Error.WriteLine("ShowReplay.exe was not found at " + replayExe);
                            return 1;
                        }
                    }
                }
                catch (Exception error)
                {
                    state = "error";
                    Console.Error.WriteLine(error);
                    if (checkpointCommitted)
                    {
                        try
                        {
                            WriteProgress(folder, state, startedUtc, gameClockStart, gameSeconds,
                                clock.Elapsed.TotalSeconds, seconds, totalSteps, steps, pace, rate,
                                square, spawn, world, initial, savedSnakeId, seed, background,
                                logPath, mp4, replayScript, stopFile);
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                    return 1;
                }
                finally
                {
                    Console.CancelKeyPress -= cancelHandler;
                }
            }
            return 0;
        }

        private static void SaveCheckpoint(StateStore store, World world, ShowLog log)
        {
            world.ShowLogOffset = log.CheckpointOffset();
            store.Save(world, DateTime.UtcNow);
        }

        private static string ReadPaceControl(string path)
        {
            if (String.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try { return File.ReadAllText(path).Trim(); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private static bool WaitForStep(Stopwatch clock, double targetSeconds, string stopFile)
        {
            while (!stopping && !StopFileExists(stopFile))
            {
                double remaining = targetSeconds - clock.Elapsed.TotalSeconds;
                if (remaining <= 0) return true;
                Thread.Sleep((int)Math.Min(50, Math.Ceiling(remaining * 1000)));
            }
            return false;
        }

        private static bool StopFileExists(string stopFile)
        {
            return !String.IsNullOrEmpty(stopFile) && File.Exists(stopFile);
        }

        private static long? FindResidentId(World world)
        {
            if (world == null || world.Snakes == null) return null;
            Snake resident = world.Snakes.FirstOrDefault(snake => snake.IsResident);
            return resident == null ? (long?)null : resident.Id;
        }

        private static bool IsSavedSnakeAlive(World world, long? savedSnakeId)
        {
            if (world == null || world.Snakes == null || !savedSnakeId.HasValue) return false;
            return world.Snakes.Any(snake => snake.Id == savedSnakeId.Value);
        }

        private static Dictionary<string, string> ReadRunInfo(string path)
        {
            if (!File.Exists(path)) return null;
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadAllLines(path))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                map[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            return map;
        }

        private static Snake LoadSavedSnake(string path)
        {
            if (String.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            SavedWorld saved = JsonFiles.Read<SavedWorld>(path, false);
            if (saved == null || saved.World == null || saved.World.Snakes == null) return null;
            return saved.World.Snakes.FirstOrDefault(snake => snake.IsResident) ??
                saved.World.Snakes.FirstOrDefault();
        }

        private static void AdoptSavedSnake(World world, Snake saved)
        {
            if (saved.Genes == null || !saved.Genes.IsValid()) return;
            Snake resident = world.Snakes.FirstOrDefault(snake => snake.IsResident);
            if (resident == null) return;
            resident.Genes = saved.Genes.Copy();
            resident.Skin = saved.Skin;
            resident.BirthColor = saved.BirthColor;
            resident.MutatedChannels = saved.MutatedChannels;
            resident.StressColor = saved.StressColor;
            resident.HasStressColor = saved.HasStressColor;
            resident.DriftColor = saved.DriftColor;
            if (saved.Learned != null && saved.Learned.Length == (int)Gene.Count)
                resident.Learned = (double[])saved.Learned.Clone();
        }

        private static void EnsureDistinctGenomes(World world)
        {
            var seen = new List<double[]>();
            var random = new SaverRandom(world.RandomState);
            int rerolled = 0;
            foreach (Snake snake in world.Snakes)
            {
                while (snake.Genes == null ||
                    seen.Any(values => SameGenome(values, snake.Genes.Values)))
                {
                    snake.Genes = Genome.Roll(random, null);
                    rerolled++;
                }
                seen.Add(snake.Genes.Values);
            }
            world.RandomState = random.State;
            if (rerolled > 0)
                Console.WriteLine("rerolled " + rerolled + " duplicate genome(s)");
        }

        private static bool SameGenome(double[] first, double[] second)
        {
            if (first == null || second == null || first.Length != second.Length) return false;
            for (int index = 0; index < first.Length; index++)
                if (first[index] != second[index]) return false;
            return true;
        }

        private static ColorGrid Sample(Bitmap bitmap, int square)
        {
            int width = bitmap.Width, height = bitmap.Height;
            var pixels = new int[checked(width * height)];
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int row = 0; row < height; row++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, row * data.Stride), pixels, row * width, width);
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
            return ColorGrid.Sample(pixels, new Size(width, height), square, Point.Empty);
        }

        private static void WriteProgress(string folder, string state, string startedUtc,
            DateTimeOffset gameClockStart, double gameSeconds, double wallSeconds, double seconds,
            long totalSteps, long steps, double pace, double rate, int square, string spawn,
            World world, HashSet<long> initial, long? savedSnakeId, uint seed, string background,
            string logPath, string mp4, string replayScript, string stopFile)
        {
            double percent = seconds > 0 ? Math.Min(100, Math.Max(0, gameSeconds / seconds * 100)) : 0;
            var record = new ProgressRecord
            {
                Show = Path.GetFileName(folder),
                Status = state,
                SimulationDevice = "CPU",
                UntilExtinction = world.ShowUntilExtinction,
                BrowserBerryRules = world.BrowserBerryRules,
                FallingDamage = world.FallingDamage,
                FlashFallLanding = world.FlashFallLanding,
                SourceFolder = world.SourceRunFolder,
                SourceTick = world.SourceRunTick,
                StopFile = stopFile,
                StartedUtc = startedUtc,
                UpdatedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                GameClockStart = gameClockStart.ToString("o", CultureInfo.InvariantCulture),
                GameSeconds = gameSeconds,
                TotalGameSeconds = seconds,
                WallSeconds = wallSeconds,
                Percent = percent,
                RemainingGameSeconds = Math.Max(0, seconds - gameSeconds),
                Steps = steps,
                TotalSteps = totalSteps,
                Moves = world.ShowMoves,
                MovesPerSecond = rate,
                Population = world.Snakes.Count,
                OriginalAlive = CountOriginal(world, initial),
                Cast = world.ShowCastSize,
                Tick = world.Ticks,
                Seed = seed,
                Pace = pace,
                Square = square,
                Spawn = spawn,
                SavedSnakeId = savedSnakeId,
                SavedSnakeAlive = IsSavedSnakeAlive(world, savedSnakeId),
                Background = Path.GetFileName(background),
                Log = Path.GetFileName(logPath),
                Mp4 = Path.GetFileName(mp4),
                ReplayScript = Path.GetFileName(replayScript)
            };
            WriteJson(Path.Combine(folder, "progress.json"), record);
        }

        private static void AppendSeries(string seriesPath, double gameSeconds, double wallSeconds,
            long steps, World world, HashSet<long> initial, long? savedSnakeId)
        {
            var entry = new SeriesEntry
            {
                Utc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                GameSeconds = gameSeconds,
                WallSeconds = wallSeconds,
                Steps = steps,
                Moves = world.ShowMoves,
                Population = world.Snakes.Count,
                OriginalAlive = CountOriginal(world, initial),
                SavedSnakeAlive = IsSavedSnakeAlive(world, savedSnakeId)
            };
            var serializer = new DataContractJsonSerializer(typeof(SeriesEntry));
            string line;
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, entry);
                line = Encoding.UTF8.GetString(stream.ToArray());
            }
            using (var file = new FileStream(seriesPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            using (var writer = new StreamWriter(file, new UTF8Encoding(false)))
                writer.WriteLine(line);
        }

        private static void WriteStatus(string folder, string state, double wallSeconds,
            double gameSeconds, double seconds, World world, int cast, int originalAlive, double rate)
        {
            string duration = seconds > 0 ? "/" + Format(seconds) + " " +
                (gameSeconds / seconds * 100).ToString("F2", CultureInfo.InvariantCulture) + "%" : " until extinction";
            string line = "[" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + "] game=" +
                Format(gameSeconds) + duration +
                "  wall=" + Format(wallSeconds) + "  moves=" +
                world.ShowMoves.ToString("N0", CultureInfo.InvariantCulture) + "  snakes=" +
                world.Snakes.Count + "/" + cast + "  original=" + originalAlive + "/" + cast +
                "  rate=" + rate.ToString("F1", CultureInfo.InvariantCulture) + "/s  " + state;
            File.AppendAllText(Path.Combine(folder, "status.log"), line + Environment.NewLine,
                new UTF8Encoding(false));
            Console.WriteLine(line);
        }

        private static void WriteRunInfo(string folder, string background, double seconds,
            long totalSteps, DateTimeOffset gameClockStart, int cast, uint seed, int square,
            int width, int height, double snapshot, double progress, double statusEvery, double pace,
            string spawn, string savedSnakePath, World world)
        {
            BrowserBerryOptions browserOptions = world.BrowserBerryRules;
            string[] lines =
            {
                "startedUtc=" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                "gameClockStart=" + gameClockStart.ToString("o", CultureInfo.InvariantCulture),
                "background=" + Path.GetFullPath(background),
                "gameSeconds=" + seconds.ToString(CultureInfo.InvariantCulture),
                "totalSteps=" + totalSteps.ToString(CultureInfo.InvariantCulture),
                "untilExtinction=" + (world.ShowUntilExtinction ? "true" : "false"),
                "cast=" + cast.ToString(CultureInfo.InvariantCulture),
                "seed=" + seed.ToString(CultureInfo.InvariantCulture),
                "square=" + square.ToString(CultureInfo.InvariantCulture),
                "spawn=" + spawn,
                "browserBerryAi=" + (browserOptions == null ? "false" : "true"),
                "wrapEdges=" + (browserOptions != null && !browserOptions.Walls ? "true" : "false"),
                "preferBerryColors=" + (browserOptions != null && browserOptions.PreferBerryColors ? "true" : "false"),
                "lifelongBond=" + (browserOptions != null && browserOptions.LifelongBond ? "true" : "false"),
                "fallingDamage=" + (world.FallingDamage ? "true" : "false"),
                "flashFallLanding=" + (world.FlashFallLanding ? "true" : "false"),
                "vineRegeneration=" + (world.VineRegeneration ? "true" : "false"),
                "ignoreFullMoonIncubation=" + (world.IgnoreFullMoonIncubation ? "true" : "false"),
                "vineShrinkRate=" + (world.VineShrinkRate ?? 1.0).ToString("R", CultureInfo.InvariantCulture),
                "sourceFolder=" + world.SourceRunFolder,
                "sourceTick=" + world.SourceRunTick,
                "grid=" + width.ToString(CultureInfo.InvariantCulture) + "x" +
                    height.ToString(CultureInfo.InvariantCulture),
                "snapshotSeconds=" + snapshot.ToString(CultureInfo.InvariantCulture),
                "progressSeconds=" + progress.ToString(CultureInfo.InvariantCulture),
                "statusSeconds=" + statusEvery.ToString(CultureInfo.InvariantCulture),
                "pace=" + (pace > 0 ? pace.ToString(CultureInfo.InvariantCulture) + "x wall" :
                    "unlimited wall; simulation stays 1x"),
                "savedSnake=" + (String.IsNullOrEmpty(savedSnakePath) ? "(none)" :
                    Path.GetFullPath(savedSnakePath)),
                "executable=" + Path.GetFullPath(typeof(Program).Assembly.Location)
            };
            File.WriteAllLines(Path.Combine(folder, "run-info.txt"), lines, new UTF8Encoding(false));
        }

        private static void WriteScripts(string folder, string replayExe, string mp4, string background, double seconds,
            int cast, int square, uint seed, double snapshot, double progress, double statusEvery,
            double pace, string spawn, double hold, double fps, string savedSnakePath, World world, string ticksPerFrame, string encoder)
        {
            bool untilExtinction = world.ShowUntilExtinction;
            bool resume = untilExtinction || world.SourceRunFolder != null;
            string replay =
                "$ErrorActionPreference = 'Stop'" + Environment.NewLine +
                "$here = Split-Path -Parent $MyInvocation.MyCommand.Path" + Environment.NewLine +
                "& " + QuoteSingle(replayExe) + " --log (Join-Path $here 'show.log.jsonl') " +
                "--out (Join-Path $here '" + Path.GetFileName(mp4) + "') " +
                (snapshot <= World.StepSeconds || untilExtinction ? "--ticks-per-frame " + ticksPerFrame :
                    "--legacy-speed 1 --hold " + hold.ToString("R", CultureInfo.InvariantCulture)) +
                " --fps " + fps.ToString("R", CultureInfo.InvariantCulture) + " --encoder " + encoder + Environment.NewLine +
                "Write-Host ('Wrote ' + (Join-Path $here '" + Path.GetFileName(mp4) + "'))" +
                Environment.NewLine;
            File.WriteAllText(Path.Combine(folder, "replay.ps1"), replay, new UTF8Encoding(false));

            string run =
                "$ErrorActionPreference = 'Stop'" + Environment.NewLine +
                "$here = Split-Path -Parent $MyInvocation.MyCommand.Path" + Environment.NewLine +
                "& " + QuoteSingle(Path.GetFullPath(typeof(Program).Assembly.Location)) +
                (resume ? " --folder $here --resume" + (untilExtinction ? " --until-extinction" : "") :
                    " --background " + QuoteSingle(Path.GetFullPath(background)) +
                    " --seconds " + seconds.ToString(CultureInfo.InvariantCulture)) +
                " --cast " + cast.ToString(CultureInfo.InvariantCulture) +
                " --square " + square.ToString(CultureInfo.InvariantCulture) +
                " --seed " + seed.ToString(CultureInfo.InvariantCulture) +
                " --spawn " + spawn +
                (world.BrowserBerryRules != null && !resume ? world.BrowserBerryRules.Arguments : "") +
                (world.FallingDamage && !resume ? " --falling-damage" : "") +
                (world.FlashFallLanding && !resume ? " --flash-fall-landing" : "") +
                (world.VineRegeneration && !resume ? " --vine-regeneration" : "") +
                (world.IgnoreFullMoonIncubation && !resume ? " --ignore-full-moon-incubation" : "") +
                " --vine-shrink-rate " + (world.VineShrinkRate ?? 1.0).ToString("R", CultureInfo.InvariantCulture) +
                " --snapshot " + snapshot.ToString(CultureInfo.InvariantCulture) +
                " --fps " + fps.ToString("R",CultureInfo.InvariantCulture) + " --encoder " + encoder +
                (snapshot <= World.StepSeconds || untilExtinction ? " --ticks-per-frame " + ticksPerFrame : "") +
                " --progress " + progress.ToString(CultureInfo.InvariantCulture) +
                " --status " + statusEvery.ToString(CultureInfo.InvariantCulture) +
                " --pace " + pace.ToString(CultureInfo.InvariantCulture) +
                (String.IsNullOrEmpty(savedSnakePath) ? "" :
                    " --saved-snake " + QuoteSingle(Path.GetFullPath(savedSnakePath))) +
                Environment.NewLine;
            File.WriteAllText(Path.Combine(folder, "run.ps1"), run, new UTF8Encoding(false));

            string status =
                "$here = Split-Path -Parent $MyInvocation.MyCommand.Path" + Environment.NewLine +
                "if (Test-Path (Join-Path $here 'status.log')) { Get-Content (Join-Path $here 'status.log') -Tail 12 }" +
                Environment.NewLine +
                "if (Test-Path (Join-Path $here 'progress.json')) { Get-Content (Join-Path $here 'progress.json') -Raw }" +
                Environment.NewLine;
            File.WriteAllText(Path.Combine(folder, "status.ps1"), status, new UTF8Encoding(false));
        }

        private static int CountOriginal(World world, HashSet<long> initial)
        {
            var alive = new HashSet<long>(world.Snakes.Select(snake => snake.Id));
            return initial.Count(id => alive.Contains(id));
        }

        private static void WriteJson<T>(string path, T record)
        {
            string temp = path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var serializer = new DataContractJsonSerializer(typeof(T),
                    new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
                serializer.WriteObject(stream, record);
            }
            try
            {
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            catch (IOException)
            {
                File.Copy(temp, path, true);
                File.Delete(temp);
            }
        }

        private static string Format(double seconds)
        {
            var span = TimeSpan.FromSeconds(Math.Max(0, seconds));
            return ((int)span.TotalHours).ToString("00", CultureInfo.InvariantCulture) + ":" +
                span.Minutes.ToString("00", CultureInfo.InvariantCulture) + ":" +
                span.Seconds.ToString("00", CultureInfo.InvariantCulture);
        }

        private static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static string QuoteSingle(string value)
        {
            return "'" + value.Replace("'", "''") + "'";
        }

        private static string Next(string[] args, ref int index)
        {
            if (index + 1 >= args.Length) throw new ArgumentException("Missing value after " + args[index]);
            return args[++index];
        }

        private static int ParseInt(string value)
        {
            return Int32.Parse(value, CultureInfo.InvariantCulture);
        }

        private static uint ParseUInt(string value)
        {
            return UInt32.Parse(value, CultureInfo.InvariantCulture);
        }

        private static double ParseDouble(string value)
        {
            return Double.Parse(value, CultureInfo.InvariantCulture);
        }
    }
}
