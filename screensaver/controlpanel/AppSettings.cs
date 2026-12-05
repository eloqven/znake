using System;
using System.IO;
using System.Runtime.Serialization;

namespace Znake.ControlPanel
{
    [DataContract]
    internal sealed class SetupConfig
    {
        [DataMember(Name = "backgroundPath")] public string BackgroundPath = "";
        [DataMember(Name = "backgroundSelectedUtc", EmitDefaultValue = false)] public string BackgroundSelectedUtc;
        [DataMember(Name = "square")] public int Square = 8;
        [DataMember(Name = "cast")] public int Cast = 89;
        [DataMember(Name = "seed")] public uint Seed = 20261127;
        [DataMember(Name = "savedSnakePath")] public string SavedSnakePath = "";
        [DataMember(Name = "durationSeconds")] public double DurationSeconds = 7200;
        [DataMember(Name = "previewRefreshTicks")] public int PreviewRefreshTicks = 5;
        [DataMember(Name = "pace")] public double Pace = 0;
        [DataMember(Name = "simulationDevice", EmitDefaultValue = false)] public string SimulationDevice;
        [DataMember(Name = "spawnMode")] public string SpawnMode = "edge";
        [DataMember(Name = "browserBerryAi", EmitDefaultValue = false)] public BrowserBerryOptions BrowserBerryRules;
        [DataMember(Name = "fallingDamage", EmitDefaultValue = false)] public bool FallingDamage;
        [DataMember(Name = "flashFallLanding", EmitDefaultValue = false)] public bool FlashFallLanding;
        [DataMember(Name = "vineRegeneration", EmitDefaultValue = false)] public bool VineRegeneration;
        [DataMember(Name = "ignoreFullMoonIncubation", EmitDefaultValue = false)] public bool IgnoreFullMoonIncubation;
        [DataMember(Name = "vineShrinkRate")] public double VineShrinkRate = 1.0;
        [DataMember(Name = "outputRoot")] public string OutputRoot = "";

        [OnDeserializing]
        private void BeforeRead(StreamingContext context) { DurationSeconds = 7200; VineShrinkRate = 1.0; }

        public SetupConfig Clone()
        {
            return new SetupConfig
            {
                BackgroundPath = BackgroundPath,
                BackgroundSelectedUtc = BackgroundSelectedUtc,
                Square = Square,
                Cast = Cast,
                Seed = Seed,
                SavedSnakePath = SavedSnakePath,
                DurationSeconds = DurationSeconds,
                PreviewRefreshTicks = PreviewRefreshTicks,
                Pace = Pace,
                SimulationDevice = SimulationDevice,
                SpawnMode = SpawnMode,
                BrowserBerryRules = BrowserBerryRules == null ? null : new BrowserBerryOptions
                {
                    Walls = BrowserBerryRules.Walls,
                    PreferBerryColors = BrowserBerryRules.PreferBerryColors,
                    LifelongBond = BrowserBerryRules.LifelongBond
                },
                FallingDamage = FallingDamage,
                FlashFallLanding = FlashFallLanding,
                VineShrinkRate = VineShrinkRate,
                VineRegeneration = VineRegeneration,
                IgnoreFullMoonIncubation = IgnoreFullMoonIncubation,
                OutputRoot = OutputRoot
            };
        }

        public static SetupConfig CreateDefault()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return new SetupConfig
            {
                BackgroundPath = "",
                Square = 8,
                Cast = 89,
                Seed = 20261127,
                SavedSnakePath = Path.Combine(local, "Znake", "Widget", "world.json"),
                DurationSeconds = 7200,
                PreviewRefreshTicks = 5,
                Pace = 0,
                SpawnMode = "edge",
                OutputRoot = Path.Combine(local, "Znake", "Shows")
            };
        }

        public void NormalizeDefaults()
        {
            SetupConfig defaults = CreateDefault();
            if (Square != 5 && Square != 8 && Square != 13 && Square != 21 && Square != 34 && Square != 55) Square = 8;
            if (Cast < 1) Cast = 89;
            if (Double.IsNaN(DurationSeconds) || Double.IsInfinity(DurationSeconds) || DurationSeconds < 0) DurationSeconds = 7200;
            if (PreviewRefreshTicks <= 0) PreviewRefreshTicks = 5;
            if (Pace < 0) Pace = 0;
            if (SpawnMode != "edge" && SpawnMode != "random") SpawnMode = "edge";
            if (Double.IsNaN(VineShrinkRate) || Double.IsInfinity(VineShrinkRate) || VineShrinkRate < 0) VineShrinkRate = 1.0;
            if (String.IsNullOrWhiteSpace(SavedSnakePath)) SavedSnakePath = defaults.SavedSnakePath;
            if (String.IsNullOrWhiteSpace(OutputRoot)) OutputRoot = defaults.OutputRoot;
            if (BackgroundPath == null) BackgroundPath = "";
        }
    }

    [DataContract]
    internal sealed class AppSettings
    {
        internal const int MinUiZoomPercent = 100;
        internal const int MaxUiZoomPercent = 550;

        [DataMember(Name = "setup")] public SetupConfig Setup = SetupConfig.CreateDefault();
        [DataMember(Name = "theme")] public string Theme = "dark";
        [DataMember(Name = "uiZoomPercent")] public int UiZoomPercent = MinUiZoomPercent;
        [DataMember(Name = "showLiveGrid")] public bool ShowLiveGrid = true;
        [DataMember(Name = "showVisionOverlay")] public bool ShowVisionOverlay = true;
        [DataMember(Name = "showStatusTail")] public bool ShowStatusTail = false;
        [DataMember(Name = "showSnakes")] public bool ShowSnakes = true;
        [DataMember(Name = "showFruits")] public bool ShowFruits = true;
        [DataMember(Name = "showVines")] public bool ShowVines = true;
        [DataMember(Name = "snakesOpacity")] public double SnakesOpacity = 1.0;
        [DataMember(Name = "fruitsOpacity")] public double FruitsOpacity = 1.0;
        [DataMember(Name = "vinesOpacity")] public double VinesOpacity = 0.7;
        [DataMember(Name = "visionOpacity")] public double VisionOpacity = 0.65;
        [DataMember(Name = "useGpuPreview")] public bool UseGpuPreview = true;
        [DataMember(Name = "renderFps")] public double RenderFps = 30.0;
        [DataMember(Name = "playbackSpeed", EmitDefaultValue = false)] public double PlaybackSpeed;
        [DataMember(Name = "ticksPerFrame")] public string TicksPerFrame = "1";
        [DataMember(Name = "renderTimelineVersion")] public int RenderTimelineVersion = 2;
        [DataMember(Name = "burnVisionOverlay")] public bool BurnVisionOverlay = true;
        [DataMember(Name = "burnBabyVisionOverlay", EmitDefaultValue = false)] public bool BurnBabyVisionOverlay = false;
        [DataMember(Name = "statsBackground")] public bool StatsBackground;
        [DataMember(Name = "statsBackgroundOpacity")] public int StatsBackgroundOpacity = 67;
        [OnDeserializing] private void BeforeRead(StreamingContext context) { StatsBackgroundOpacity = 67; }
        [DataMember(Name = "encoderMode")] public string EncoderMode = "cpu";
        [DataMember(Name = "runnerExeOverride")] public string RunnerExeOverride = "";
        [DataMember(Name = "replayExeOverride")] public string ReplayExeOverride = "";

        public static string DefaultDataRoot()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Znake", "ControlPanel");
        }

        public static AppSettings Load(string root)
        {
            string path = Path.Combine(root, "settings.json");
            string backup = Path.Combine(root, "settings.previous.json");
            AppSettings loaded = JsonFiles.Read<AppSettings>(path, false) ??
                JsonFiles.Read<AppSettings>(backup, false) ??
                new AppSettings();
            if (loaded.Setup == null) loaded.Setup = SetupConfig.CreateDefault();
            loaded.Setup.NormalizeDefaults();
            // Legacy settings intentionally migrate to the new user-requested defaults, not old speed semantics.
            if (loaded.RenderTimelineVersion < 2) { loaded.RenderFps = 30; loaded.TicksPerFrame = "1"; loaded.PlaybackSpeed = 0; loaded.RenderTimelineVersion = 2; }
            if (!FrameRatio.PositiveFinite(loaded.RenderFps)) loaded.RenderFps = 30;
            try { loaded.TicksPerFrame = FrameRatio.Parse(loaded.TicksPerFrame).ToString(); }
            catch (Exception) { loaded.TicksPerFrame = "1"; }
            if (String.IsNullOrWhiteSpace(loaded.EncoderMode)) loaded.EncoderMode = "cpu";
            if (String.IsNullOrWhiteSpace(loaded.Theme)) loaded.Theme = "dark";
            loaded.UiZoomPercent = NormalizeUiZoom(loaded.UiZoomPercent);
            loaded.StatsBackgroundOpacity = Math.Max(0,Math.Min(100,loaded.StatsBackgroundOpacity));
            return loaded;
        }

        internal static int NormalizeUiZoom(int percent)
        {
            return Math.Max(MinUiZoomPercent, Math.Min(MaxUiZoomPercent, percent));
        }

        public void Save(string root)
        {
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, "settings.json");
            string backup = File.Exists(path) ? Path.Combine(root, "settings.previous.json") : null;
            JsonFiles.Write(path, backup, this, false);
        }

        public string ResolveRunnerExe()
        {
            if (!String.IsNullOrWhiteSpace(RunnerExeOverride) && File.Exists(RunnerExeOverride))
                return RunnerExeOverride;
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ZnakeHeadless.exe");
        }

        public string ResolveReplayExe()
        {
            if (!String.IsNullOrWhiteSpace(ReplayExeOverride) && File.Exists(ReplayExeOverride))
                return ReplayExeOverride;
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ShowReplay.exe");
        }
    }
}
