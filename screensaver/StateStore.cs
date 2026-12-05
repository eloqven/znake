#define TRACE
﻿using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Xml;
using System.Threading;
using System.Threading.Tasks;

namespace Znake
{
    [DataContract]
    internal sealed class SaverSettings
    {
        [DataMember(Name = "debug")] public bool Debug = true;
        [DataMember(Name = "browserSkin", EmitDefaultValue = false)] public bool BrowserSkin;
        [DataMember(Name = "browserBerryAi", EmitDefaultValue = false)] public bool BrowserBerryAi;
        [DataMember(Name = "lifelongBond", EmitDefaultValue = false)] public bool LifelongBond;
        [DataMember(Name = "babyVision", EmitDefaultValue = false)] public bool BabyVision;
        [DataMember(Name = "fallingDamage", EmitDefaultValue = false)] public bool FallingDamage;
        [DataMember(Name = "flashFallLanding", EmitDefaultValue = false)] public bool FlashFallLanding;
        [DataMember(Name = "timeScale", EmitDefaultValue = false)] public double? TimeScale;
        [DataMember(Name = "vineShrinkRate", EmitDefaultValue = false)] public double? VineShrinkRate;
        [DataMember(Name = "vineRegeneration", EmitDefaultValue = false)] public bool VineRegeneration;
        [DataMember(Name = "latitude", EmitDefaultValue = false)] public double? Latitude;
        [DataMember(Name = "longitude", EmitDefaultValue = false)] public double? Longitude;
        [DataMember(Name = "genes")] public Dictionary<string, double> Genes = new Dictionary<string, double>();

        [OnDeserializing]
        private void Defaults(StreamingContext context)
        {
            Debug = true;
            Genes = new Dictionary<string, double>();
        }

        [OnDeserialized]
        private void RetireVisionary(StreamingContext context)
        {
            if (Genes == null) return;
            foreach (string key in Genes.Keys.Where(key => key.Equals("Visionary", StringComparison.OrdinalIgnoreCase)).ToArray())
                Genes.Remove(key);
        }

        public static SaverSettings Load(string root)
        {
            string path = Path.Combine(root, "settings.json");
            string backup = Path.Combine(root, "settings.previous.json");
            SaverSettings settings = JsonFiles.Read<SaverSettings>(path, true);
            if (settings != null && settings.IsValid()) return settings;
            SaverSettings previous = JsonFiles.Read<SaverSettings>(backup, true);
            if (previous != null && previous.IsValid()) return previous;
            if (File.Exists(path) || File.Exists(backup))
                throw new InvalidDataException("The settings file is invalid.");
            return new SaverSettings();
        }

        public void Save(string root)
        {
            if (!IsValid())
                throw new InvalidDataException("Provide valid coordinates and gene values.");
            string path = Path.Combine(root, "settings.json");
            SaverSettings previous = JsonFiles.Read<SaverSettings>(path, true);
            JsonFiles.Write(path, previous != null && previous.IsValid()
                ? Path.Combine(root, "settings.previous.json") : null, this, true);
        }

        public IDictionary<Gene, double> BirthOverrides()
        {
            return Genes.ToDictionary(entry => (Gene)Enum.Parse(typeof(Gene), entry.Key, true), entry => entry.Value);
        }

        private bool IsValid()
        {
            if (TimeScale.HasValue && !Numbers.Nonnegative(TimeScale.Value)) return false;
            if (VineShrinkRate.HasValue && !Numbers.Nonnegative(VineShrinkRate.Value)) return false;
            if (Latitude.HasValue != Longitude.HasValue) return false;
            if (Latitude.HasValue && !(Latitude.Value >= -90 && Latitude.Value <= 90 &&
                Longitude.Value >= -180 && Longitude.Value <= 180)) return false;
            if (Genes == null) return false;
            var seen = new HashSet<Gene>();
            foreach (var entry in Genes)
            {
                Gene key;
                if (!Enum.TryParse(entry.Key, true, out key) ||
                    !String.Equals(key.ToString(), entry.Key, StringComparison.OrdinalIgnoreCase) ||
                    !Genome.IsValid(key, entry.Value) || !seen.Add(key))
                    return false;
            }
            return true;
        }
    }

    internal sealed class StateStore : IDisposable
    {
        private const int Version = 3;
        internal const string LockFileName = "world.lock";
        internal const string RecoveryFileName = "world.recovery.json";
        private readonly string path;
        private readonly string backup;
        private readonly string recovery;
        private readonly FileStream owner;
        private bool latestValid;
        private long lastSaveStamp;
        private World checkpointWorld;
        private long checkpointTick;

        private StateStore(string root, FileStream owner)
        {
            Folder = root;
            path = Path.Combine(root, "world.json");
            backup = Path.Combine(root, "world.previous.json");
            recovery = Path.Combine(root, RecoveryFileName);
            this.owner = owner;
        }

        public string Folder { get; private set; }
        internal bool LoadedLegacyRules { get; private set; }

        public static StateStore Open(string root)
        {
            Directory.CreateDirectory(root);
            FileStream owner;
            try { owner = new FileStream(Path.Combine(root, LockFileName), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { return null; }
            return new StateStore(root, owner);
        }

        public World Load(DateTime now)
        {
            return Load(now, true);
        }

        public World Load(DateTime now, bool allowBackupFallback)
        {
            return Load(now, allowBackupFallback, true);
        }

        internal static StateStore OpenCommitted(string root)
        {
            return OpenCheckpointReader(root, true);
        }

        internal static void ValidateCommitted(string root, DateTime now)
        {
            using (StateStore store = OpenCheckpointReader(root, false))
                store.Load(now, false, false);
        }

        private static StateStore OpenCheckpointReader(string root, bool requireLock)
        {
            if (!File.Exists(Path.Combine(root, "world.json")))
                throw new InvalidDataException("The source run has no committed checkpoint.");
            try
            {
                return new StateStore(root, OpenExistingLock(root));
            }
            catch (FileNotFoundException)
            {
                // A copied checkpoint may have no lock yet. Validation reads an atomic file
                // without claiming a write lease or creating any files in the copied profile.
                if (!requireLock) return new StateStore(root, null);
                throw new InvalidDataException("The source run is missing its checkpoint lock file.");
            }
            catch (IOException)
            {
                throw new IOException("The source checkpoint is locked by another process.");
            }
        }

        private static FileStream OpenExistingLock(string root)
        {
            return new FileStream(Path.Combine(root, LockFileName), FileMode.Open, FileAccess.Read, FileShare.None);
        }

        internal static void ProbeExistingLock(string root)
        {
            try { using (OpenExistingLock(root)) { } }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }

        internal World Load(DateTime now, bool allowBackupFallback, bool fadeImprints)
        {
            return Load(now, allowBackupFallback, fadeImprints, false);
        }

        // Recorded runs continue to require their committed checkpoint and replay offset.
        internal World LoadOverlay(DateTime now, bool fadeImprints = true)
        {
            return Load(now, true, fadeImprints, true);
        }

        private World Load(DateTime now, bool allowBackupFallback, bool fadeImprints, bool allowRecovery)
        {
            checkpointWorld = null;
            Checkpoint latest = ReadValid(path);
            latestValid = latest != null;
            if (!allowBackupFallback && !latestValid)
                throw new InvalidDataException("No complete Znake checkpoint could be read.");

            Checkpoint previous = !latestValid || allowRecovery ? ReadValid(backup) : null;
            Checkpoint loaded = latest ?? previous;
            if (allowRecovery)
            {
                RememberSaveStamp(previous);
                Checkpoint emergency = ReadValid(recovery);
                RememberSaveStamp(emergency);
                if (emergency != null && emergency.Version == Version &&
                    IsNewerThan(emergency, latest) && IsNewerThan(emergency, previous))
                    loaded = emergency;
                if (latestValid && previous != null && latest.SavedUtcTicks < previous.SavedUtcTicks)
                    latestValid = false;
            }
            if (loaded == null)
            {
                if (File.Exists(path) || File.Exists(backup) || (allowRecovery && File.Exists(recovery)))
                    throw new InvalidDataException("No complete Znake checkpoint could be read.");
                return null;
            }

            LoadedLegacyRules = loaded.Version == 1;
            if (LoadedLegacyRules)
            {
                foreach (Snake snake in loaded.World.Snakes) snake.MigrateLegacyTail();
            }
            if (loaded.Version != Version)
            {
                foreach (Snake snake in loaded.World.Snakes) snake.UpgradeTailArithmetic();
                loaded.Version = Version;
                if (!Valid(loaded)) throw new InvalidDataException("Tail migration did not produce a valid world; original checkpoint is unchanged.");
            }
            if (fadeImprints && !loaded.World.ShowUntilExtinction)
                loaded.World.FadeImprints(Math.Max(0, (now.Ticks - loaded.SavedUtcTicks) / (double)TimeSpan.TicksPerSecond));
            RememberSaveStamp(loaded);
            RememberSaveStamp(latest);
            checkpointWorld = loaded.World;
            checkpointTick = loaded.World.Ticks;
            return loaded.World;
        }

        private static Checkpoint ReadValid(string file)
        {
            try
            {
                Checkpoint data = JsonFiles.Read<Checkpoint>(file, false);
                return data != null && Valid(data) ? data : null;
            }
            catch (UnauthorizedAccessException) { return null; }
        }

        private static bool IsNewerThan(Checkpoint emergency, Checkpoint committed)
        {
            return committed == null || (emergency.SavedUtcTicks > committed.SavedUtcTicks &&
                (emergency.World.ShowSeed != committed.World.ShowSeed || emergency.World.Ticks >= committed.World.Ticks));
        }

        private void RememberSaveStamp(Checkpoint saved)
        {
            if (saved != null) lastSaveStamp = Math.Max(lastSaveStamp, saved.SavedUtcTicks);
        }

        internal bool HasCheckpointFor(World world)
        {
            return world != null && Object.ReferenceEquals(world, checkpointWorld) && world.Ticks == checkpointTick;
        }

        private Checkpoint NextCheckpoint(World world, DateTime now)
        {
            long stamp = Math.Max(now.Ticks, Math.Min(DateTime.MaxValue.Ticks, lastSaveStamp + 1));
            var next = new Checkpoint { Version = Version, SavedUtcTicks = stamp, World = world };
            if (!Valid(next)) throw new InvalidDataException("The world could not be saved.");
            return next;
        }

        public void Save(World world, DateTime now)
        {
            var next = NextCheckpoint(world, now);
            JsonFiles.Write(path, latestValid ? backup : null, next, false);
            latestValid = true;
            RememberSaveStamp(next);
            checkpointWorld = world;
            checkpointTick = world.Ticks;
        }

        internal void SaveNewOverlayWorld(World world, DateTime now)
        {
            // A new show supersedes old recovery even if the system clock moved backward.
            RememberSaveStamp(ReadValid(recovery));
            Save(world, now);
        }

        internal static bool TryCheckpoint(Action write, out string failure)
        {
            try { write(); failure = null; return true; }
            catch (IOException error) { failure = error.Message; }
            catch (InvalidDataException error) { failure = error.Message; }
            catch (UnauthorizedAccessException error) { failure = error.Message; }
            catch (SerializationException error) { failure = error.Message; }
            return false;
        }

        internal Task<bool> SaveForDismissal(World world)
        {
            // The close path can time out. Keep the profile lease until the background
            // write finishes even if its window and StateStore have been disposed.
            var handle = owner.SafeFileHandle;
            bool retained = false;
            handle.DangerousAddRef(ref retained);
            try
            {
                return Task.Factory.StartNew(() =>
                {
                    try
                    {
                        string primaryFailure;
                        if (TryCheckpoint(() => Save(world, DateTime.UtcNow), out primaryFailure)) return true;

                        string recoveryFailure;
                        if (TryCheckpoint(() =>
                        {
                            var next = NextCheckpoint(world, DateTime.UtcNow);
                            JsonFiles.Write(recovery, null, next, false);
                        }, out recoveryFailure))
                        {
                            Trace.TraceWarning("Primary checkpoint failed ({0}). Saved the world to {1}.",
                                primaryFailure, recovery);
                            return true;
                        }
                        Trace.TraceError("World dismissal save failed. Primary: {0}. Recovery: {1}.",
                            primaryFailure, recoveryFailure);
                        return false;
                    }
                    finally { handle.DangerousRelease(); }
                }, CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
            }
            catch
            {
                if (retained) handle.DangerousRelease();
                throw;
            }
        }

        private static bool Valid(Checkpoint data)
        {
            World world = data.World;
            if ((data.Version != Version && data.Version != 2 && data.Version != 1) || data.SavedUtcTicks <= 0 || data.SavedUtcTicks > DateTime.MaxValue.Ticks ||
                world == null || world.Width <= 0 || world.Height <= 0 || world.Ticks < 0 || world.NextId < 2 ||
                world.NextLayerOrder < 0 || world.ShowMoves < 0 || world.ShowCastSize < 0 ||
                world.ShowLogOffset < 0 || !Numbers.Nonnegative(world.ShowSeconds) ||
                (world.ShowComplete && !world.ShowActive) ||
                (world.ShowUntilExtinction
                    ? !world.ShowActive || !world.ShowNoRespawn || world.ShowGoal != 0 || world.ShowLogOffset < 0
                    : world.ShowActive && world.ShowGoal < 1) ||
                !Numbers.Nonnegative(world.GeneEditStep) ||
                (world.VineShrinkRate.HasValue && !Numbers.Nonnegative(world.VineShrinkRate.Value)) ||
                world.Snakes == null || world.Vines == null || world.Fruits == null || world.Imprints == null)
                return false;

            var ids = new HashSet<long>();
            if (world.ShowFounders != null && (world.ShowFounders.Count != world.ShowCastSize ||
                world.ShowFounders.Distinct().Count() != world.ShowFounders.Count ||
                world.ShowFounders.Any(id => id <= 0 || id >= world.NextId))) return false;
            foreach (Snake snake in world.Snakes)
            {
                if (snake == null || !OwnId(world, ids, snake.Id) || !ValidSnake(world, snake) || (data.Version >= 2 && (snake.SegmentOpacities != null || snake.SplitHeadOpacity.HasValue || snake.SplitTailOpacity.HasValue)) ||
                    !snake.ValidTailArithmetic(data.Version==Version) || (snake.FruitGrowthAwards!=null && snake.FruitGrowthAwards.Any(award=>!award.ValidArithmetic(data.Version==Version))) ||
                    (data.Version == 1 && (snake.PartialTail.HasValue || snake.SplitTailPass)))
                    return false;
            }
            int residents = world.Snakes.Count(snake => snake.IsResident);
            bool allowsEmpty = world.ArenaCleared || (world.ShowActive && world.ShowNoRespawn);
            if (residents > 1 || (residents == 0 && !allowsEmpty)) return false;
            var flash = world.FallLandingFlash;
            if (flash != null && (flash.Tick != world.Ticks || flash.Landings == null ||
                flash.Landings.Count == 0 || flash.Landings.Any(cell => !world.Contains(cell)))) return false;

            var sources = new HashSet<long>();
            foreach (Vine vine in world.Vines)
            {
                if (vine == null || !OwnId(world, ids, vine.Id) || vine.Genes == null || !vine.Genes.IsValid() ||
                    !Numbers.Nonnegative(vine.NextFruitIn) || !vine.FruitColor.IsValid() || vine.Squares == null ||
                    vine.Squares.Any(square => square == null || !world.Contains(square.Position) ||
                        !square.Tone.IsValid() || !(square.Nutrients > 0 && square.Nutrients <= square.Peak) ||
                        !Numbers.Nonnegative(square.Peak)))
                    return false;
                sources.Add(vine.Id);
            }
            foreach (Fruit fruit in world.Fruits)
            {
                if (fruit == null || !OwnId(world, ids, fruit.Id) ||
                    (fruit.Antifruit ? fruit.VineId != 0 : !sources.Contains(fruit.VineId)) ||
                    !world.Contains(fruit.Position) || !fruit.Tone.IsValid() || fruit.Genes == null ||
                    !fruit.Genes.IsValid() || !Numbers.Nonnegative(fruit.Remaining) || fruit.Remaining == 0)
                    return false;
            }
            return (world.Eggs == null || world.Eggs.All(entry => entry.Key > 0 && entry.Key < world.NextId &&
                entry.Value != null && entry.Value.Parent != null && entry.Value.Parent.IsValid() && entry.Value.ValidLitter &&
                entry.Value.DueUtcTicks > 0 && entry.Value.DueUtcTicks <= DateTime.MaxValue.Ticks)) &&
                world.Imprints.All(entry => world.Contains(entry.Key) && entry.Value.Color.IsValid() &&
                entry.Value.Alpha > 0 && entry.Value.Alpha <= 1) &&
                (world.SquareUses == null || world.SquareUses.All(entry => world.Contains(entry.Key) && entry.Value.IsValid()));
        }

        private static bool OwnId(World world, HashSet<long> seen, long id)
        {
            return id > 0 && id < world.NextId && seen.Add(id);
        }

        private static bool ValidSnake(World world, Snake snake)
        {
            if (snake.Genes == null || !snake.Genes.IsValid() || snake.Body == null || snake.Body.Count == 0 ||
                snake.RecentPath == null || snake.RecentPath.Count == 0 || snake.LargestLength < snake.Body.Count ||
                (!snake.Entering && (!snake.Body.Any(world.Contains) || (snake.IsResident && !snake.Body.All(world.Contains)))) ||
                snake.Heading < 0 || snake.Heading >= Cell.Directions.Length ||
                snake.LastMovingGene < Gene.Length3 || snake.LastMovingGene >= Gene.Count ||
                snake.Mood < Affect.Neutral || snake.Mood > Affect.Stressed ||
                snake.PendingGrowth < 0 || snake.PendingGrowth > 1 ||
                !Reproduction.ValidThreshold(snake.EggLayingThreshold) || snake.MaternalStabilityTicks < 0 || snake.MaternalStabilityTicks > 94 ||
                (snake.PartialTail.HasValue && !(snake.PartialTail.Value > 0 && snake.PartialTail.Value < 1)) ||
                (snake.SegmentOpacities != null && (snake.SegmentOpacities.Count != snake.Body.Count ||
                    snake.SegmentOpacities.Any(opacity => opacity.HasValue && !(opacity.Value > 0 && opacity.Value <= 1)))) ||
                (snake.FruitGrowthAwards != null && snake.FruitGrowthAwards.Any(award => award == null || !award.IsValid)) ||
                snake.Learned == null || snake.Learned.Length != (int)Gene.Count ||
                snake.Learned.Any(value => !(value >= -1 && value <= 1)) ||
                snake.Moves < 0 || snake.ConsecutiveMissedMoves < 0 ||
                (snake.DependentParentId.HasValue && (snake.DependentParentId.Value <= 0 ||
                    snake.DependentParentId.Value >= world.NextId || snake.DependentParentId.Value == snake.Id)) ||
                !(snake.HighStressSeconds >= 0 && snake.HighStressSeconds <= Snake.ChronicStressLimit) ||
                !(snake.RecentStressSpike >= 0 && snake.RecentStressSpike <= 1) ||
                (world.NextLayerOrder > 0 && (snake.LayerOrder == null ||
                    snake.LayerOrder.Count != snake.Body.Count ||
                    snake.LayerOrder.Any(order => order <= 0 || order >= world.NextLayerOrder))) ||
                (snake.SmoothedStress.HasValue && !(snake.SmoothedStress.Value >= 0 && snake.SmoothedStress.Value <= 1)) ||
                (snake.SplitHeadOpacity.HasValue && snake.SplitHeadOpacity.Value != Numbers.Unit(snake.SplitHeadOpacity.Value)) ||
                (snake.SplitTailOpacity.HasValue && snake.SplitTailOpacity.Value != Numbers.Unit(snake.SplitTailOpacity.Value)) ||
                (snake.IdleColorSeconds.HasValue &&
                    !(snake.IdleColorSeconds.Value >= 0 && snake.IdleColorSeconds.Value < Snake.IdleColorInterval)) ||
                (snake.TailGrowthWait.HasValue && !Numbers.Nonnegative(snake.TailGrowthWait.Value)) ||
                !snake.Skin.IsValid() || !snake.StressColor.IsValid() || !snake.DriftColor.IsValid() ||
                !snake.BirthColor.HasValue || !snake.BirthColor.Value.IsValid() ||
                (snake.Sensitivity & ~ColorChannels.All) != ColorChannels.None)
                return false;

            return Numbers.Nonnegative(snake.Energy) && Numbers.Nonnegative(snake.Stress) &&
                Numbers.Nonnegative(snake.SaturatedFor) && Numbers.Nonnegative(snake.SprintRemaining) &&
                Numbers.Nonnegative(snake.DifferentFor) && snake.Assimilation >= 0 && snake.Assimilation <= 1 &&
                snake.Speed >= 0 && snake.Speed <= 50 && snake.Motion >= 0 && snake.Motion < 1;
        }

        public void Dispose() { if (owner != null) owner.Dispose(); }

        [DataContract]
        private sealed class Checkpoint
        {
            [DataMember(Name = "version")] public int Version;
            [DataMember(Name = "savedUtcTicks")] public long SavedUtcTicks;
            [DataMember(Name = "world")] public World World;
        }
    }

    internal static class JsonFiles
    {
        public static T Read<T>(string path, bool simpleDictionary) where T : class
        {
            if (!File.Exists(path)) return null;
            try
            {
                using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                    return Serializer<T>(simpleDictionary).ReadObject(input) as T;
            }
            catch (IOException) { return null; }
            catch (SerializationException) { return null; }
            catch (XmlException) { return null; }
        }

        public static void Write<T>(string path, string backup, T value, bool simpleDictionary)
        {
            string folder = Path.GetDirectoryName(path);
            Directory.CreateDirectory(folder);
            string temporary = Path.Combine(folder, Path.GetRandomFileName());
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    Serializer<T>(simpleDictionary).WriteObject(stream, value);
                    stream.Flush(true);
                }
                if (File.Exists(path))
                    File.Replace(temporary, path, backup);
                else
                    File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static DataContractJsonSerializer Serializer<T>(bool simpleDictionary)
        {
            return new DataContractJsonSerializer(typeof(T), new DataContractJsonSerializerSettings
            {
                UseSimpleDictionaryFormat = simpleDictionary
            });
        }
    }
}
