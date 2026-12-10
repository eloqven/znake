using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using Znake.ControlPanel;
using Znake.Replay;

namespace Znake.Tests
{
    internal static class ReplayExportTests
    {
        public static void Run()
        {
            OutputAliasesAreRejected();
            ReservedNamesAreRejectedAnywhere();
            LinkedFolderAliasesAreRejected();
            LargeExportPolicy();
            MetadataRoundTrip();
            PairPublicationIsTransactional();
            InterruptedPublicationIsRolledBack();
            DestinationLockIsExclusive();
            ExportCancellationObservesItsMarker();
            CancellationPreservesPublishedPair();
            CancellationDuringStreamingPreservesPublishedPair();
            PanelCancellationSemantics();
            RenderJobOwnsProcessTree();
            HistoryStoresRelativeAndAbsoluteMovies();
            RenderStepEmitsSafetyArguments();
            EncoderDiagnosticsAreBoundedAndTruthful();
            EncoderJobAccountsForChildProcesses();
            FrameRelativePipelinePreservesExactFrames();
            HudMaskReuseIsPixelExact();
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

        // A run artifact keeps its name wherever it lives: an export may not
        // take the name of the live checkpoint, its recovery copy, the lock or
        // any other file a recording owns.
        private static void ReservedNamesAreRejectedAnywhere()
        {
            string root = TempRoot();
            try
            {
                string run = Path.Combine(root, "run");
                string other = Path.Combine(root, "other");
                Directory.CreateDirectory(run);
                Directory.CreateDirectory(other);
                string log = Path.Combine(run, "show.log.jsonl");
                File.WriteAllText(log, "");
                string background = Path.Combine(run, "show.first-frame.png");
                File.WriteAllText(background, "png");

                string[] reserved =
                {
                    "world.json", "world.previous.json", "world.lock", "world.recovery.json",
                    "progress.json", "render.json", "series.jsonl", "status.log", "run-info.txt",
                    "show.log.jsonl", "show.first-frame.png", "background.png", "stop.signal"
                };
                foreach (string name in reserved)
                {
                    TestRunner.Check(Throws(delegate
                    {
                        Znake.Replay.Program.ValidateOutputPath(log, Path.Combine(other, name), background);
                    }), "A reserved run artifact name is rejected in any folder: " + name);
                }
                TestRunner.Check(Throws(delegate
                {
                    Znake.Replay.Program.ValidateOutputPath(log, Path.Combine(other, "WORLD.RECOVERY.JSON"), background);
                }), "A reserved run artifact name is rejected regardless of case");
                TestRunner.Check(!Throws(delegate
                {
                    Znake.Replay.Program.ValidateOutputPath(log, Path.Combine(other, "show-replay.mp4"), background);
                }), "An ordinary movie name is accepted in any folder");
            }
            finally { DeleteTree(root); }
        }

        // A junction cannot hide the protected artifacts of a run behind
        // another path.
        private static void LinkedFolderAliasesAreRejected()
        {
            string root = TempRoot();
            try
            {
                string run = Path.Combine(root, "run");
                Directory.CreateDirectory(run);
                string log = Path.Combine(run, "show.log.jsonl");
                File.WriteAllText(log, "");
                string background = Path.Combine(run, "background.dat");
                File.WriteAllText(background, "png");
                string link = Path.Combine(root, "link");
                if (!TryCreateJunction(link, run))
                {
                    Console.WriteLine("Junction aliases skipped: the host refused to create a directory link.");
                    return;
                }
                TestRunner.Check(Throws(delegate
                {
                    Znake.Replay.Program.ValidateOutputPath(log, Path.Combine(link, "background.dat"), background);
                }), "A linked folder cannot hide the replay background");
                TestRunner.Check(Throws(delegate
                {
                    Znake.Replay.Program.ValidateOutputPath(log, Path.Combine(link, "show.log.jsonl"), background);
                }), "A linked folder cannot hide the recording log");
                TestRunner.Check(Throws(delegate
                {
                    Znake.Replay.Program.ValidateOutputPath(log, Path.Combine(link, "world.recovery.json"), background);
                }), "A linked folder cannot hide the run recovery file");
            }
            finally
            {
                RemoveJunction(Path.Combine(root, "link"));
                DeleteTree(root);
            }
        }

        private static bool TryCreateJunction(string link, string target)
        {
            try
            {
                var info = new ProcessStartInfo("cmd.exe",
                    "/d /c mklink /J \"" + link + "\" \"" + target + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process process = Process.Start(info))
                {
                    process.StandardOutput.ReadToEnd();
                    process.StandardError.ReadToEnd();
                    process.WaitForExit(15000);
                    return Directory.Exists(link);
                }
            }
            catch (Exception) { return false; }
        }

        private static void RemoveJunction(string link)
        {
            try
            {
                if (!Directory.Exists(link)) return;
                var info = new ProcessStartInfo("cmd.exe", "/d /c rmdir \"" + link + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process process = Process.Start(info))
                {
                    process.StandardOutput.ReadToEnd();
                    process.StandardError.ReadToEnd();
                    process.WaitForExit(15000);
                }
            }
            catch (Exception) { }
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
                    HudSeconds = 0.25,
                    ReadbackSeconds = 0.125,
                    PipeSeconds = 0.25,
                    QueueWaitSeconds = 0.0625,
                    OverlappedSeconds = 0.03125,
                    EncodeMuxFinalizeSeconds = 1.0,
                    RenderCpuSeconds = 1.5,
                    EncoderCpuSeconds = 2.25,
                    RenderCpuUtilizationPercent = 18.75,
                    EncoderCpuCores = 0.9,
                    EncoderCpuSource = "job",
                    EncoderProcesses = 2,
                    ThroughputFps = 15982,
                    OutputDurationSeconds = 665.9166667,
                    RealtimeFactor = 266.3666667,
                    PipelineDepth = 2,
                    EncoderProbeSeconds = 0.5,
                    FfmpegVersion = "ffmpeg version test",
                    EncoderProbe = "nvenc:not-advertised; amf:ok",
                    ColorConversion = "ffmpeg-swscale",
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
                    read.HudSeconds == 0.25 && read.QueueWaitSeconds == 0.0625 &&
                    read.OverlappedSeconds == 0.03125 && read.EncodeMuxFinalizeSeconds == 1.0 &&
                    read.RenderCpuSeconds == 1.5 && read.EncoderCpuSeconds == 2.25 &&
                    read.RenderCpuUtilizationPercent == 18.75 && read.EncoderCpuCores == 0.9 &&
                    read.EncoderCpuSource == "job" && read.EncoderProcesses == 2 &&
                    read.ThroughputFps == 15982 && read.OutputDurationSeconds == 665.9166667 &&
                    read.RealtimeFactor == 266.3666667 && read.PipelineDepth == 2 &&
                    read.EncoderProbeSeconds == 0.5 && read.FfmpegVersion == "ffmpeg version test" &&
                    read.EncoderProbe == "nvenc:not-advertised; amf:ok" &&
                    read.ColorConversion == "ffmpeg-swscale" &&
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
                TestRunner.Check(json.IndexOf("\"hudSeconds\"", StringComparison.Ordinal) < 0 &&
                    json.IndexOf("\"pipelineDepth\"", StringComparison.Ordinal) < 0 &&
                    json.IndexOf("\"encoderProbe\"", StringComparison.Ordinal) < 0,
                    "Absent optional stage timings are omitted");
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

        // A publication that was killed between its two renames leaves the
        // destination with a new movie beside stale metadata. The journal makes
        // that state recoverable.
        private static void InterruptedPublicationIsRolledBack()
        {
            string root = TempRoot();
            try
            {
                string mp4 = Path.Combine(root, "output.mp4");
                string sidecar = mp4 + ".render.json";
                string journalPath = Znake.Replay.Program.RenderPublishJournalPath(mp4);
                string stagedMp4 = Path.Combine(root, "staged.mp4");
                string stagedSidecar = Path.Combine(root, "staged.render.json");

                // The pair was fully renamed but the journal was never closed.
                File.WriteAllText(mp4, "new-mp4");
                File.WriteAllText(sidecar, "new-sidecar");
                string backupMp4 = mp4 + ".interrupted.bak";
                string backupSidecar = sidecar + ".interrupted.bak";
                File.WriteAllText(backupMp4, "old-mp4");
                File.WriteAllText(backupSidecar, "old-sidecar");
                Znake.Replay.Program.WritePublishJournal(journalPath, new RenderPublishJournal
                {
                    Output = mp4,
                    Sidecar = sidecar,
                    StagedMp4 = stagedMp4,
                    StagedSidecar = stagedSidecar,
                    BackupMp4 = backupMp4,
                    BackupSidecar = backupSidecar,
                    Mp4Pending = true,
                    SidecarPending = true,
                    Mp4Published = true,
                    SidecarPublished = true,
                    Completed = false
                });
                TestRunner.Check(File.Exists(journalPath),
                    "An interrupted publication leaves a recoverable journal");
                Znake.Replay.Program.RecoverInterruptedPublish(mp4);
                TestRunner.Check(File.ReadAllText(mp4) == "old-mp4" &&
                    File.ReadAllText(sidecar) == "old-sidecar",
                    "An interrupted publication is rolled back to the previous pair");
                TestRunner.Check(!File.Exists(journalPath) && !File.Exists(backupMp4) &&
                    !File.Exists(backupSidecar),
                    "Recovery consumes the journal and its backups");

                // The movie was renamed but the metadata never was: the
                // destination must not keep a movie without its metadata.
                File.WriteAllText(mp4, "new-mp4");
                Znake.Replay.Program.WritePublishJournal(journalPath, new RenderPublishJournal
                {
                    Output = mp4,
                    Sidecar = sidecar,
                    StagedMp4 = stagedMp4,
                    StagedSidecar = stagedSidecar,
                    Mp4Pending = true,
                    SidecarPending = false,
                    Mp4Published = true,
                    SidecarPublished = false,
                    Completed = false
                });
                Znake.Replay.Program.RecoverInterruptedPublish(mp4);
                TestRunner.Check(!File.Exists(mp4) && File.ReadAllText(sidecar) == "old-sidecar",
                    "A half published movie is removed and the previous metadata is kept");

                // A completed journal only leaves bookkeeping behind.
                File.WriteAllText(mp4, "new-mp4");
                File.WriteAllText(sidecar, "new-sidecar");
                Znake.Replay.Program.WritePublishJournal(journalPath, new RenderPublishJournal
                {
                    Output = mp4,
                    Sidecar = sidecar,
                    StagedMp4 = stagedMp4,
                    StagedSidecar = stagedSidecar,
                    Mp4Pending = true,
                    SidecarPending = true,
                    Mp4Published = true,
                    SidecarPublished = true,
                    Completed = true
                });
                Znake.Replay.Program.RecoverInterruptedPublish(mp4);
                TestRunner.Check(File.ReadAllText(mp4) == "new-mp4" &&
                    File.ReadAllText(sidecar) == "new-sidecar" && !File.Exists(journalPath),
                    "A completed publication is kept and its journal is cleared");
            }
            finally { DeleteTree(root); }
        }

        // Two exports may not interleave their publication renames.
        private static void DestinationLockIsExclusive()
        {
            string root = TempRoot();
            try
            {
                string mp4 = Path.Combine(root, "output.mp4");
                using (RenderDestinationLock first = Znake.Replay.Program.AcquireDestination(mp4))
                {
                    TestRunner.Check(first != null && File.Exists(mp4 + ".render.lock"),
                        "A claimed destination holds an exclusive lock");
                    TestRunner.Check(Throws(delegate { Znake.Replay.Program.AcquireDestination(mp4); }),
                        "A second export cannot claim the same destination");
                }
                TestRunner.Check(!File.Exists(mp4 + ".render.lock"),
                    "The destination lock is released when the export ends");
                using (RenderDestinationLock again = Znake.Replay.Program.AcquireDestination(mp4))
                {
                    TestRunner.Check(again != null,
                        "The destination can be claimed again after the export ends");
                }
                TestRunner.Check(!File.Exists(mp4 + ".render.lock"),
                    "No destination lock is left behind");
            }
            finally { DeleteTree(root); }
        }

        private static void ExportCancellationObservesItsMarker()
        {
            string root = TempRoot();
            bool previous = Znake.Replay.Program.ConsoleCanceled;
            try
            {
                Znake.Replay.Program.ConsoleCanceled = false;
                string absent = Path.Combine(root, "absent.cancel");
                var cancellation = new ExportCancellation(absent);
                TestRunner.Check(!cancellation.IsCancellationRequested,
                    "An absent marker does not cancel an export");
                TestRunner.Check(!Throws(delegate { cancellation.ThrowIfCancellationRequested(); }),
                    "An absent marker does not interrupt an export");
                File.WriteAllText(absent, "cancel");
                TestRunner.Check(cancellation.IsCancellationRequested,
                    "A present marker cancels an export");
                TestRunner.Check(Throws(delegate { cancellation.ThrowIfCancellationRequested(); }),
                    "A present marker interrupts an export");
                TestRunner.Check(!new ExportCancellation(null).IsCancellationRequested,
                    "No marker path never cancels an export");
                TestRunner.Check(!new ExportCancellation("").IsCancellationRequested,
                    "An empty marker path never cancels an export");
                TestRunner.Check(!new ExportCancellation("   ").IsCancellationRequested,
                    "A blank marker path never cancels an export");
            }
            finally
            {
                Znake.Replay.Program.ConsoleCanceled = previous;
                DeleteTree(root);
            }
        }

        // A canceled export exits with code 3, never reports completion and
        // leaves the published pair byte-identical.
        private static void CancellationPreservesPublishedPair()
        {
            string root = TempRoot();
            try
            {
                string folder = Path.Combine(root, "run");
                Directory.CreateDirectory(folder);
                CreateRecording(folder, 4);
                string log = Path.Combine(folder, "show.log.jsonl");
                string mp4 = Path.Combine(folder, "output.mp4");
                string sidecar = mp4 + ".render.json";
                byte[] oldMp4 = Encoding.UTF8.GetBytes("previous-movie");
                byte[] oldSidecar = Encoding.UTF8.GetBytes("previous-metadata");
                File.WriteAllBytes(mp4, oldMp4);
                File.WriteAllBytes(sidecar, oldSidecar);

                string marker = Path.Combine(folder, "render.cancel");
                File.WriteAllText(marker, "cancel");

                TextWriter previousOut = Console.Out;
                var captured = new StringWriter();
                int exit;
                try
                {
                    Console.SetOut(captured);
                    exit = Znake.Replay.Program.Run(new[]
                    {
                        "--log", log, "--out", mp4, "--ticks-per-frame", "1", "--fps", "30",
                        "--encoder", "cpu", "--cancel-file", marker
                    });
                }
                finally { Console.SetOut(previousOut); }

                string output = captured.ToString();
                TestRunner.Check(exit == 3, "A canceled export exits with code 3");
                TestRunner.Check(output.IndexOf("ZNAKE_RENDER_PROGRESS|complete", StringComparison.Ordinal) < 0,
                    "A canceled export never reports completion");
                TestRunner.Check(File.ReadAllBytes(mp4).SequenceEqual(oldMp4) &&
                    File.ReadAllBytes(sidecar).SequenceEqual(oldSidecar),
                    "A canceled export leaves the published pair byte-identical");
                TestRunner.Check(Directory.GetFiles(folder, "*.mp4").Length == 1 &&
                    Directory.GetFiles(folder, "*.tmp").Length == 0 &&
                    Directory.GetFiles(folder, "*.render.commit.json").Length == 0 &&
                    Directory.GetFiles(folder, "*.render.lock").Length == 0,
                    "A canceled export leaves no staged file, journal or lock behind");
            }
            finally { DeleteTree(root); }
        }

        // The same contract when the cancel arrives while the encoder runs.
        private static void CancellationDuringStreamingPreservesPublishedPair()
        {
            string root = TempRoot();
            try
            {
                string folder = Path.Combine(root, "run");
                Directory.CreateDirectory(folder);
                CreateRecording(folder, 8);
                string log = Path.Combine(folder, "show.log.jsonl");
                string mp4 = Path.Combine(folder, "output.mp4");
                string sidecar = mp4 + ".render.json";
                byte[] oldMp4 = Encoding.UTF8.GetBytes("previous-movie");
                byte[] oldSidecar = Encoding.UTF8.GetBytes("previous-metadata");
                File.WriteAllBytes(mp4, oldMp4);
                File.WriteAllBytes(sidecar, oldSidecar);

                string marker = Path.Combine(folder, "render.cancel");
                string fake = Path.Combine(folder, "fake-ffmpeg.cmd");
                File.WriteAllText(fake,
                    "@echo off\r\n" +
                    "if \"%2\"==\"-version\" (echo ffmpeg version fake-test & exit /b 0)\r\n" +
                    "echo cancel>\"" + marker + "\"\r\n" +
                    "ping -n 6 127.0.0.1 >nul\r\n",
                    new UTF8Encoding(false));

                TextWriter previousOut = Console.Out;
                var captured = new StringWriter();
                int exit;
                try
                {
                    Console.SetOut(captured);
                    exit = Znake.Replay.Program.Run(new[]
                    {
                        "--log", log, "--out", mp4, "--ticks-per-frame", "1", "--fps", "30",
                        "--encoder", "cpu", "--ffmpeg", fake, "--cancel-file", marker,
                        "--pipeline-depth", "1"
                    });
                }
                finally { Console.SetOut(previousOut); }

                string output = captured.ToString();
                TestRunner.Check(exit == 3, "A canceled stream exits with code 3");
                TestRunner.Check(output.IndexOf("ZNAKE_RENDER_PROGRESS|complete", StringComparison.Ordinal) < 0,
                    "A canceled stream never reports completion");
                TestRunner.Check(File.ReadAllBytes(mp4).SequenceEqual(oldMp4) &&
                    File.ReadAllBytes(sidecar).SequenceEqual(oldSidecar),
                    "A canceled stream leaves the published pair byte-identical");
                TestRunner.Check(Directory.GetFiles(folder, "*.mp4").Length == 1 &&
                    Directory.GetFiles(folder, "*.tmp").Length == 0 &&
                    Directory.GetFiles(folder, "*.render.commit.json").Length == 0 &&
                    Directory.GetFiles(folder, "*.render.lock").Length == 0,
                    "A canceled stream leaves no staged file, journal or lock behind");
            }
            finally { DeleteTree(root); }
        }

        // The panel never reports a canceled render as complete and never
        // force-terminates the replay while it is publishing the new pair.
        private static void PanelCancellationSemantics()
        {
            TestRunner.Check(RenderStep.ClassifyRenderOutcome(0, false, true) == RenderStep.RenderOutcome.Complete,
                "A published movie with exit code 0 is a completed render");
            TestRunner.Check(RenderStep.ClassifyRenderOutcome(3, true, true) == RenderStep.RenderOutcome.Canceled,
                "A canceled render keeps the previous movie and is not reported complete");
            TestRunner.Check(RenderStep.ClassifyRenderOutcome(0, true, false) == RenderStep.RenderOutcome.Canceled,
                "A canceled render without a movie is reported canceled");
            TestRunner.Check(RenderStep.ClassifyRenderOutcome(1, false, false) == RenderStep.RenderOutcome.Failed,
                "A failed render is reported as a failure");

            string command = Environment.GetEnvironmentVariable("ComSpec");
            if (String.IsNullOrEmpty(command)) command = "cmd.exe";
            var info = new ProcessStartInfo(command, "/c ping -n 30 127.0.0.1 > nul")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using (RenderJob job = RenderJob.Create())
            using (Process process = Process.Start(info))
            {
                TestRunner.Check(job != null && job.TryAssign(process),
                    "The fake replay process joins the render job");
                TestRunner.Check(!RenderStep.AwaitCancellation(process, job, true, 500),
                    "A stuck replay is not force-terminated while it publishes");
                TestRunner.Check(!process.HasExited,
                    "The publish window keeps the replay process alive");
                TestRunner.Check(RenderStep.AwaitCancellation(process, job, false, 500),
                    "A stuck replay is terminated once the publish window is over");
                TestRunner.Check(process.WaitForExit(5000),
                    "The replay process tree is gone after the cancellation");
            }
        }

        private static void CreateRecording(string folder, int ticks)
        {
            var world = new World(16, 10, 77, null, 10);
            world.StartShow(2, true, true);
            using (ShowLog log = ShowLog.Open(folder, 1))
            {
                log.Start(world, new SaverSettings(), new Rectangle(0, 0, 160, 100), null, Point.Empty, 4);
                for (int tick = 0; tick <= ticks; tick++)
                {
                    world.Ticks = tick;
                    world.ShowSeconds = tick * World.StepSeconds;
                    world.Fruits.Add(new Fruit(world.NewId(), world.Snakes[0], new Cell(tick * 2, 0), 60)
                        { Tone = new Rgb(tick == 0 ? 255 : 0, tick == 1 ? 255 : 0, tick == 2 ? 255 : 0) });
                    if (tick == ticks) world.ShowComplete = true;
                    log.Record(world, 0, true, 0);
                }
            }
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
                    HudSeconds = 0.5,
                    QueueWaitSeconds = 0.125,
                    RenderCpuSeconds = 1.75,
                    EncoderCpuSeconds = 2.5,
                    ThroughputFps = 17757.8,
                    PipelineDepth = 2,
                    FfmpegVersion = "ffmpeg version test",
                    EncoderProbe = "nvenc:not-advertised",
                    ColorConversion = "ffmpeg-swscale",
                    Mp4File = "output.mp4"
                };
                store.RecordRender(run, sidecar);
                HistoryEntry entry = store.List().Find(item =>
                    String.Equals(item.Folder, run, StringComparison.OrdinalIgnoreCase));
                TestRunner.Check(entry != null && entry.RenderInfo != null &&
                    entry.RenderInfo.RequestedEncoder == "auto" && entry.RenderInfo.Renderer == "gdi-cpu" &&
                    entry.RenderInfo.Fallback && entry.RenderInfo.FrameCount == 39955 &&
                    entry.RenderInfo.EncodeSeconds.Value == 2.25 &&
                    entry.RenderInfo.HudSeconds.Value == 0.5 &&
                    entry.RenderInfo.QueueWaitSeconds.Value == 0.125 &&
                    entry.RenderInfo.PipelineDepth.Value == 2 &&
                    entry.RenderInfo.FfmpegVersion == "ffmpeg version test",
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

        private static void EncoderDiagnosticsAreBoundedAndTruthful()
        {
            string root = TempRoot();
            try
            {
                string fake = Path.Combine(root, "fake-ffmpeg.cmd");
                string script =
                    "@echo off\r\n" +
                    "if \"%2\"==\"-version\" (echo ffmpeg version fake-test & exit /b 0)\r\n" +
                    "if \"%2\"==\"-encoders\" (echo  V....D h264_nvenc & echo  V....D h264_amf & echo  V....D h264_qsv & exit /b 0)\r\n" +
                    "if \"%2\"==\"-hwaccels\" (echo Hardware acceleration methods: & echo d3d11va & exit /b 0)\r\n" +
                    "echo %* | findstr /C:\"h264_amf\" >nul\r\n" +
                    "if not errorlevel 1 (echo amf-ok 1>&2 & exit /b 0)\r\n" +
                    "echo [h264_nvenc @ 000] Cannot load nvcuda.dll 1>&2\r\n" +
                    "exit /b 7\r\n";
                File.WriteAllText(fake, script, new UTF8Encoding(false));

                EncoderDiagnosticsReport report = Znake.Replay.Program.DiagnoseEncoders(fake, "all", 1000);
                TestRunner.Check(report.FfmpegVersion != null && report.FfmpegVersion.Contains("fake-test"),
                    "Diagnostics report the actual FFmpeg version");
                TestRunner.Check(report.Encoders.Any(line => line.Contains("h264_nvenc")) &&
                    report.Encoders.Any(line => line.Contains("h264_amf")),
                    "Diagnostics list advertised H.264 encoders");
                TestRunner.Check(report.Hwaccels.Contains("d3d11va"),
                    "Diagnostics list compiled hardware acceleration methods");
                TestRunner.Check(report.Probes.Count == 2 && report.Probes[0].Codec == "h264_nvenc" &&
                    report.Probes[0].Status == "exit" && report.Probes[0].ExitCode == 7 &&
                    report.Probes[0].Stderr.Contains("Cannot load nvcuda.dll") &&
                    report.Probes[0].Stderr.Length <= 2048,
                    "A failed probe keeps bounded stderr and its real exit code");
                TestRunner.Check(report.Probes[1].Codec == "h264_amf" && report.Probes[1].Status == "ok" &&
                    report.Selected == "h264_amf",
                    "Diagnostics select the first encoder that actually initializes");

                EncoderDiagnosticsReport explicitReport = Znake.Replay.Program.DiagnoseEncoders(fake, "nvenc", 1000);
                TestRunner.Check(explicitReport.Selected == "libx264" &&
                    explicitReport.FallbackReason != null &&
                    explicitReport.FallbackReason.Contains("nvenc:exit-7"),
                    "Explicit hardware failure reports a truthful bounded fallback reason");

                string noQsv = Path.Combine(root, "no-qsv-ffmpeg.cmd");
                File.WriteAllText(noQsv,
                    "@echo off\r\n" +
                    "if \"%2\"==\"-version\" (echo ffmpeg version fake-test & exit /b 0)\r\n" +
                    "if \"%2\"==\"-encoders\" (echo  V....D h264_nvenc & exit /b 0)\r\n" +
                    "if \"%2\"==\"-hwaccels\" (echo d3d11va & exit /b 0)\r\n" +
                    "exit /b 0\r\n", new UTF8Encoding(false));
                EncoderDiagnosticsReport absent = Znake.Replay.Program.DiagnoseEncoders(noQsv, "qsv", 1000);
                TestRunner.Check(absent.Selected == "libx264" && absent.Probes.Count == 1 &&
                    absent.Probes[0].Status == "not-advertised" &&
                    absent.FallbackReason.Contains("qsv:not-advertised"),
                    "An unadvertised encoder is reported without being launched");

                string slow = Path.Combine(root, "slow-ffmpeg.cmd");
                File.WriteAllText(slow,
                    "@echo off\r\n" +
                    "if \"%2\"==\"-version\" (echo ffmpeg version fake-test & exit /b 0)\r\n" +
                    "if \"%2\"==\"-encoders\" (echo  V....D h264_qsv & exit /b 0)\r\n" +
                    "if \"%2\"==\"-hwaccels\" (echo d3d11va & exit /b 0)\r\n" +
                    ":spin\r\n" +
                    "goto spin\r\n", new UTF8Encoding(false));
                EncoderDiagnosticsReport timedOut = Znake.Replay.Program.DiagnoseEncoders(slow, "qsv", 300);
                TestRunner.Check(timedOut.Selected == "libx264" && timedOut.Probes.Count == 1 &&
                    timedOut.Probes[0].Status == "timeout" &&
                    timedOut.FallbackReason.Contains("qsv:timeout"),
                    "A hung probe is killed and reported as a timeout");
            }
            finally { DeleteTree(root); }
        }

        private static void EncoderJobAccountsForChildProcesses()
        {
            string root = TempRoot();
            try
            {
                string wrapper = Path.Combine(root, "encoder-wrapper.cmd");
                File.WriteAllText(wrapper,
                    "@echo off\r\n" +
                    "ping -n 2 127.0.0.1 >nul\r\n" +
                    "powershell -NoProfile -Command \"$t=[Diagnostics.Stopwatch]::StartNew(); while($t.ElapsedMilliseconds -lt 300){}\"\r\n",
                    new UTF8Encoding(false));
                var info = new ProcessStartInfo("cmd.exe", "/c \"" + wrapper + "\"");
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                using (EncoderJob job = EncoderJob.TryCreate())
                {
                    TestRunner.Check(job != null, "Encoder job accounting is available");
                    using (Process process = Process.Start(info))
                    {
                        TestRunner.Check(job.TryAssign(process), "The encoder process joins its accounting job");
                        process.WaitForExit();
                        double seconds;
                        int processes;
                        TestRunner.Check(job.TryGetCpuSeconds(out seconds, out processes) &&
                            processes >= 2 && seconds >= 0.2,
                            "Encoder job CPU includes the launcher's child process");
                    }
                }
            }
            finally { DeleteTree(root); }
        }

        private static void FrameRelativePipelinePreservesExactFrames()
        {
            string ffmpeg = Znake.Replay.Program.FindFfmpeg();
            if (ffmpeg == null) return;
            string folder = TempRoot();
            try
            {
                var world = new World(16, 10, 77, null, 10);
                world.StartShow(2, true, true);
                using (ShowLog log = ShowLog.Open(folder, 1))
                {
                    log.Start(world, new SaverSettings(), new Rectangle(0, 0, 160, 100), null, Point.Empty, 4);
                    for (int tick = 0; tick <= 2; tick++)
                    {
                        world.Ticks = tick;
                        world.ShowSeconds = tick * World.StepSeconds;
                        world.Fruits.Add(new Fruit(world.NewId(), world.Snakes[0], new Cell(tick * 2, 0), 60)
                            { Tone = new Rgb(tick == 0 ? 255 : 0, tick == 1 ? 255 : 0, tick == 2 ? 255 : 0) });
                        if (tick == 2) world.ShowComplete = true;
                        log.Record(world, 0, true, 0);
                    }
                }

                string logPath = Path.Combine(folder, "show.log.jsonl");
                string one = Path.Combine(folder, "one.mp4");
                string three = Path.Combine(folder, "three.mp4");
                int exitOne = Znake.Replay.Program.Run(new[]
                {
                    "--log", logPath, "--out", one, "--ticks-per-frame", "1",
                    "--fps", "30", "--encoder", "cpu", "--pipeline-depth", "1"
                });
                int exitThree = Znake.Replay.Program.Run(new[]
                {
                    "--log", logPath, "--out", three, "--ticks-per-frame", "1",
                    "--fps", "30", "--encoder", "cpu", "--pipeline-depth", "3"
                });
                TestRunner.Check(exitOne == 0 && exitThree == 0,
                    "Frame-relative replay renders through both pipeline depths");

                ReplayRenderMetadata metaOne = Znake.Replay.Program.TryReadRenderMetadata(one + ".render.json");
                ReplayRenderMetadata metaThree = Znake.Replay.Program.TryReadRenderMetadata(three + ".render.json");
                TestRunner.Check(metaOne != null && metaThree != null &&
                    metaOne.FrameCount == 3 && metaThree.FrameCount == 3 &&
                    metaOne.PipelineDepth == 1 && metaThree.PipelineDepth == 3,
                    "Pipeline depth is recorded and the exact frame count is unchanged");
                TestRunner.Check(metaOne.HudSeconds >= 0 && metaOne.PaintSeconds >= 0 &&
                    metaOne.ThroughputFps > 0 && metaOne.OutputDurationSeconds == 0.1 &&
                    metaOne.RenderCpuSeconds >= 0 && metaOne.EncoderCpuSeconds >= 0,
                    "Frame-relative exports publish separated stage timings and throughput");

                byte[] rawOne = DecodeRgb(ffmpeg, one);
                byte[] rawThree = DecodeRgb(ffmpeg, three);
                TestRunner.Check(rawOne.Length == rawThree.Length && rawOne.SequenceEqual(rawThree),
                    "Bounded pipeline depth preserves exact frame order and pixels");
            }
            finally { DeleteTree(folder); }
        }

        private static byte[] DecodeRgb(string ffmpeg, string mp4)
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
                TestRunner.Check(process.ExitCode == 0, "Pipeline output decodes cleanly");
                return rgb.ToArray();
            }
        }

        private static void HudMaskReuseIsPixelExact()
        {
            var start = new Znake.Replay.Record { Square = 8, Width = 80, Height = 60 };
            var first = new Znake.Replay.Record
            {
                Moves = 123456, Population = 21, Tick = 987, MovesPerSecond = 12.5, VisibleSeconds = 123.4
            };
            var second = new Znake.Replay.Record
            {
                Moves = 7, Population = 1, Tick = 2, MovesPerSecond = 0.1, VisibleSeconds = 0.2
            };
            Color background = Color.FromArgb(20, 80, 140);
            using (var reused = new Bitmap(640, 480, PixelFormat.Format32bppArgb))
            using (var fresh = new Bitmap(640, 480, PixelFormat.Format32bppArgb))
            {
                using (var graphics = Graphics.FromImage(reused)) graphics.Clear(background);
                using (var graphics = Graphics.FromImage(fresh)) graphics.Clear(background);
                using (var painter = new Znake.Replay.Program.HudPainter(start))
                using (var previous = new Bitmap(640, 480, PixelFormat.Format32bppArgb))
                {
                    using (var graphics = Graphics.FromImage(previous)) graphics.Clear(background);
                    painter.Paint(previous, start, first, 60);
                    painter.Paint(reused, start, second, 60);
                }
                using (var painter = new Znake.Replay.Program.HudPainter(start))
                    painter.Paint(fresh, start, second, 60);

                bool identical = true;
                for (int y = 0; y < 140 && identical; y++)
                    for (int x = 0; x < 420; x++)
                        if (reused.GetPixel(x, y).ToArgb() != fresh.GetPixel(x, y).ToArgb())
                        {
                            Console.WriteLine("HUD mismatch at " + x + "," + y + " reused=" +
                                reused.GetPixel(x, y) + " fresh=" + fresh.GetPixel(x, y));
                            identical = false;
                            break;
                        }
                TestRunner.Check(identical, "A reused HUD mask is pixel-identical to a fresh mask");
            }
        }
    }
}
