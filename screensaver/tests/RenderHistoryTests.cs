using System;
using System.Collections.Generic;

namespace Znake.Tests
{
    internal static class RenderHistoryTests
    {
        public static void Run()
        {
            RenderStepArgsBuilder();
            RenderProgressProtocol();
            RenderJsonCreation();
            ReRenderWithoutRunner();
            HistoryStarPersistence();
            CompareViewSeriesParsing();
        }

        private static void RenderProgressProtocol()
        {
            RenderProgress p;
            var sample=new RenderProgress("frames",250,1000,"libx264",5000);
            TestRunner.Check(RenderProgress.TryParse(sample.Line(),out p)&&p.Done==250&&p.Total==1000,
                "Render progress protocol preserves exact frame counts");
            TestRunner.Near(p.Percent,25,0,"Frame progress is exact");
            TestRunner.Near(p.FramesPerSecond,50,0,"Throughput uses measured wall time");
            TestRunner.Near(p.RemainingSeconds.Value,15,0,"ETA uses remaining frames and throughput");
            TestRunner.Near(new RenderProgress("finalize",1000,1000,"libx264",5000).Percent,99.9,0,
                "Submitted frames alone cannot report completion");
            TestRunner.Near(new RenderProgress("complete",1000,1000,"libx264",5000).Percent,100,0,
                "Published output reports completion");
            TestRunner.Check(!RenderProgress.TryParse("streamed 250 frames",out p) &&
                !RenderProgress.TryParse(new RenderProgress("frames",1001,1000,"libx264",1).Line(),out p) &&
                !RenderProgress.TryParse(new RenderProgress("complete",1,2,"libx264",1).Line(),out p),
                "Malformed or incomplete progress is rejected");
            TestRunner.Check(RenderProgress.TryParse(new RenderProgress("retry",0,1000,"libx264",0).Line(),out p)&&
                p.Percent==0&&!p.RemainingSeconds.HasValue,"Fallback resets percentage and ETA");
        }

        private static void RenderStepArgsBuilder()
        {
            double fps   = 30.0;
            string ratio = "1/60";
            bool   vision = true;
            string enc   = "auto";
            string logPath = "/run/show.log.jsonl";
            string mp4   = "/run/output.mp4";

            string args = Znake.ControlPanel.RenderStep.BuildReplayArgs(logPath, mp4, fps, ratio, enc, vision);

            TestRunner.Check(args.Contains("--fps 30"),    "RenderStep: fps 30");
            TestRunner.Check(args.Contains("--ticks-per-frame 1/60"), "RenderStep: exact fractional ticks per frame");
            TestRunner.Check(!args.Contains("--speed") && !args.Contains("--game-time"), "RenderStep uses frame-relative timing");
            TestRunner.Check(args.Contains("--vision"),    "RenderStep: vision flag");
            TestRunner.Check(args.Contains("--encoder auto"), "RenderStep: encoder auto");
            TestRunner.Check(args.Contains("--log \"/run/show.log.jsonl\""), "RenderStep: --log flag");
            TestRunner.Check(args.Contains("--out \"/run/output.mp4\""), "RenderStep: --out flag");
            TestRunner.Check(!args.Contains("--output"), "RenderStep: no unknown --output flag");
        }

        private static void RenderJsonCreation()
        {
            string tmpDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "znake-test-render-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            System.IO.Directory.CreateDirectory(tmpDir);
            try
            {
                var history = new Znake.ControlPanel.HistoryStore(tmpDir);
                string folder = System.IO.Path.Combine(tmpDir, "run001");
                System.IO.Directory.CreateDirectory(folder);

                var sidecar = new Znake.ControlPanel.RenderSidecar
                {
                    Fps           = 12.5,
                    TicksPerFrame = "1/60",
                    VisionOverlay = true,
                    Encoder       = "cpu",
                    Mp4File       = "output.mp4",
                    RenderedUtc   = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture)
                };
                history.RecordRender(folder, sidecar);

                string sidecarPath = System.IO.Path.Combine(folder, "render.json");
                TestRunner.Check(System.IO.File.Exists(sidecarPath), "render.json created");

                // reload history and verify entry has render info
                var list = history.List();
                TestRunner.Check(list.Count == 1, "History has one entry after RecordRender");
                TestRunner.Check(list[0].RenderInfo != null, "RenderInfo populated");
                TestRunner.Check(list[0].RenderInfo.Fps == 12.5, "RenderInfo Fps correct");
                TestRunner.Check(list[0].RenderInfo.TicksPerFrame == "1/60", "RenderInfo ratio preserved exactly");
            }
            finally
            {
                try { System.IO.Directory.Delete(tmpDir, true); } catch (Exception) { }
            }
        }

        private static void ReRenderWithoutRunner()
        {
            // HistoryStore.RecordRender does not require runner to be running — it's standalone
            string tmpDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "znake-test-rerender-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            System.IO.Directory.CreateDirectory(tmpDir);
            try
            {
                var history = new Znake.ControlPanel.HistoryStore(tmpDir);
                string folder = System.IO.Path.Combine(tmpDir, "runX");
                System.IO.Directory.CreateDirectory(folder);

                // Record once
                history.RecordRender(folder, new Znake.ControlPanel.RenderSidecar { Fps = 12.5, Mp4File = "v1.mp4" });
                // Re-render (overwrite)
                history.RecordRender(folder, new Znake.ControlPanel.RenderSidecar { Fps = 30.0, Mp4File = "v2.mp4" });

                var list = history.List();
                TestRunner.Check(list.Count == 1, "Re-render doesn't duplicate history entry");
                TestRunner.Check(list[0].RenderInfo.Fps == 30.0, "Re-render updates Fps");
                TestRunner.Check(list[0].Mp4Path.Contains("v2.mp4"), "Re-render updates mp4 path");
            }
            finally
            {
                try { System.IO.Directory.Delete(tmpDir, true); } catch (Exception) { }
            }
        }

        private static void HistoryStarPersistence()
        {
            string tmpDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "znake-test-star-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            System.IO.Directory.CreateDirectory(tmpDir);
            try
            {
                var history = new Znake.ControlPanel.HistoryStore(tmpDir);
                string folder = System.IO.Path.Combine(tmpDir, "run001");
                System.IO.Directory.CreateDirectory(folder);
                history.RecordOutcome(folder, 99u, null, "stopped", null);

                bool starred = history.ToggleStar(folder);
                TestRunner.Check(starred, "ToggleStar returns true");

                // new instance reads from disk
                var history2 = new Znake.ControlPanel.HistoryStore(tmpDir);
                var list     = history2.List();
                TestRunner.Check(list.Count == 1, "History loaded from disk");
                TestRunner.Check(list[0].Starred, "Star persists across restart");

                // un-star
                bool unstarred = history2.ToggleStar(folder);
                TestRunner.Check(!unstarred, "ToggleStar returns false on second call");
            }
            finally
            {
                try { System.IO.Directory.Delete(tmpDir, true); } catch (Exception) { }
            }
        }

        private static void CompareViewSeriesParsing()
        {
            string tmpDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "znake-test-compare-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            System.IO.Directory.CreateDirectory(tmpDir);
            try
            {
                // write a simple series.jsonl
                string jsonl = System.IO.Path.Combine(tmpDir, "series.jsonl");
                var rows = new string[]
                {
                    "{\"gameSeconds\":1.0,\"population\":5,\"moves\":10,\"cast\":10}",
                    "{\"gameSeconds\":2.0,\"population\":4,\"moves\":20,\"cast\":10}",
                    "{\"gameSeconds\":3.0,\"population\":3,\"moves\":31,\"cast\":10}"
                };
                System.IO.File.WriteAllLines(jsonl, rows);

                var series = Znake.ControlPanel.HistoryStore.ReadSeries(tmpDir);
                TestRunner.Check(series.Count == 3, "ReadSeries returns 3 entries");
                TestRunner.Check(series[0].GameSeconds == 1.0, "ReadSeries row 0 GameSeconds");
                TestRunner.Check(series[2].Moves == 31, "ReadSeries row 2 Moves");
            }
            finally
            {
                try { System.IO.Directory.Delete(tmpDir, true); } catch (Exception) { }
            }
        }
    }
}
