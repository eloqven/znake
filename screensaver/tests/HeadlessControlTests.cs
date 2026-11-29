using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;

namespace Znake.Tests
{
    internal static class HeadlessControlTests
    {
        public static void Run()
        {
            RandomSpawnPlacesAllSnakesInsideArenaWithNoEntering();
            RandomSpawnRejectsCastLargerThanFreeCells();
            ValidateOnlyChecksCastWithoutCreatingFolder();
            StopFileEndsRunCleanlyAndResumeContinues();
            PacedRunAndResumeMatchGameTime();
            ResumeRejectsInvalidManualCheckpointEdit();
            ZeroResidentNoRespawnShowCheckpointsCleanly();
            ExtinctionStillHatchesAndIgnoresMoveTargets();
            ExtinctionRunResumesFromItsReplayOffset();
            BrowserBerryOptionsSurviveResume();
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
                    "--spawn", "random", "--seconds", "0.16", "--no-replay", "--browser-berry-ai", "--no-wrap", "--prefer-berry-colors"
                });
                TestRunner.Check(fresh == 0 && File.ReadAllText(Path.Combine(folder, "run.ps1")).Contains(
                    "--browser-berry-ai --no-wrap --prefer-berry-colors"), "Headless start records the selected AI options");
                int resumed = Znake.Headless.Program.Run(new[] { "--folder", folder, "--resume", "--seconds", "0.32", "--no-replay" });
                var progress = JsonFiles.Read<Znake.Headless.ProgressRecord>(Path.Combine(folder, "progress.json"), false);
                TestRunner.Check(resumed == 0 && progress.Steps == 4 && progress.BrowserBerryRules != null &&
                    progress.BrowserBerryRules.Walls && progress.BrowserBerryRules.PreferBerryColors,
                    "The runner restores the original AI options on checkpoint resume");
            }
            finally { Directory.Delete(folder, true); }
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

        private static void ExtinctionRunResumesFromItsReplayOffset()
        {
            string folder = Path.Combine(Path.GetTempPath(), "Znake-extinction-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(folder);
                string bg = Path.Combine(folder, "bg.png");
                WriteSolidPng(bg, 8, 8, Color.Magenta);
                string stopFile = Path.Combine(folder, "stop.flag");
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
                string[] lines = File.ReadAllLines(logPath);
                TestRunner.Check(lines.LongLength == extinct.Steps + 2 && lines[0].Contains("\"untilExtinction\":true") &&
                    lines[1].Contains("\"population\":1") && lines.Last().Contains("\"type\":\"complete\"") &&
                    lines.Last().Contains("\"population\":0"), "Replay contains the opening, each step once, and zero survivors");
                int terminalExit = Znake.Headless.Program.Run(new[] { "--folder", folder, "--resume", "--no-replay" });
                TestRunner.Check(terminalExit == 0 && File.ReadAllLines(logPath).SequenceEqual(lines),
                    "Resuming an extinct checkpoint leaves the final tick and replay intact");
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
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
