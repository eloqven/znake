using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization.Json;
using System.Windows.Forms;

namespace Znake.Tests
{
    internal static class OverlayCheckpointTests
    {
        internal static void Run()
        {
            WithProfile(root => InteractiveCloseCanBeRetried(root, false));
            WithProfile(root => InteractiveCloseCanBeRetried(root, true));
            WithProfile(PausedTickZeroIsSavedOnce);
            WithProfile(NormalDismissalRecoversLatest);
            WithProfile(ShutdownCanDismissWhenBothWritesFail);
        }

        private static void WithProfile(Action<string> test)
        {
            string root = Path.Combine(Path.GetTempPath(), "Znake-dismiss-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try { test(root); }
            finally { Directory.Delete(root, true); }
        }

        private static void InteractiveCloseCanBeRetried(string root, bool originalBerry)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            var settings = new SaverSettings { BrowserBerryAi = originalBerry, FallingDamage = true, VineRegeneration = true };
            var world = new World(12, 9, 111, null) { VineShrinkRate = 0 };
            string primary = Path.Combine(root, "world.json");
            byte[] expected;
            using (var store = StateStore.Open(root))
            {
                store.Save(world, now.UtcDateTime);
                byte[] previous = File.ReadAllBytes(primary);
                using (var overlay = new ScreenOverlay(store, settings, world, interactiveDesktop: true))
                {
                    GC.KeepAlive(overlay.Handle);
                    int closed = 0, failures = 0;
                    overlay.FormClosed += delegate { closed++; };
                    overlay.FinalSaveFailed += message => { if (!String.IsNullOrEmpty(message)) failures++; };
                    var field = ColorGrid.Uniform(12, 9, Rgb.StartingGreen);
                    world.Snakes[0].QueueFruitGrowth(1.35);
                    world.Step(field, 0, now);
                    expected = WorldBytes(world);

                    using (new FileStream(primary, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        overlay.Close();
                        overlay.Close();
                        TestRunner.Check(!overlay.IsDisposed && closed == 0 && overlay.Tick == 1 &&
                            overlay.DebugPaused && failures == 2,
                            "Repeated failed interactive closes report the error and retain the paused world");
                        TestRunner.Check(File.ReadAllBytes(primary).SequenceEqual(previous) && StateStore.Open(root) == null,
                            "A failed interactive close preserves the prior checkpoint and profile lease");
                    }

                    if (originalBerry)
                    {
                        TestRunner.Check(overlay.SaveNow() && overlay.DebugPaused, "Explicit retry saves without unpausing");
                        overlay.StepDebug();
                        var queued = typeof(ScreenOverlay).GetField("debugSteps", BindingFlags.Instance | BindingFlags.NonPublic);
                        TestRunner.Check((int)queued.GetValue(overlay) == 1, "Explicit save retry restores manual stepping");
                    }
                    overlay.Close();
                    TestRunner.Check(overlay.IsDisposed && closed == 1, "A successful retry closes exactly once");
                }
            }
            using (var reopened = StateStore.Open(root))
            {
                World restored = reopened.LoadOverlay(now.UtcDateTime, false);
                TestRunner.Check(WorldBytes(restored).SequenceEqual(expected) &&
                    restored.RandomState == world.RandomState && restored.Snakes[0].TailUnits == world.Snakes[0].TailUnits &&
                    restored.VineShrinkRate == 0 && restored.VineRegeneration && restored.FallingDamage &&
                    (restored.BrowserBerryRules != null) == originalBerry,
                    "Retry restores the complete world, exact tail, RNG and rules for either AI");
            }
        }

        private static void PausedTickZeroIsSavedOnce(string root)
        {
            DateTime now = DateTime.UtcNow;
            var paused = new SaverSettings { TimeScale = 0 };
            string primary = Path.Combine(root, "world.json");
            string backup = Path.Combine(root, "world.previous.json");
            using (var store = StateStore.Open(root))
            {
                var world = new World(12, 9, 222, null);
                using (var overlay = new ScreenOverlay(store, paused, world, interactiveDesktop: true))
                    overlay.CloseFor(CloseReason.UserClosing);
            }

            byte[] first = File.ReadAllBytes(primary);
            using (var store = StateStore.Open(root))
            {
                World world = store.LoadOverlay(now, false);
                TestRunner.Check(world.Ticks == 0 && world.ShowSeed == 222 && world.VineShrinkRate == null &&
                    !File.ReadAllText(primary).Contains("VineShrinkRate"),
                    "A newly paused tick-zero world saves its seed and leaves the absent rate absent");
                using (var overlay = new ScreenOverlay(store, paused, world))
                    overlay.Dispose();
                TestRunner.Check(File.ReadAllBytes(primary).SequenceEqual(first) && !File.Exists(backup),
                    "Disposing an unchanged loaded world does not rotate or rewrite its checkpoint");

                using (var overlay = new ScreenOverlay(store, paused, world, interactiveDesktop: true))
                {
                    overlay.ApplySettings(new SaverSettings { TimeScale = 0, FallingDamage = true });
                    overlay.CloseFor(CloseReason.UserClosing);
                }
                World updated = store.LoadOverlay(now, false);
                TestRunner.Check(updated.Ticks == 0 && updated.FallingDamage &&
                    File.ReadAllBytes(backup).SequenceEqual(first), "A same-tick rule edit is saved on close");
                using (var overlay = new ScreenOverlay(store, new SaverSettings { TimeScale = 0, FallingDamage = true }, updated))
                {
                    TestRunner.Check(overlay.SaveNow(), "Explicit Save persists the paused tick-zero world");
                    first = File.ReadAllBytes(primary);
                    overlay.Close();
                    TestRunner.Check(File.ReadAllBytes(primary).SequenceEqual(first), "Close after Save does not write again");
                }
            }
            using (var store = StateStore.Open(Path.Combine(root, "widget")))
            using (var overlay = new ScreenOverlay(store, paused, new World(12, 9, 333, null)))
                overlay.Dispose();
            using (var store = StateStore.Open(Path.Combine(root, "widget")))
                TestRunner.Check(store.LoadOverlay(now, false).ShowSeed == 333,
                    "Direct Dispose saves dirty state in the owning profile");
        }

        private static void NormalDismissalRecoversLatest(string root)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            string primary = Path.Combine(root, "world.json");
            string backup = Path.Combine(root, "world.previous.json");
            string recovery = Path.Combine(root, StateStore.RecoveryFileName);
            byte[] expected, knownGoodBackup;
            using (var store = StateStore.Open(root))
            {
                var world = new World(12, 9, 444, null) { VineShrinkRate = 0.003 };
                store.Save(world, now.UtcDateTime);
                var field = ColorGrid.Uniform(12, 9, Rgb.StartingGreen);
                world.Step(field, 0, now);
                store.Save(world, now.UtcDateTime);
                byte[] original = File.ReadAllBytes(primary);
                knownGoodBackup = File.ReadAllBytes(backup);
                using (var overlay = new ScreenOverlay(store, new SaverSettings(), world))
                {
                    GC.KeepAlive(overlay.Handle);
                    world.Step(field, 0, now);
                    expected = WorldBytes(world);
                    using (new FileStream(primary, FileMode.Open, FileAccess.Read, FileShare.Read))
                        overlay.Close();
                    TestRunner.Check(overlay.IsDisposed && !overlay.DismissalSaveFailed && File.Exists(recovery),
                        "Normal dismissal closes the overlay after a durable fallback");
                    TestRunner.Check(File.ReadAllBytes(primary).SequenceEqual(original) &&
                        File.ReadAllBytes(backup).SequenceEqual(knownGoodBackup),
                        "Emergency save preserves both original checkpoint slots");
                }
            }
            using (var store = StateStore.Open(Path.Combine(root, "widget")))
                TestRunner.Check(store.LoadOverlay(now.UtcDateTime, false) == null,
                    "Emergency checkpoints do not load through a different profile");
            using (var store = StateStore.Open(root))
            {
                TestRunner.Check(store.Load(now.UtcDateTime, false, false).Ticks == 1,
                    "Ordinary checkpoint consumers still ignore the overlay emergency slot");
                World restored = store.LoadOverlay(now.UtcDateTime, false);
                TestRunner.Check(WorldBytes(restored).SequenceEqual(expected) && restored.VineShrinkRate == 0.003,
                    "An overlay reopening chooses the newer valid emergency checkpoint");

                File.WriteAllText(primary, "incomplete");
                restored = store.LoadOverlay(now.UtcDateTime, false);
                TestRunner.Check(WorldBytes(restored).SequenceEqual(expected),
                    "Recovery still opens when the primary is corrupt");
                store.Save(restored, now.UtcDateTime);
                TestRunner.Check(File.ReadAllBytes(backup).SequenceEqual(knownGoodBackup),
                    "Saving a recovered world does not rotate corrupt primary bytes over the valid backup");
                TestRunner.Check(WorldBytes(store.LoadOverlay(now.UtcDateTime, false)).SequenceEqual(expected),
                    "A new primary remains authoritative even if a stale emergency file still exists");

                byte[] obsolete = File.ReadAllBytes(recovery);
                File.WriteAllText(recovery, "incomplete");
                TestRunner.Check(WorldBytes(store.LoadOverlay(now.UtcDateTime, false)).SequenceEqual(expected),
                    "A corrupt emergency checkpoint cannot override a valid primary");
                File.WriteAllBytes(recovery, obsolete);
            }

            // Start Show saves a new world through a fresh store, before loading any old checkpoints.
            using (var store = StateStore.Open(root))
            {
                var replacement = new World(12, 9, 666, null);
                store.SaveNewOverlayWorld(replacement, now.UtcDateTime.AddHours(-1));
            }
            using (var store = StateStore.Open(root))
                TestRunner.Check(store.LoadOverlay(now.UtcDateTime, false).ShowSeed == 666,
                    "Intentional world replacement stays authoritative after a wall clock correction");
        }

        private static void ShutdownCanDismissWhenBothWritesFail(string root)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            string primary = Path.Combine(root, "world.json");
            Directory.CreateDirectory(Path.Combine(root, StateStore.RecoveryFileName));
            using (var store = StateStore.Open(root))
            {
                var world = new World(12, 9, 555, null);
                store.Save(world, now.UtcDateTime);
                byte[] previous = File.ReadAllBytes(primary);
                using (var overlay = new ScreenOverlay(store, new SaverSettings(), world, interactiveDesktop: true))
                {
                    GC.KeepAlive(overlay.Handle);
                    world.Step(ColorGrid.Uniform(12, 9, Rgb.StartingGreen), 0, now);
                    var closing = new FormClosingEventArgs(CloseReason.WindowsShutDown, false);
                    using (new FileStream(primary, FileMode.Open, FileAccess.Read, FileShare.Read))
                        typeof(ScreenOverlay).GetMethod("OnFormClosing", BindingFlags.Instance | BindingFlags.NonPublic)
                            .Invoke(overlay, new object[] { closing });
                    TestRunner.Check(!closing.Cancel && overlay.DismissalSaveFailed && overlay.Tick == 1 &&
                        File.ReadAllBytes(primary).SequenceEqual(previous),
                        "Simulated Windows shutdown never vetoes after both writes fail and reports the failure");
                    overlay.Dispose();
                }
            }

            using (var store = StateStore.Open(root))
                TestRunner.Check(store.LoadOverlay(now.UtcDateTime, false).Ticks == 0,
                    "Failed forced dismissal releases ownership and leaves the prior checkpoint readable");
        }

        private static byte[] WorldBytes(World world)
        {
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(World)).WriteObject(stream, world);
                return stream.ToArray();
            }
        }
    }
}
