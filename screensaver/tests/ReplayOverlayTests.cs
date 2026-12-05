using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Znake.Tests
{
    internal static class ReplayOverlayTests
    {
        public static void Run()
        {
            NumericHudModes();
            SnapshotCarriesEffectiveVisionRadiusIncludingZero();
            VisionOverlayDrawsOnlyAroundLivingSnakes();
            BabyVisionIgnoresLegacyWholeBoardRadius();
            FallsExpireBetweenSnapshots();
            SpeedAndDoubleFpsFormatCorrectly();
            CpuEncoderFallbackProducesValidMp4();
            ExtinctionStreamsAllStepsWithinGameTime();
        }

        private static void NumericHudModes()
        {
            var start=new Znake.Replay.Record {Square=8,Width=80,Height=60};
            var scene=new Znake.Replay.Record {Moves=123456,Population=21,Tick=987,MovesPerSecond=12.5};
            Color original=Color.FromArgb(20,80,140);
            using(var transparent=new Bitmap(640,480,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using(var opaque=new Bitmap(640,480,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using(var g=Graphics.FromImage(transparent))g.Clear(original);
                using(var g=Graphics.FromImage(opaque))g.Clear(original);
                Znake.Replay.Program.PaintNumericHud(transparent,start,scene,0);
                Znake.Replay.Program.PaintNumericHud(opaque,start,scene,100);
                TestRunner.Check(transparent.GetPixel(14,12).ToArgb()==original.ToArgb(),"Transparent HUD leaves the background outside glyphs unchanged");
                TestRunner.Check(opaque.GetPixel(14,12).ToArgb()==Color.FromArgb(8,12,12).ToArgb(),"Opaque HUD paints its background");
                bool negative=false;
                for(int y=12;y<100;y++)for(int x=14;x<300;x++)
                    if(transparent.GetPixel(x,y).ToArgb()==Color.FromArgb(235,175,115).ToArgb())negative=true;
                TestRunner.Check(negative,"HUD fully covered glyph pixels invert each RGB channel");
                TestRunner.Check(transparent.GetPixel(500,300).ToArgb()==original.ToArgb()&&opaque.GetPixel(500,300).ToArgb()==original.ToArgb(),"HUD never changes pixels outside its bounds");
            }
        }

        private static void BabyVisionIgnoresLegacyWholeBoardRadius()
        {
            var start = new Znake.Replay.Record
            {
                Width = 20, Height = 14, Square = 10,
                BrowserBerryRules = new BrowserBerryOptions { Walls = true }
            };
            var body = new Znake.Replay.Body
            {
                VisionRadius = 100, Red = 255,
                Points = new List<Znake.Replay.Mark> { new Znake.Replay.Mark { X = 0, Y = 7 } }
            };
            TestRunner.Check(!start.VisionCircles(body, 10, Point.Empty).Any(),
                "Legacy Browser Berry logs and independent adults draw no whole-board overlay");
            body.BabyRadius = 1.5;
            RectangleF circle = start.VisionCircles(body, 10, Point.Empty).Single();
            TestRunner.Check(circle.Width == 30 && circle.X == -10,
                "A dependent baby's circle uses its exact forage radius at the wall");
            start.BrowserBerryRules.Walls = false;
            TestRunner.Check(start.VisionCircles(body, 10, Point.Empty).Any(bounds => bounds.X == 190),
                "A vision outline that crosses a wrap edge continues at the opposite edge");
        }

        private static void FallsExpireBetweenSnapshots()
        {
            const int initialTick = 250;
            var scenes = new List<Znake.Replay.Record>
            {
                new Znake.Replay.Record { Tick = initialTick },
                new Znake.Replay.Record { Tick = initialTick + 8 }
            };
            long[] frames = { 0, 7 };
            var fall = new FallFlash { Tick = initialTick + 3, Landings = new List<Cell> { new Cell(15, 9) } };
            Znake.Replay.Program.AddFallFrames(ref scenes, ref frames, 8, new List<FallFlash> { fall },
                12.5, 1, true, initialTick);
            TestRunner.Check(frames.SequenceEqual(new long[] { 0, 3, 4, 7 }) &&
                scenes[1].FallFlash == fall && scenes[1].Tick == initialTick &&
                scenes[2].FallFlash == null, "Fall display starts and expires for exactly one turn between snapshots");
            var start = new Znake.Replay.Record { Width = 20, Height = 14, Square = 10 };
            using (var bitmap = new Bitmap(200, 140))
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Black);
                Znake.Replay.Program.DrawScene(graphics, start, scenes[0]);
                int normal = bitmap.GetPixel(155, 95).ToArgb();
                graphics.Clear(Color.Black);
                Znake.Replay.Program.DrawScene(graphics, start, scenes[1]);
                TestRunner.Check(bitmap.GetPixel(155, 95).ToArgb() == Color.White.ToArgb(),
                    "Replay paints the actual landing tile bright white");
                graphics.Clear(Color.Black);
                Znake.Replay.Program.DrawScene(graphics, start, scenes[2]);
                TestRunner.Check(bitmap.GetPixel(155, 95).ToArgb() == normal,
                    "The next game turn restores the normal tile");
            }
        }

        private static void SnapshotCarriesEffectiveVisionRadiusIncludingZero()
        {
            string folder = Path.Combine(Path.GetTempPath(), "Znake-vision-log-" + Guid.NewGuid().ToString("N"));
            try
            {
                var world = new World(12, 8, 21, null, 12);
                world.StartShow(2, true, true);
                world.Snakes[0].Genes[Gene.VisionRadius] = 240;
                world.Snakes[1].Genes[Gene.VisionRadius] = 0;

                using (ShowLog log = ShowLog.Open(folder, 1))
                {
                    log.Start(world, new SaverSettings(), new Rectangle(0, 0, 144, 96), null, Point.Empty, 10);
                    log.Record(world, 2.5, true, 0.5);
                }

                string[] lines = File.ReadAllLines(Path.Combine(folder, "show.log.jsonl"));
                TestRunner.Check(lines.Length == 2, "Snapshot log has start and snapshot lines");
                string snap = lines[1];
                TestRunner.Check(snap.Contains("\"night\":0.5"), "Snapshot records night context");
                TestRunner.Check(snap.Contains("\"visionRadius\":100") && snap.Contains("\"visionRadius\":0"),
                    "Snapshot records effective visionRadius including 0 disable case");
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        private static void VisionOverlayDrawsOnlyAroundLivingSnakes()
        {
            var start = new Znake.Replay.Record
            {
                Type = "start",
                Width = 20,
                Height = 14,
                Square = 10,
                Cast = 2,
                Display = new Znake.Replay.ShowRect { X = 0, Y = 0, Width = 200, Height = 140 }
            };
            var scene = new Znake.Replay.Record
            {
                Type = "snapshot",
                VisibleSeconds = 1,
                Population = 1,
                Bodies = new List<Znake.Replay.Body>
                {
                    new Znake.Replay.Body
                    {
                        Id = 1,
                        Heading = 0,
                        VisionRadius = 4,
                        Red = 54,
                        Green = 177,
                        Blue = 80,
                        Points = new List<Znake.Replay.Mark> { new Znake.Replay.Mark { X = 10, Y = 7 } }
                    },
                    new Znake.Replay.Body
                    {
                        Id = 2,
                        Heading = 0,
                        VisionRadius = 4,
                        Red = 200,
                        Green = 80,
                        Blue = 80,
                        Points = new List<Znake.Replay.Mark>() // dead / empty body
                    }
                },
                Fruits = new List<Znake.Replay.Mark>(),
                Eggs = new List<Znake.Replay.Mark>(),
                Vines = new List<Znake.Replay.Mark>()
            };

            using (var withoutOverlay = new Bitmap(200, 140, PixelFormat.Format32bppArgb))
            using (var withOverlay = new Bitmap(200, 140, PixelFormat.Format32bppArgb))
            {
                using (Graphics g1 = Graphics.FromImage(withoutOverlay))
                {
                    g1.Clear(Color.Black);
                    Znake.Replay.Program.DrawScene(g1, start, scene, false);
                }
                using (Graphics g2 = Graphics.FromImage(withOverlay))
                {
                    g2.Clear(Color.Black);
                    Znake.Replay.Program.DrawScene(g2, start, scene, true);
                }

                // Pixel 25px right of head (within 40px radius, outside body and HUD) should differ when overlay is on.
                Color cOff = withoutOverlay.GetPixel(130, 75);
                Color cOn = withOverlay.GetPixel(130, 75);
                TestRunner.Check(cOff.ToArgb() != cOn.ToArgb() && cOn.G > cOff.G,
                    "Vision overlay draws translucent circle around living snake");

                // Pixel far outside radius (bottom-right corner) stays unchanged.
                TestRunner.Check(withoutOverlay.GetPixel(195, 135).ToArgb() == withOverlay.GetPixel(195, 135).ToArgb(),
                    "Vision overlay leaves pixels outside radius untouched");
            }
        }

        private static void SpeedAndDoubleFpsFormatCorrectly()
        {
            TestRunner.Near(Znake.Replay.Program.ComputeHold(1.3, 13.0), 0.1, 1e-9,
                "Speed divides concat hold duration");
            TestRunner.Check(Znake.Replay.Program.FormatFilter(12.5) == "fps=12.5,format=yuv420p",
                "12.5 default fps formats cleanly into ffmpeg filter");
            string[] cpuArgs = Znake.Replay.Program.BuildEncoderArgs("libx264");
            TestRunner.Check(cpuArgs.Contains("libx264"), "CPU fallback builds libx264 encoder arguments");
        }

        private static void CpuEncoderFallbackProducesValidMp4()
        {
            string ffmpeg = Znake.Replay.Program.FindFfmpeg();
            if (ffmpeg == null) return;

            string folder = Path.Combine(Path.GetTempPath(), "Znake-replay-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var world = new World(16, 10, 77, null, 10);
                world.StartShow(2, true, true);
                using (ShowLog log = ShowLog.Open(folder, 1))
                {
                    log.Start(world, new SaverSettings(), new Rectangle(0, 0, 160, 100), null, Point.Empty, 4);
                    log.Record(world, 0, true, 0);
                    world.ShowSeconds = 2;
                    log.Record(world, 1.0, true, 0);
                    world.ShowSeconds = 4;
                    world.ShowComplete = true;
                    world.Fruits.Add(new Fruit(world.NewId(), world.Snakes[0], new Cell(0, 9), 60)
                        { Tone = new Rgb(1, 0, 0) });
                    world.Snakes.Clear();
                    log.Record(world, 1.0, true, 0);
                }

                string framesRoot = Path.Combine(folder, "frames");
                Directory.CreateDirectory(framesRoot);
                string existingFile = Path.Combine(framesRoot, "keep.txt");
                File.WriteAllText(existingFile, "keep");
                string mp41x = Path.Combine(framesRoot, "out-1x.mp4");
                string mp413x = Path.Combine(folder, "out-13x.mp4");
                int code1 = Znake.Replay.Program.Run(new[]
                {
                    "--log", Path.Combine(folder, "show.log.jsonl"),
                    "--out", mp41x,
                    "--frames", framesRoot,
                    "--hold", "2.6",
                    "--fps", "12.5",
                    "--speed", "1",
                    "--vision",
                    "--encoder", "cpu"
                });
                int code2 = Znake.Replay.Program.Run(new[]
                {
                    "--log", Path.Combine(folder, "show.log.jsonl"),
                    "--out", mp413x,
                    "--game-time",
                    "--fps", "30",
                    "--speed", "13",
                    "--vision",
                    "--encoder", "cpu"
                });
                TestRunner.Check(code1 == 0 && File.Exists(mp41x) && new FileInfo(mp41x).Length > 0,
                    "12.5 fps CPU render produces non-empty mp4");
                TestRunner.Check(File.Exists(existingFile) && File.ReadAllText(existingFile) == "keep" &&
                    Directory.GetDirectories(framesRoot).Length == 0,
                    "Successful replay cleans up its frames without modifying other files");
                TestRunner.Check(code2 == 0 && File.Exists(mp413x) && new FileInfo(mp413x).Length > 0,
                    "30 fps 13x speed CPU render produces non-empty mp4");
                CheckGameTimedVideo(ffmpeg, mp413x, 160, 100, 9, 5, 95);
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        private static void ExtinctionStreamsAllStepsWithinGameTime()
        {
            string ffmpeg = Znake.Replay.Program.FindFfmpeg();
            if (ffmpeg == null) return;
            string folder = Path.Combine(Path.GetTempPath(), "Znake-stream-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var world = new World(16, 9, 77, null, 10);
                world.StartShow(1, randomSpawn: true, untilExtinction: true);
                using (ShowLog log = ShowLog.Open(folder))
                {
                    log.Start(world, new SaverSettings(), new Rectangle(0, 0, 160, 90), null, Point.Empty);
                    log.Record(world, 0);
                    for (int tick = 1; tick <= 3; tick++)
                    {
                        world.Ticks = tick;
                        world.ShowSeconds = tick * World.StepSeconds;
                        if (tick == 3)
                        {
                            world.ShowComplete = true;
                            world.Fruits.Add(new Fruit(world.NewId(), world.Snakes[0], new Cell(0, 8), 60)
                                { Tone = new Rgb(1, 0, 0) });
                            world.Snakes.Clear();
                        }
                        log.Record(world, 0);
                    }
                }
                string mp4 = Path.Combine(folder, "stream.mp4");
                string frames = Path.Combine(folder, "frames");
                int exit = Znake.Replay.Program.Run(new[]
                {
                    "--log", Path.Combine(folder, "show.log.jsonl"), "--out", mp4,
                    "--frames", frames, "--fps", "12.5", "--speed", "1", "--encoder", "cpu"
                });
                TestRunner.Check(exit == 0 && File.Exists(mp4) && !Directory.Exists(frames),
                    "Extinction replay streams to MP4 without creating a frame directory");
                CheckGameTimedVideo(ffmpeg, mp4, 1920, 1080, 3, 60, 1020);
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        private static void CheckGameTimedVideo(string ffmpeg, string mp4, int width, int height, int frameCount,
            int fruitX, int fruitY)
        {
            var info = new ProcessStartInfo(ffmpeg,
                "-nostdin -v error -i \"" + mp4 + "\" -f rawvideo -pix_fmt rgb24 pipe:1")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
            };
            using (var rgb = new MemoryStream())
            using (Process process = Process.Start(info))
            {
                process.StandardOutput.BaseStream.CopyTo(rgb);
                process.WaitForExit();
                TestRunner.Check(process.ExitCode == 0 && rgb.Length == (long)frameCount * width * height * 3,
                    "Encoded frames cover the game duration at the requested speed and resolution");
                int terminalFruitPixel = ((frameCount - 1) * width * height + fruitY * width + fruitX) * 3;
                byte[] pixels = rgb.GetBuffer();
                TestRunner.Check(pixels[terminalFruitPixel] > 150 && pixels[terminalFruitPixel + 1] < 75 &&
                    pixels[terminalFruitPixel + 2] < 75, "The last encoded frame includes the terminal scene");
            }
        }
    }
}
