using System;
using System.Diagnostics;
using System.IO;
using Znake.ControlPanel;
using Znake.Replay;

namespace Znake.Tests
{
    internal static class ReplayExportTests
    {
        public static void Run()
        {
            OutputAliasesAreRejected();
            LargeExportPolicy();
            MetadataRoundTrip();
            PairPublicationIsTransactional();
            RenderJobOwnsProcessTree();
            HistoryStoresRelativeAndAbsoluteMovies();
            RenderStepEmitsSafetyArguments();
        }

        private static string TempRoot()
        {
            string root = Path.Combine(Path.GetTempPath(), "znake-export-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }

        private static void DeleteTree(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static bool Throws(Action action)
        {
            try { action(); return false; }
            catch (Exception) { return true; }
        }

        private static void OutputAliasesAreRejected()
        {
            string root = TempRoot();
            try
            {
                string run = Path.Combine(root, "run");
                Directory.CreateDirectory(run);
                string log = Path.Combine(run, "show.log.jsonl");
                File.WriteAllText(log, "");
                File.WriteAllText(Path.Combine(run, "background.png"), "png");
                string background = Path.Combine(run, "background.png");

                string allowed = Znake.Replay.Program.ValidateOutputPath(log, Path.Combine(run, "output.mp4"), background);
                TestRunner.Check(allowed == Path.GetFullPath(Path.Combine(run, "output.mp4")),
                    "A distinct MP4 destination is accepted and normalized");

                string[] reserved =
                {
                    log, Path.Combine(run, "world.json"), Path.Combine(run, "world.previous.json"),
                    Path.Combine(run, "world.lock"), Path.Combine(run, "progress.json"),
                    Path.Combine(run, "render.json"), Path.Combine(run, "series.jsonl"),
                    Path.Combine(run, "status.log"), Path.Combine(run, "run-info.txt"),
                    Path.Combine(run, "show.first-frame.png"), Path.Combine(run, "replay.ps1"),
                    Path.Combine(run, "run.ps1"), Path.Combine(run, "status.ps1"),
                    Path.Combine(run, "background.png"), Path.Combine(run, "stop.signal"),
                    background
                };
                foreach (string target in reserved)
                    TestRunner.Check(Throws(delegate { Znake.Replay.Program.ValidateOutputPath(log, target, background); }),
                        "Reserved run data cannot be replaced: " + Path.GetFileName(target));

                TestRunner.Check(Throws(delegate
                {
                    Znake.Replay.Program.ValidateOutputPath(log, Path.Combine(run, "..", "run", "WORLD.JSON"), background);
                }), "Relative and case aliases are rejected");
                TestRunner.Check(Throws(delegate
                {
                    Znake.Replay.Program.ValidateOutputPath(log, Path.Combine(run, "world.json."), background);
                }), "Trailing-dot aliases are rejected");
                TestRunner.Check(Throws(delegate
                {
                    Znake.Replay.Program.ValidateOutputPath(log, Path.Combine(run, "take.render.json"), background);
                }), "A render metadata file cannot be the movie destination");
                TestRunner.Check(Throws(delegate
                {
                    Znake.Replay.Program.ValidateOutputPath(log, Path.Combine(run, "take"), Path.Combine(run, "take.render.json"));
                }), "The movie metadata cannot replace the background");
                TestRunner.Check(Throws(delegate
                {
                    Znake.Replay.Program.ValidateOutputPath(log, root, background);
                }), "A directory cannot be the movie destination");
                TestRunner.Check(Throws(delegate
                {
                    Znake.Replay.Program.ValidateOutputPath(log, Path.Combine(root, "missing", "output.mp4"), background);
                }), "A missing destination directory is rejected");
            }
            finally { DeleteTree(root); }
        }

        private static void LargeExportPolicy()
        {
            TestRunner.Check(RenderLimits.WarnExportFrameLimit == 100000 &&
                RenderLimits.LargeExportFrameLimit == 1000000,
                "Export safety thresholds are explicit");
            TestRunner.Check(!Throws(delegate { Znake.Replay.Program.CheckLargeExportPolicy(1000000, false); }),
                "The hard limit itself is allowed");
            TestRunner.Check(Throws(delegate { Znake.Replay.Program.CheckLargeExportPolicy(1000001, false); }),
                "Above the hard limit requires explicit permission");
            TestRunner.Check(!Throws(delegate { Znake.Replay.Program.CheckLargeExportPolicy(1000001, true); }),
                "Explicit permission admits a large exact export");
            TestRunner.Check(Throws(delegate { Znake.Replay.Program.CheckLargeExportPolicy(-1, true); }),
                "Negative frame counts are rejected");
            TestRunner.Check(!Throws(delegate { Znake.Replay.Program.CheckLargeExportPolicy(Int64.MaxValue, true); }),
                "A representable maximum frame count is not an overflow");
        }

        private static void MetadataRoundTrip()
        {
            string root = TempRoot();
            try
            {
                string path = Path.Combine(root, "output.mp4.render.json");
                var metadata = new ReplayRenderMetadata
                {
                    Timeline = "ticks-per-frame",
                    Fps = 60,
                    TicksPerFrame = "1/2",
                    InitialTick = 3,
                    FinalTick = 19977,
                    FrameCount = 39955,
                    RequestedEncoder = "auto",
                    ActualEncoder = "libx264",
                    Renderer = "gdi-cpu",
                    Fallback = true,
                    FallbackReason = "probe-unavailable",
                    Mp4File = "output.mp4",
                    ValidationSeconds = 1.25,
                    EncodeSeconds = 2.5,
                    PaintSeconds = 0.75,
                    ReadbackSeconds = 0.1,
                    PipeSeconds = 0.2,
                    PublishSeconds = 0.05,
                    TotalSeconds = 4.85,
                    RenderedUtc = "2026-12-05T00:00:00.0000000Z"
                };
                Znake.Replay.Program.WriteRenderMetadata(path, metadata);
                ReplayRenderMetadata read = Znake.Replay.Program.TryReadRenderMetadata(path);
                TestRunner.Check(read != null && read.FrameCount == 39955 && read.FinalTick == 19977 &&
                    read.RequestedEncoder == "auto" && read.ActualEncoder == "libx264" &&
                    read.Renderer == "gdi-cpu" && read.Fallback && read.FallbackReason == "probe-unavailable" &&
                    read.ValidationSeconds == 1.25 && read.EncodeSeconds == 2.5 &&
                    read.PublishSeconds.Value == 0.05 && read.TotalSeconds.Value == 4.85,
                    "Replay render metadata round-trips provenance and timings");

                TestRunner.Check(Znake.Replay.Program.TryReadRenderMetadata(Path.Combine(root, "missing.json")) == null,
                    "Missing metadata reads as absent");
                File.WriteAllText(Path.Combine(root, "broken.json"), "{not json");
                TestRunner.Check(Znake.Replay.Program.TryReadRenderMetadata(Path.Combine(root, "broken.json")) == null,
                    "Malformed metadata is not treated as valid provenance");

                var plain = new ReplayRenderMetadata
                {
                    Timeline = "ticks-per-frame", Fps = 30, TicksPerFrame = "1",
                    ActualEncoder = "libx264", Renderer = "gdi-cpu", RenderedUtc = "x"
                };
                string plainPath = Path.Combine(root, "plain.render.json");
                Znake.Replay.Program.WriteRenderMetadata(plainPath, plain);
                string json = File.ReadAllText(plainPath);
                TestRunner.Check(json.IndexOf("\"fallback\"", StringComparison.Ordinal) < 0 &&
                    json.IndexOf("\"fallbackReason\"", StringComparison.Ordinal) < 0,
                    "Absent fallback provenance is omitted rather than invented");
            }
            finally { DeleteTree(root); }
        }

        private static void PairPublicationIsTransactional()
        {
            string root = TempRoot();
            try
            {
                string mp4 = Path.Combine(root, "output.mp4");
                string sidecar = mp4 + ".render.json";
                string temporaryMp4 = Path.Combine(root, "staged.mp4");
                string temporarySidecar = Path.Combine(root, "staged.render.json");

                File.WriteAllText(mp4, "old-mp4");
                File.WriteAllText(sidecar, "old-sidecar");
                File.WriteAllText(temporaryMp4, "new-mp4");
                File.WriteAllText(temporarySidecar, "new-sidecar");
                Znake.Replay.Program.PublishRenderPair(temporaryMp4, temporarySidecar, mp4, sidecar);
                TestRunner.Check(File.ReadAllText(mp4) == "new-mp4" &&
                    File.ReadAllText(sidecar) == "new-sidecar" &&
                    !File.Exists(temporaryMp4) && !File.Exists(temporarySidecar),
                    "A successful export publishes the MP4 and metadata together");

                File.WriteAllText(mp4, "old-mp4");
                File.WriteAllText(sidecar, "old-sidecar");
                File.WriteAllText(temporaryMp4, "new-mp4");
                File.WriteAllText(temporarySidecar, "new-sidecar");
                bool failed = false;
                using (var hold = new FileStream(sidecar, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    try { Znake.Replay.Program.PublishRenderPair(temporaryMp4, temporarySidecar, mp4, sidecar); }
                    catch (IOException) { failed = true; }
                }
                TestRunner.Check(failed, "Metadata contention fails the export");
                TestRunner.Check(File.ReadAllText(mp4) == "old-mp4" &&
                    File.ReadAllText(sidecar) == "old-sidecar",
                    "A failed metadata commit restores the previous MP4 and metadata pair");
                TestRunner.Check(File.Exists(temporarySidecar),
                    "The staged metadata survives a failed commit for caller cleanup");
                TestRunner.Check(Directory.GetFiles(root, "*.bak").Length == 0,
                    "Successful rollback consumes its backup");
            }
            finally { DeleteTree(root); }
        }

        private static void RenderJobOwnsProcessTree()
        {
            string command = Environment.GetEnvironmentVariable("ComSpec");
            if (String.IsNullOrEmpty(command)) command = "cmd.exe";
            RenderJob job = RenderJob.Create();
            TestRunner.Check(job != null, "A kill-on-close render job can be created");
            var info = new ProcessStartInfo(command, "/c ping -n 30 127.0.0.1 > nul")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using (Process child = Process.Start(info))
            {
                TestRunner.Check(child != null && job.TryAssign(child),
                    "The replay child is assigned to the render job");
                job.Dispose();
                TestRunner.Check(child.WaitForExit(5000),
                    "Closing the render job terminates the owned child tree");
            }
        }

        private static void HistoryStoresRelativeAndAbsoluteMovies()
        {
            string root = TempRoot();
            try
            {
                string run = Path.Combine(root, "run");
                Directory.CreateDirectory(run);
                var store = new HistoryStore(root);
                var sidecar = new RenderSidecar
                {
                    Fps = 60,
                    TicksPerFrame = "1/2",
                    Encoder = "libx264",
                    RequestedEncoder = "auto",
                    Renderer = "gdi-cpu",
                    Fallback = true,
                    FallbackReason = "encode-error",
                    FrameCount = 39955,
                    InitialTick = 0,
                    FinalTick = 19977,
                    ValidationSeconds = 1.5,
                    EncodeSeconds = 2.25,
                    Mp4File = "output.mp4"
                };
                store.RecordRender(run, sidecar);
                HistoryEntry entry = store.List().Find(item =>
                    String.Equals(item.Folder, run, StringComparison.OrdinalIgnoreCase));
                TestRunner.Check(entry != null && entry.RenderInfo != null &&
                    entry.RenderInfo.RequestedEncoder == "auto" && entry.RenderInfo.Renderer == "gdi-cpu" &&
                    entry.RenderInfo.Fallback && entry.RenderInfo.FrameCount == 39955 &&
                    entry.RenderInfo.EncodeSeconds.Value == 2.25,
                    "History keeps replay provenance and timings");
                TestRunner.Check(entry.Mp4Path == Path.Combine(run, "output.mp4"),
                    "A run-local movie is stored relative to the run");

                string outside = Path.Combine(root, "elsewhere.mp4");
                sidecar.Mp4File = outside;
                store.RecordRender(run, sidecar);
                entry = store.List().Find(item =>
                    String.Equals(item.Folder, run, StringComparison.OrdinalIgnoreCase));
                TestRunner.Check(entry != null && entry.Mp4Path == outside,
                    "A movie outside the run keeps its absolute path");
            }
            finally { DeleteTree(root); }
        }

        private static void RenderStepEmitsSafetyArguments()
        {
            string plain = RenderStep.BuildReplayArgs("C:\\run\\show.log.jsonl", "C:\\run\\output.mp4",
                60, "1/2", "cpu", true, 0);
            TestRunner.Check(!plain.Contains("--allow-large-export") && !plain.Contains("--cancel-file"),
                "Ordinary renders do not opt into large exports or cancellation files");
            string guarded = RenderStep.BuildReplayArgs("C:\\run\\show.log.jsonl", "C:\\run\\output.mp4",
                60, "1/2", "cpu", true, 60, true, "C:\\tmp\\render.cancel");
            TestRunner.Check(guarded.Contains("--allow-large-export"),
                "Confirmed large exports pass explicit permission");
            TestRunner.Check(guarded.Contains("--cancel-file \"C:\\tmp\\render.cancel\""),
                "The panel hands the replay a cancellable marker path");
            TestRunner.Check(guarded.Contains("--stats-background-opacity 60"),
                "HUD opacity stays on the command line");
        }
    }
}
