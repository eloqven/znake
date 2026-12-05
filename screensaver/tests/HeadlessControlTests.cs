using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;

namespace Znake.Tests
{
    internal static class HeadlessControlTests
    {
        public static void Run()
        {
            UnsupportedSimulationDevicePreservesOutput();
            RandomSpawnPlacesAllSnakesInsideArenaWithNoEntering();
            RandomSpawnRejectsCastLargerThanFreeCells();
            ValidateOnlyChecksCastWithoutCreatingFolder();
            FreshRunPreservesAnOccupiedDestination();
            ContinuationCannotUseAChildOfTheSourceVolumeRoot();
            StopFileEndsRunCleanlyAndResumeContinues();
            PacedRunAndResumeMatchGameTime();
            ResumeRejectsInvalidManualCheckpointEdit();
            ZeroResidentNoRespawnShowCheckpointsCleanly();
            ExtinctionStillHatchesAndIgnoresMoveTargets();
            ABoardWithOnlyAnEggIsStillAlive();
            OrphanEggCanIgnoreMoon();
            ExtinctionRunResumesFromItsReplayOffset();
            BrowserBerryOptionsSurviveResume();
            ContinuationUsesTheCommittedWorld(false);
            ContinuationUsesTheCommittedWorld(true);
        }

        private static void UnsupportedSimulationDevicePreservesOutput()
        {
            string folder = Path.Combine(Path.GetTempPath(), "Znake-gpu-unavailable-" + Guid.NewGuid().ToString("N"));
            int invalid = Znake.Headless.Program.Run(new[] { "--simulation-device", "unknown", "--folder", folder });
            int gpu = Znake.Headless.Program.Run(new[] { "--simulation-device", "gpu", "--gpu-adapter",
                "Znake missing adapter fixture", "--folder", folder });
            TestRunner.Check(invalid == 2 && gpu != 0 && !Directory.Exists(folder),
                "Invalid and unavailable simulation devices leave the destination untouched");
            int withoutProbe = Znake.Headless.Program.Run(new[] { "--verify-board", folder, "--folder", folder });
            int missingBoard = Znake.Headless.Program.Run(new[] { "--probe-gpu", "--verify-board", folder });
            TestRunner.Check(withoutProbe == 2 && missingBoard == 1 && !Directory.Exists(folder),
                "Board verification requires the hardware probe and an existing checkpoint");
        }

        private static void FreshRunPreservesAnOccupiedDestination()
        {
            string root = Path.Combine(Path.GetTempPath(), "Znake-no-overwrite-" + Guid.NewGuid().ToString("N"));
            string folder = Path.Combine(root, "run");
            Directory.CreateDirectory(root);
            try
            {
                string background = Path.Combine(root, "input.png");
                WriteSolidPng(background, 160, 120, Color.Black);
                string[] launch = {
                    "--folder", folder, "--background", background, "--cast", "1", "--square", "8",
                    "--seconds", "0.16", "--saved-snake", Path.Combine(root, "none.json"), "--no-replay"
                };
                TestRunner.Check(Headless.Program.Run(launch) == 0, "A fresh show claims an unused folder");
                var recorded = Directory.GetFiles(folder).ToDictionary(path => path, File.ReadAllBytes);
                TestRunner.Check(Headless.Program.Run(launch.Concat(new[] { "--seed", "222" }).ToArray()) != 0 &&
                    Directory.GetFiles(folder).Length == recorded.Count &&
                    recorded.All(item => File.ReadAllBytes(item.Key).SequenceEqual(item.Value)),
                    "A second fresh show leaves the existing recording byte-identical");
                TestRunner.Check(Headless.Program.Run(launch.Concat(new[] { "--validate-only" }).ToArray()) != 0 &&
                    recorded.All(item => File.ReadAllBytes(item.Key).SequenceEqual(item.Value)),
                    "Preflight rejects an occupied run without changing it");

                string copy = Path.Combine(root, "copied-run");
                Directory.CreateDirectory(copy);
                foreach (var item in recorded.Where(item => Path.GetFileName(item.Key) != "world.lock"))
                    File.WriteAllBytes(Path.Combine(copy, Path.GetFileName(item.Key)), item.Value);
                TestRunner.Check(Headless.Program.Run(new[] { "--folder", copy, "--resume", "--validate-only" }) == 0 &&
                    !File.Exists(Path.Combine(copy, "world.lock")), "Validation accepts a copied checkpoint without claiming it");

                string partial = Path.Combine(root, "partial");
                Directory.CreateDirectory(partial);
                string backup = Path.Combine(partial, "world.previous.json");
                byte[] original = recorded[Path.Combine(folder, "world.previous.json")];
                File.WriteAllBytes(backup, original);
                launch[1] = partial;
                TestRunner.Check(Headless.Program.Run(launch) != 0 &&
                    File.ReadAllBytes(backup).SequenceEqual(original) && Directory.GetFiles(partial).Length == 1,
                    "Even a backup-only run is occupied");
            }
            finally { Directory.Delete(root, true); }
        }

        private static void ContinuationCannotUseAChildOfTheSourceVolumeRoot()
        {
            string root = Path.GetPathRoot(Path.GetTempPath());
            var source = new Headless.ContinuationSource { Folder = root };
            string destination = Path.Combine(root, "Znake-unused-" + Guid.NewGuid().ToString("N"));
            bool rejected = false;
            try { source.ValidateOutputFolder(destination); }
            catch (InvalidDataException error) { rejected = error.Message.Contains("outside the source run"); }
            TestRunner.Check(rejected, "Continuation refuses a child even when the source ends in a root separator");
        }

        private static void BrowserBerryOptionsSurviveResume()
        {
            string folder = Path.Combine(Path.GetTempPath(), "Znake-browser-ai-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string background = Path.Combine(folder, "background.png");
                WriteSolidPng(background, 160, 120, Color.Black);
                int fresh = Znake.Headless.Program.Run(new[]
                {
                    "--folder", folder, "--background", background, "--cast", "1", "--square", "8",
                    "--saved-snake", Path.Combine(folder, "none.json"),
                    "--spawn", "random", "--seconds", "0.16", "--no-replay", "--browser-berry-ai", "--no-wrap",
                    "--prefer-berry-colors", "--lifelong-bond", "--falling-damage", "--flash-fall-landing"
                });
                TestRunner.Check(fresh == 0 && File.ReadAllText(Path.Combine(folder, "run.ps1")).Contains(
                    "--browser-berry-ai --no-wrap --prefer-berry-colors"), "Headless start records the selected AI options");
                TestRunner.Check(!File.ReadAllText(Path.Combine(folder, "run.ps1")).Contains("--folder $here"),
                    "A generated timed rerun reserves a fresh folder instead of trying to overwrite the recording");
                int resumed = Znake.Headless.Program.Run(new[] { "--folder", folder, "--resume", "--seconds", "0.32", "--no-replay" });
                var progress = JsonFiles.Read<Znake.Headless.ProgressRecord>(Path.Combine(folder, "progress.json"), false);
                TestRunner.Check(resumed == 0 && progress.Steps == 4 && progress.BrowserBerryRules != null &&
                    progress.BrowserBerryRules.Walls && progress.BrowserBerryRules.PreferBerryColors &&
                    progress.BrowserBerryRules.LifelongBond && progress.FallingDamage && progress.FlashFallLanding,
                    "The runner restores the original AI options on checkpoint resume");
            }
            finally { Directory.Delete(folder, true); }
        }

        private static void ContinuationUsesTheCommittedWorld(bool stopSource)
        {
            string root = Path.Combine(Path.GetTempPath(), "Znake-continue-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string source = Path.Combine(root, "source");
                string target = Path.Combine(root, "target");
                string resume = Path.Combine(root, "resume");
                string alternate = Path.Combine(root, "alternate");
                string background = Path.Combine(root, "background.png");
                string stopFile = Path.Combine(root, "stop.flag");
                WriteSolidPng(background, 160, 120, Color.FromArgb(54, 177, 80));
                if (stopSource) File.WriteAllText(stopFile, "stop");
                TestRunner.Check(Znake.Headless.Program.Run(new[]
                {
                    "--folder", source, "--background", background, "--saved-snake", Path.Combine(root, "none.json"),
                    "--cast", "1", "--square", "8", "--spawn", "random", "--seconds", "0.24",
                    "--snapshot", "0.08", "--browser-berry-ai", "--falling-damage", "--stop-file", stopFile, "--no-replay"
                }) == 0, "Prepare a committed source run");
                string progressPath = Path.Combine(source, "progress.json");
                var originalProgress = JsonFiles.Read<Znake.Headless.ProgressRecord>(progressPath, false);
                TestRunner.Check(originalProgress.Status == (stopSource ? "stopped" : "time-limit"),
                    "Check the source reached the intended terminal state");
                World original;
                using (StateStore store = StateStore.Open(source))
                {
                    original = store.Load(DateTime.UtcNow, false, false);
                    Snake snake = original.Snakes.Single();
                    snake.QueueFruitGrowth(1.35);
                    snake.Genes[Gene.FruitGrowthOpacity] = 1.35;
                    original.Eggs = new Dictionary<long, Egg> { { snake.Id, new Egg
                    {
                        Parent = SpeciesTemplate.FromSnake(snake), Position = new Cell(2, 3),
                        DueUtcTicks = DateTimeOffset.Parse(originalProgress.GameClockStart).AddHours(1).UtcTicks
                    } } };
                    store.Save(original, DateTime.UtcNow);
                }
                var sourceBytes = Directory.GetFiles(source).ToDictionary(path => Path.GetFileName(path), File.ReadAllBytes);
                Directory.CreateDirectory(resume);
                foreach (var file in sourceBytes) File.WriteAllBytes(Path.Combine(resume, file.Key), file.Value);

                TestRunner.Check(Znake.Headless.Program.Run(new[]
                {
                    "--continue-from", source, "--folder", target, "--seconds", "0.08", "--snapshot", "0.08",
                    "--browser-berry-ai", "--falling-damage", "--pace", "1", "--no-replay"
                }) == 0, "Continue a finalized source in a new folder");
                var result = JsonFiles.Read<Znake.Headless.ProgressRecord>(Path.Combine(target, "progress.json"), false);
                TestRunner.Check(result.Status == "time-limit" && result.GameSeconds == World.StepSeconds &&
                    result.Tick == original.Ticks + 1 && result.SourceTick == original.Ticks &&
                    result.SourceFolder == source && result.Pace == 1,
                    "The new run records its source and restarts the reporting clock and duration");
                TestRunner.Check(DateTimeOffset.Parse(result.GameClockStart) ==
                    DateTimeOffset.Parse(originalProgress.GameClockStart).AddSeconds(original.ShowSeconds),
                    "Continuation starts its game clock at the saved biological time");
                TestRunner.Check(sourceBytes.All(file => File.ReadAllBytes(Path.Combine(source, file.Key)).SequenceEqual(file.Value)),
                    "Continuation leaves all source bytes intact");
                var start = new Znake.ControlPanel.LogTail(Path.Combine(target, "show.log.jsonl"));
                TestRunner.Check(start.ReadStart().InitialTick == original.Ticks && start.ReadStart().SourceFolder == source,
                    "Replay metadata identifies the inherited tick and folder");
                string opening = File.ReadLines(Path.Combine(target, "show.log.jsonl")).Skip(1).First();
                using (var openingData = new MemoryStream(Encoding.UTF8.GetBytes(opening)))
                {
                    var serializer = new DataContractJsonSerializer(typeof(Znake.Replay.Record));
                    var frame = (Znake.Replay.Record)serializer.ReadObject(openingData);
                    Snake inherited = original.Snakes.Single();
                    var body = frame.Bodies.Single();
                    var egg = frame.Eggs.Single();
                    TestRunner.Check(frame.Tick == original.Ticks && frame.VisibleSeconds == 0 && frame.Moves == 0 &&
                        body.Id == inherited.Id && body.Points.Select(point => new Cell(point.X, point.Y)).SequenceEqual(inherited.Body) &&
                        new Cell(egg.X, egg.Y).Equals(original.Eggs.Single().Value.Position),
                        "The first replay snapshot matches the inherited snake and egg before the first new move");
                }

                string extended = (original.ShowSeconds + World.StepSeconds).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                TestRunner.Check(Znake.Headless.Program.Run(new[]
                {
                    "--resume", "--folder", resume, "--seconds", extended, "--snapshot", "0.08", "--no-replay"
                }) == 0, "Advance an equivalent in-place resume by one turn");
                using (var targetStore = StateStore.Open(target))
                using (var resumeStore = StateStore.Open(resume))
                {
                    World continued = targetStore.Load(DateTime.UtcNow, false, false);
                    World resumed = resumeStore.Load(DateTime.UtcNow, false, false);
                    Snake a = continued.Snakes.Single(), b = resumed.Snakes.Single();
                    TestRunner.Check(continued.RandomState == resumed.RandomState && continued.Ticks == resumed.Ticks &&
                        continued.NextId == resumed.NextId && a.Id == b.Id && a.Body.SequenceEqual(b.Body) &&
                        a.Genes.Values.SequenceEqual(b.Genes.Values) &&
                        a.FruitGrowthAwards.Single().WholeSquares == b.FruitGrowthAwards.Single().WholeSquares &&
                        a.FruitGrowthAwards.Single().PartialSquare == b.FruitGrowthAwards.Single().PartialSquare &&
                        a.Energy == b.Energy && a.Stress == b.Stress && continued.Eggs.Single().Value.DueUtcTicks ==
                        resumed.Eggs.Single().Value.DueUtcTicks,
                        "Continuation and equivalent resume produce the same first new turn");
                }

                string replacement = Path.Combine(root, "replacement.png");
                WriteSolidPng(replacement, 16, 16, Color.White);
                TestRunner.Check(Znake.Headless.Program.Run(new[] { "--continue-from", source, "--folder", alternate,
                    "--background", replacement, "--seconds", "0.08", "--no-replay" }) != 0 && !Directory.Exists(alternate),
                    "Reject an incompatible replacement before creating the output");
                WriteSolidPng(replacement, 160, 120, Color.DarkGreen);
                TestRunner.Check(Znake.Headless.Program.Run(new[] { "--continue-from", source, "--folder", alternate,
                    "--background", replacement, "--seconds", "0.08", "--flash-fall-landing", "--no-replay" }) == 0,
                    "A continuation can change the background and explicitly disable previously active rules");
                var changed = JsonFiles.Read<Znake.Headless.ProgressRecord>(Path.Combine(alternate, "progress.json"), false);
                using (var image = new Bitmap(Path.Combine(alternate, "show.first-frame.png")))
                    TestRunner.Check(!changed.FallingDamage && changed.FlashFallLanding && changed.BrowserBerryRules == null &&
                        image.GetPixel(0, 0).ToArgb() == Color.DarkGreen.ToArgb(),
                        "The new rules and explicitly selected background take effect");
                using (StateStore owner = StateStore.Open(source))
                    TestRunner.Check(Znake.Headless.Program.Run(new[] { "--continue-from", source, "--folder",
                        Path.Combine(root, "locked"), "--seconds", "0.08", "--no-replay" }) != 0,
                        "The continuation rejects a source held by an active owner");

                if (!stopSource)
                {
                    originalProgress.Status = "running";
                    JsonFiles.Write(progressPath, null, originalProgress, false);
                    TestRunner.Check(ContinuationRejected(source, "still active"), "An active progress record cannot be a continuation source");
                    File.WriteAllBytes(progressPath, sourceBytes["progress.json"]);
                    File.WriteAllText(Path.Combine(source, "world.json"), "{\"version\":");
                    TestRunner.Check(ContinuationRejected(source, "No complete Znake checkpoint"),
                        "A corrupt latest checkpoint cannot continue from its valid backup");
                }
            }
            finally { Directory.Delete(root, true); }
        }

        private static bool ContinuationRejected(string folder, string reason)
        {
            try { Znake.Headless.ContinuationSource.Load(folder, null); }
            catch (InvalidDataException error) { return error.Message.Contains(reason); }
            return false;
        }

        private static void ExtinctionStillHatchesAndIgnoresMoveTargets()
        {
            var world = new World(8, 8, 26, null, 8);
            world.StartShow(1, randomSpawn: true, untilExtinction: true);
            Snake resident = world.Snakes[0];
            resident.Genes[Gene.VisitorArrival] = 10000;
            world.ShowMoves = World.ShowTarget;
            DateTimeOffset clock = new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero);
            world.Eggs = new Dictionary<long, Egg> { { world.NewId(), new Egg
            {
                Parent = SpeciesTemplate.FromSnake(resident), Position = new Cell(0, 0), DueUtcTicks = clock.UtcTicks
            } } };
            world.Step(ColorGrid.Uniform(8, 8, resident.Skin), 0, clock);
            TestRunner.Check(!world.ShowComplete && world.Snakes.Count == 2 && world.Eggs.Count == 0,
                "Extinction mode continues past the move target and permits only the normal hatch");
        }

        private static void OrphanEggCanIgnoreMoon()
        {
            var world = new World(8, 8, 44, null, 8) { IgnoreFullMoonIncubation = true };
            world.StartShow(1, randomSpawn: true, untilExtinction: true);
            Snake founder = world.Snakes.Single();
            DateTimeOffset now = DateTimeOffset.UtcNow;
            world.Eggs = new Dictionary<long, Egg> { { founder.Id, new Egg
            {
                Parent = SpeciesTemplate.FromSnake(founder), Position = new Cell(2, 2), DueUtcTicks = now.AddHours(12).UtcTicks
            } } };
            world.Snakes.Clear();
            world.Step(ColorGrid.Uniform(8, 8, founder.Skin), 0, now);
            TestRunner.Check(world.Snakes.Count == 1 && world.Eggs.Count == 0 && !world.ShowComplete,
                "Ignoring moon incubation allows a previously scheduled orphan egg to hatch before its deadline");
        }

        private static void ABoardWithOnlyAnEggIsStillAlive()
        {
            var world = new World(8, 8, 44, null, 8);
            world.StartShow(1, randomSpawn: true, untilExtinction: true);
            Snake founder = world.Snakes.Single();
            DateTimeOffset moon = DateTimeOffset.UtcNow;
            world.Eggs = new Dictionary<long, Egg> { { founder.Id, new Egg
            {
                Parent = SpeciesTemplate.FromSnake(founder), Position = new Cell(2, 2), DueUtcTicks = moon.UtcTicks
            } } };
            world.Snakes.Clear();
            ColorGrid field = ColorGrid.Uniform(8, 8, founder.Skin);
            world.Step(field, 0, moon.AddSeconds(-1));
            TestRunner.Check(!world.IsExtinct && !world.ShowComplete && world.Snakes.Count == 0,
                "A viable orphan egg keeps an empty board running before its deadline");
            world.Step(field, 0, moon);
            TestRunner.Check(world.Snakes.Count == 1 && world.Snakes[0].Id != founder.Id &&
                world.ShowFounders.Single() == founder.Id && world.Eggs.Count == 0,
                "A waiting orphan hatches without replacing the historical founder list");
        }

        private static void ExtinctionRunResumesFromItsReplayOffset()
        {
            string root = Path.Combine(Path.GetTempPath(), "Znake-extinction-" + Guid.NewGuid().ToString("N"));
            string folder = Path.Combine(root, "run");
            try
            {
                Directory.CreateDirectory(root);
                string bg = Path.Combine(root, "bg.png");
                WriteSolidPng(bg, 8, 8, Color.Magenta);
                string stopFile = Path.Combine(root, "stop.flag");
                File.WriteAllText(stopFile, "stop");
                int startExit = Znake.Headless.Program.Run(new[]
                {
                    "--folder", folder, "--background", bg, "--cast", "1", "--until-extinction",
                    "--seconds", "0.08", "--stop-file", stopFile, "--no-replay"
                });
                string progressPath = Path.Combine(folder, "progress.json");
                var stopped = JsonFiles.Read<Znake.Headless.ProgressRecord>(progressPath, false);
                TestRunner.Check(startExit == 0 && stopped.Status == "stopped" && stopped.UntilExtinction &&
                    stopped.TotalSteps == 0 && stopped.Population == 1 && stopped.Square == 8 && stopped.Spawn == "random",
                    "Stopping preserves the extinction mode, cast and unlimited duration");

                string logPath = Path.Combine(folder, "show.log.jsonl");
                File.AppendAllText(logPath, File.ReadLines(logPath).Last() + Environment.NewLine + "{\"type\":");
                int resumedExit = Znake.Headless.Program.Run(new[] { "--folder", folder, "--resume", "--no-replay" });
                var extinct = JsonFiles.Read<Znake.Headless.ProgressRecord>(progressPath, false);
                TestRunner.Check(resumedExit == 0 && extinct.Status == "extinct" && extinct.UntilExtinction &&
                    extinct.Population == 0 && extinct.Steps > 1 && extinct.GameClockStart == stopped.GameClockStart,
                    "Resume keeps the game clock and runs past the ignored time limit until the last death");
                string[] lines = ReplayLogBlock.ReadLines(logPath).ToArray();
                byte[] physical = File.ReadAllBytes(logPath);
                TestRunner.Check(lines.LongLength == extinct.Steps + 2 && lines[0].Contains("\"untilExtinction\":true") &&
                    lines[1].Contains("\"population\":1") && lines.Last().Contains("\"type\":\"complete\"") &&
                    lines.Last().Contains("\"population\":0"), "Replay contains the opening, each step once, and zero survivors");
                int terminalExit = Znake.Headless.Program.Run(new[] { "--folder", folder, "--resume", "--no-replay" });
                TestRunner.Check(terminalExit == 0 && File.ReadAllBytes(logPath).SequenceEqual(physical),
                    "Resuming an extinct checkpoint leaves the final tick and replay intact");
                TestRunner.Check(ContinuationRejected(folder, "no living snakes or viable eggs"),
                    "A fully extinct committed source cannot start a continuation");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        private static void RandomSpawnPlacesAllSnakesInsideArenaWithNoEntering()
        {
            var world = new World(14, 10, 20261127, null, 12);
            world.StartShow(12, true, true);
            TestRunner.Check(world.Snakes.Count == 12, "Random spawn creates the requested cast");
            TestRunner.Check(world.Snakes.Count(s => s.IsResident) == 1, "Random spawn preserves one resident");
            var heads = new HashSet<Cell>();
            foreach (Snake snake in world.Snakes)
            {
                TestRunner.Check(!snake.Entering, "Random spawn snake has Entering=false");
                if (!snake.IsResident)
                    TestRunner.Check(snake.StaysInArena, "Random spawn arrival stays in arena");
                TestRunner.Check(heads.Add(snake.Body[0]), "Random spawn gives each snake a distinct free head cell");
                TestRunner.Check(snake.Body.All(world.Contains), "Every random-spawn segment begins inside the arena");
            }
        }

        private static void RandomSpawnRejectsCastLargerThanFreeCells()
        {
            var world = new World(5, 4, 99, null, 12);
            bool threw = false;
            try
            {
                world.StartShow(21, true, true);
            }
            catch (ArgumentOutOfRangeException)
            {
                threw = true;
            }
            TestRunner.Check(threw, "Random spawn rejects cast larger than arena free-cell count");
        }

        private static void ValidateOnlyChecksCastWithoutCreatingFolder()
        {
            string root = Path.Combine(Path.GetTempPath(), "Znake-validate-" + Guid.NewGuid().ToString("N"));
            string bg = Path.Combine(root, "bg.png");
            string runFolder = Path.Combine(root, "should-not-exist");
            try
            {
                Directory.CreateDirectory(root);
                WriteSolidPng(bg, 64, 48, Color.FromArgb(40, 120, 70));
                // 64x48 at square 16 => 4x3 = 12 cells. Cast 13 must fail before creating runFolder.
                int failCode = Znake.Headless.Program.Run(new[]
                {
                    "--background", bg,
                    "--folder", runFolder,
                    "--square", "16",
                    "--cast", "13",
                    "--spawn", "random",
                    "--validate-only"
                });
                TestRunner.Check(failCode != 0 && !Directory.Exists(runFolder),
                    "Oversized random cast fails --validate-only without creating output folder");

                int okCode = Znake.Headless.Program.Run(new[]
                {
                    "--background", bg,
                    "--folder", runFolder,
                    "--square", "16",
                    "--cast", "12",
                    "--spawn", "random",
                    "--validate-only"
                });
                TestRunner.Check(okCode == 0 && !Directory.Exists(runFolder),
                    "Valid --validate-only succeeds without creating output folder");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        private static void StopFileEndsRunCleanlyAndResumeContinues()
        {
            string root = Path.Combine(Path.GetTempPath(), "Znake-stop-resume-" + Guid.NewGuid().ToString("N"));
            string bg = Path.Combine(root, "show's background.png");
            string folder = Path.Combine(root, "run");
            string stopFile = Path.Combine(root, "stop.flag");
            try
            {
                Directory.CreateDirectory(root);
                WriteSolidPng(bg, 160, 120, Color.FromArgb(54, 177, 80));

                var stopper = new Thread(() =>
                {
                    string progressPath = Path.Combine(folder, "progress.json");
                    for (int i = 0; i < 100 && !File.Exists(progressPath); i++) Thread.Sleep(25);
                    Thread.Sleep(50);
                    File.WriteAllText(stopFile, "stop");
                });
                stopper.Start();

                int stopExit = Znake.Headless.Program.Run(new[]
                {
                    "--background", bg,
                    "--folder", folder,
                    "--square", "16",
                    "--cast", "4",
                    "--seconds", "8",
                    "--pace", "1",
                    "--snapshot", "0.2",
                    "--progress", "0.1",
                    "--spawn", "random",
                    "--stop-file", stopFile,
                    "--no-replay"
                });
                stopper.Join();

                TestRunner.Check(stopExit == 0, "Stop-file run exits with code 0");
                string progressText = File.ReadAllText(Path.Combine(folder, "progress.json"));
                TestRunner.Check(progressText.Contains("\"status\":\"stopped\""),
                    "Stopped run records status=stopped in progress.json");
                TestRunner.Check(File.Exists(Path.Combine(folder, "world.json")),
                    "Stopped run saves world.json checkpoint");
                string[] logBefore = File.ReadAllLines(Path.Combine(folder, "show.log.jsonl"));
                TestRunner.Check(logBefore.Length >= 2 && logBefore.Count(l => l.Contains("\"type\":\"complete\"")) == 0,
                    "Stopped run leaves valid snapshot lines without premature complete record");
                string[] seriesBefore = File.ReadAllLines(Path.Combine(folder, "series.jsonl"));
                TestRunner.Check(seriesBefore.Length >= 1 && seriesBefore[0].Contains("\"savedSnakeAlive\":"),
                    "Series JSONL records progress rows with savedSnakeAlive");

                File.Delete(stopFile);
                int resumeExit = Znake.Headless.Program.Run(new[]
                {
                    "--folder", folder,
                    "--resume",
                    "--seconds", "8",
                    "--pace", "0",
                    "--snapshot", "0.2",
                    "--progress", "0.1",
                    "--no-replay"
                });
                TestRunner.Check(resumeExit == 0, "Resumed run finishes cleanly");
                string[] logAfter = File.ReadAllLines(Path.Combine(folder, "show.log.jsonl"));
                TestRunner.Check(logAfter.Length > logBefore.Length &&
                    logAfter.Count(l => l.Contains("\"type\":\"start\"")) == 1 &&
                    logAfter.Count(l => l.Contains("\"type\":\"complete\"")) == 1,
                    "Resume appends to existing show.log.jsonl and writes one complete record");
                string[] seriesAfter = File.ReadAllLines(Path.Combine(folder, "series.jsonl"));
                TestRunner.Check(seriesAfter.Length > seriesBefore.Length,
                    "Resume appends additional rows to series.jsonl");
                string finalProgress = File.ReadAllText(Path.Combine(folder, "progress.json"));
                TestRunner.Check(finalProgress.Contains("\"savedSnakeAlive\":"),
                    "Final progress record reports savedSnakeAlive");
                string runScript = File.ReadAllText(Path.Combine(folder, "run.ps1"));
                TestRunner.Check(runScript.Contains("--square 16") && runScript.Contains("--spawn random"),
                    "Generated run.ps1 preserves square and spawn arguments");
                TestRunner.Check(runScript.Contains("--background '" + bg.Replace("'", "''") + "'"),
                    "Generated run.ps1 quotes the actual selected background");

                using (StateStore owner = StateStore.Open(folder))
                {
                    TestRunner.Check(owner != null, "Test holds the run folder lock");
                    int overlapExit = Znake.Headless.Program.Run(new[]
                    {
                        "--background", bg, "--folder", folder, "--square", "16",
                        "--cast", "4", "--seconds", "1", "--no-replay"
                    });
                    TestRunner.Check(overlapExit != 0, "A second runner cannot claim the locked folder");
                }
                string logPath = Path.Combine(folder, "show.log.jsonl");
                string seriesPath = Path.Combine(folder, "series.jsonl");
                TestRunner.Check(File.Exists(logPath) && File.ReadAllLines(logPath).SequenceEqual(logAfter) &&
                    File.Exists(seriesPath) && File.ReadAllLines(seriesPath).SequenceEqual(seriesAfter) &&
                    File.Exists(Path.Combine(folder, "show.first-frame.png")),
                    "A competing launch preserves the locked run's logs and first frame");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        private static void PacedRunAndResumeMatchGameTime()
        {
            string folder = Path.Combine(Path.GetTempPath(), "Znake-pacing-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string bg = Path.Combine(folder, "background.png");
                WriteSolidPng(bg, 160, 120, Color.FromArgb(54, 177, 80));
                string savedSnake = Path.Combine(folder, "no-saved-snake.json");
                string progressPath = Path.Combine(folder, "progress.json");
                int exitCode = Znake.Headless.Program.Run(new[]
                {
                    "--folder", folder, "--background", bg, "--saved-snake", savedSnake,
                    "--cast", "4", "--square", "16", "--seconds", "1.6", "--pace", "1", "--no-replay"
                });
                var progress = JsonFiles.Read<Znake.Headless.ProgressRecord>(progressPath, false);
                TestRunner.Check(exitCode == 0 && progress != null && progress.Status == "time-limit",
                    "The paced run reaches its first time limit");
                TestRunner.Near(progress.WallSeconds, 1.6, 0.6, "1x wall time matches game time");

                exitCode = Znake.Headless.Program.Run(new[]
                {
                    "--folder", folder, "--resume", "--seconds", "3.2", "--pace", "1", "--no-replay"
                });
                progress = JsonFiles.Read<Znake.Headless.ProgressRecord>(progressPath, false);
                TestRunner.Check(exitCode == 0 && progress != null && progress.Status == "time-limit",
                    "The paced resume reaches the extended time limit");
                TestRunner.Near(progress.WallSeconds, 1.6, 0.6, "1x resume paces only the added game time");
                string finalScene = File.ReadLines(Path.Combine(folder, "show.log.jsonl")).Last();
                TestRunner.Check(finalScene.Contains("\"type\":\"complete\"") &&
                    finalScene.Contains("\"visibleSeconds\":3.2"),
                    "An extended run appends a terminal scene at the new game time");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        private static void ResumeRejectsInvalidManualCheckpointEdit()
        {
            string root = Path.Combine(Path.GetTempPath(), "Znake-bad-resume-" + Guid.NewGuid().ToString("N"));
            string bg = Path.Combine(root, "bg.png");
            string folder = Path.Combine(root, "run");
            try
            {
                Directory.CreateDirectory(root);
                WriteSolidPng(bg, 128, 96, Color.FromArgb(54, 177, 80));
                int ok = Znake.Headless.Program.Run(new[]
                {
                    "--background", bg,
                    "--folder", folder,
                    "--square", "16",
                    "--cast", "3",
                    "--seconds", "1",
                    "--snapshot", "0.2",
                    "--progress", "0.1",
                    "--no-replay"
                });
                TestRunner.Check(ok == 0, "Initial short run succeeds");

                // Save a second time so world.previous.json exists, then corrupt world.json.
                string worldPath = Path.Combine(folder, "world.json");
                string backupPath = Path.Combine(folder, "world.previous.json");
                File.Copy(worldPath, backupPath, true);
                File.WriteAllText(worldPath, "{\"version\":1,\"savedUtcTicks\":1,\"world\":{\"Ticks\":-5}}");

                int resumeFail = Znake.Headless.Program.Run(new[]
                {
                    "--folder", folder,
                    "--resume",
                    "--no-replay"
                });
                TestRunner.Check(resumeFail != 0,
                    "Resume rejects manually corrupted world.json even when world.previous.json exists");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        private static void ZeroResidentNoRespawnShowCheckpointsCleanly()
        {
            string folder = Path.Combine(Path.GetTempPath(), "Znake-zero-res-" + Guid.NewGuid().ToString("N"));
            try
            {
                var world = new World(10, 6, 17, null, 12);
                world.StartShow(1, true, true);
                world.Snakes.Clear();
                world.ShowComplete = true;
                using (StateStore store = StateStore.Open(folder))
                {
                    store.Save(world, DateTime.UtcNow);
                    World loaded = store.Load(DateTime.UtcNow, false);
                    TestRunner.Check(loaded != null && loaded.Snakes.Count == 0 && loaded.ShowNoRespawn,
                        "No-respawn show checkpoints cleanly with zero surviving residents");
                }
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        private static void WriteSolidPng(string path, int width, int height, Color color)
        {
            using (var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(color);
                bmp.Save(path, ImageFormat.Png);
            }
        }
    }
}
