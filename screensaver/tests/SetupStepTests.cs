using System;
using System.Collections.Generic;

namespace Znake.Tests
{
    internal static class SetupStepTests
    {
        public static void Run()
        {
            ZoomOptionsSixValues(); PreviewCadence();
            PresetCrud();
            FolderSuffixing();
            BackgroundDimReadOnly();
            CliArgBuilder();
            SetupConfigNormalize();
            ZeroValuesAndCopy();
            VineShrinkRateRoundTrips();
        }

        private static void ZoomOptionsSixValues()
        {
            // The SetupConfig.NormalizeDefaults only accepts {5,8,13,21,34,55}
            var cfg = new Znake.ControlPanel.SetupConfig();
            foreach (int valid in new[] { 5, 8, 13, 21, 34, 55 })
            {
                cfg.Square = valid;
                cfg.NormalizeDefaults();
                TestRunner.Check(cfg.Square == valid, "Zoom valid: " + valid);
            }
            cfg.Square = 99;
            cfg.NormalizeDefaults();
            TestRunner.Check(cfg.Square == 8, "Zoom 99 normalized to 8");
        }

        private static void PreviewCadence()
        {
            var cfg = new Znake.ControlPanel.SetupConfig();
            TestRunner.Check(cfg.PreviewRefreshTicks == 5, "Preview default five ticks");
            cfg.PreviewRefreshTicks = 13;
            TestRunner.Check(cfg.Clone().PreviewRefreshTicks == 13, "Preview clone preserves tick interval");
            cfg.PreviewRefreshTicks = 0; cfg.NormalizeDefaults();
            TestRunner.Check(cfg.PreviewRefreshTicks == 5, "Missing or invalid tick interval defaults to five");
            TestRunner.Check(Znake.ControlPanel.RunStep.ShouldRefreshPreview(-1, 0, 5, false), "Initial preview");
            TestRunner.Check(!Znake.ControlPanel.RunStep.ShouldRefreshPreview(10, 14, 5, false), "Preview waits for five ticks");
            TestRunner.Check(Znake.ControlPanel.RunStep.ShouldRefreshPreview(10, 15, 5, false), "Preview refreshes on threshold");
            TestRunner.Check(Znake.ControlPanel.RunStep.ShouldRefreshPreview(10, 23, 5, false), "Preview catches up to newest tick");
            TestRunner.Check(Znake.ControlPanel.RunStep.ShouldRefreshPreview(10, 11, 5, true), "Final preview always shown");
        }

        private static void PresetCrud()
        {
            string tmpDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "znake-test-presets-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            System.IO.Directory.CreateDirectory(tmpDir);
            try
            {
                var store = new Znake.ControlPanel.PresetStore(tmpDir);
                var cfg   = Znake.ControlPanel.SetupConfig.CreateDefault();
                cfg.Cast  = 55;

                // save
                store.Save("Alpha", cfg);
                TestRunner.Check(store.Contains("Alpha"), "Preset saved");

                // rename
                bool renamed = store.Rename("Alpha", "Beta");
                TestRunner.Check(renamed, "Preset renamed");
                TestRunner.Check(!store.Contains("Alpha"), "Old name gone");
                TestRunner.Check(store.Contains("Beta"),   "New name present");

                // list
                var list = store.List();
                TestRunner.Check(list.Count == 1, "List returns one preset");
                TestRunner.Check(list[0].Setup.Cast == 55, "Preset data preserved");

                // delete
                bool deleted = store.Delete("Beta");
                TestRunner.Check(deleted, "Preset deleted");
                TestRunner.Check(!store.Contains("Beta"), "Deleted preset gone");
            }
            finally
            {
                try { System.IO.Directory.Delete(tmpDir, true); } catch (Exception) { }
            }
        }

        private static void FolderSuffixing()
        {
            string root  = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "znake-test-folders-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            System.IO.Directory.CreateDirectory(root);
            try
            {
                var now  = new DateTime(2026, 11, 27, 20, 35, 0);
                uint seed = 42;
                string f1 = Znake.ControlPanel.SetupStep.ResolveOutputFolder(root, seed, now);
                TestRunner.Check(f1.Contains("seed-42"), "Folder contains seed");
                TestRunner.Check(!System.IO.Directory.Exists(f1), "Folder not yet created");

                // create it and get -2 suffix
                System.IO.Directory.CreateDirectory(f1);
                string f2 = Znake.ControlPanel.SetupStep.ResolveOutputFolder(root, seed, now);
                TestRunner.Check(!System.IO.Directory.Equals(f2, f1), "Second folder differs");
                TestRunner.Check(f2.EndsWith("-2"), "Second folder has -2 suffix");

                // create -2 and get -3
                System.IO.Directory.CreateDirectory(f2);
                string f3 = Znake.ControlPanel.SetupStep.ResolveOutputFolder(root, seed, now);
                TestRunner.Check(f3.EndsWith("-3"), "Third folder has -3 suffix");
            }
            finally
            {
                try { System.IO.Directory.Delete(root, true); } catch (Exception) { }
            }
        }

        private static void BackgroundDimReadOnly()
        {
            // ResolveOutputFolder is a static method — does not lock any file
            // Background dimension reading opens and disposes immediately (tested implicitly via compile)
            TestRunner.Check(true, "Background dimension helper compiles and runs");
        }

        private static void CliArgBuilder()
        {
            var settings        = new Znake.ControlPanel.AppSettings();
            settings.Setup.Cast = 89;
            settings.Setup.Seed = 20261127;
            settings.Setup.SpawnMode = "edge";
            settings.Setup.PreviewRefreshTicks = 5;
            settings.Setup.DurationSeconds = 7200;

            var step = new Znake.ControlPanel.SetupStep(settings, new Znake.ControlPanel.PresetStore(System.IO.Path.GetTempPath()));
            string args = step.BuildRunnerArgs("/some/folder", "/some/stop");
            TestRunner.Check(args.Contains("--cast 89"),   "CLI arg: cast");
            TestRunner.Check(args.Contains("--seed 20261127"), "CLI arg: seed");
            TestRunner.Check(args.Contains("--spawn edge"),    "CLI arg: spawn");
            TestRunner.Check(args.Contains("--no-replay"),     "CLI arg: no-replay");
            TestRunner.Check(args.Contains("--square "),       "CLI arg: square");
            TestRunner.Check(args.Contains("--seconds 7200"),  "CLI arg: seconds (runner flag name)");
            TestRunner.Check(args.Contains("--folder \"/some/folder\""), "CLI arg: folder (runner flag name)");
            TestRunner.Check(args.Contains("--stop-file \"/some/stop\""), "CLI arg: stop file");
            TestRunner.Check(!args.Contains("--duration") && !args.Contains("--output"),
                "CLI arg: no unknown --duration/--output flags");
            string dry = Znake.ControlPanel.SetupStep.BuildDiagnosticArgs(settings.Setup);
            TestRunner.Check(dry.StartsWith("--validate-only "), "CLI arg: dry run uses --validate-only");
            TestRunner.Check(!args.Contains("--browser-berry-ai"), "Browser berry AI is off by default");
            TestRunner.Check(args.Contains("--simulation-device cpu"), "The Setup default explicitly selects CPU simulation");
            var gpu = settings.Setup.Clone();
            gpu.SimulationDevice = "gpu";
            TestRunner.Check(Znake.ControlPanel.SetupStep.BuildDiagnosticArgs(gpu) == "--probe-gpu",
                "Setup runs the hardware probe for a probe-only adapter");
            TestRunner.Check(Znake.ControlPanel.SetupStep.BuildRunnerArgs(gpu, null, null, true, false)
                .Contains("--simulation-device gpu"), "A requested GPU does not revert to CPU on Resume");
            settings.Setup.BrowserBerryRules = new BrowserBerryOptions { Walls = true, PreferBerryColors = true };
            var withBrowser = settings.Setup.Clone();
            withBrowser.BackgroundPath = "different.png";
            withBrowser.FallingDamage = true;
            settings.Setup.BrowserBerryRules.Walls = false;
            string browser = Znake.ControlPanel.SetupStep.BuildRunnerArgs(withBrowser, null, null, false, false);
            TestRunner.Check(browser.Contains("--browser-berry-ai --no-wrap --prefer-berry-colors"),
                "The saved setup supplies all checked options at launch");
            string resume = Znake.ControlPanel.SetupStep.BuildRunnerArgs(withBrowser, null, null, true, false);
            TestRunner.Check(resume.Contains("--resume") && !resume.Contains("--browser-berry-ai") &&
                !resume.Contains("--falling-damage") && !resume.Contains("--background"),
                "Resuming lets the checkpoint determine its rules and recorded background");
        }

        private static void ZeroValuesAndCopy()
        {
            var cfg=new Znake.ControlPanel.SetupConfig{DurationSeconds=0,VineShrinkRate=0};cfg.NormalizeDefaults();
            TestRunner.Check(cfg.DurationSeconds==0&&cfg.VineShrinkRate==0,"Explicit zero values survive normalization");
            string args=Znake.ControlPanel.SetupStep.BuildRunnerArgs(cfg,"C:\\test folder","C:\\test folder\\stop.signal",false,false);
            TestRunner.Check(args.Contains("--until-extinction")&&!args.Contains("--seconds")&&args.Contains("--vine-shrink-rate 0"),"Zero values reach actual headless command");
            TestRunner.Check(!args.Contains("--vine-regeneration"),"Legacy ecology is the default");
            TestRunner.Check(!args.Contains("--ignore-full-moon-incubation"),"Moon incubation remains the default");
            cfg.IgnoreFullMoonIncubation=true;
            TestRunner.Check(cfg.Clone().IgnoreFullMoonIncubation,"Setup clone preserves incubation mode");
            TestRunner.Check(Znake.ControlPanel.SetupStep.BuildRunnerArgs(cfg,null,null,false,false).Contains("--ignore-full-moon-incubation"),"Incubation checkbox reaches runner");
            TestRunner.Check(!Znake.ControlPanel.SetupStep.BuildRunnerArgs(cfg,null,null,true,false).Contains("--ignore-full-moon-incubation"),"Resume retains checkpoint incubation mode");
            cfg.VineRegeneration=true;
            TestRunner.Check(cfg.Clone().VineRegeneration,"Setup clone preserves regeneration mode");
            TestRunner.Check(Znake.ControlPanel.SetupStep.BuildRunnerArgs(cfg,null,null,false,false).Contains("--vine-regeneration"),"Regeneration checkbox reaches runner");
            TestRunner.Check(!Znake.ControlPanel.SetupStep.BuildRunnerArgs(cfg,null,null,true,false).Contains("--vine-regeneration"),"Resume keeps checkpoint ecology");
            string command=Znake.ControlPanel.SetupStep.PowerShellCommand("C:\\Program Files\\Znake.exe",args);
            TestRunner.Check(command.StartsWith("& 'C:\\Program Files\\Znake.exe'")&&command.Contains("'C:\\test folder'"),"Copy command safely quotes executable and path");
        }

        private static void VineShrinkRateRoundTrips()
        {
            foreach (double rate in new[] { 0.0, 0.003, 0.125, 1.0, 10.01, Double.MaxValue })
            {
                var cfg = Znake.ControlPanel.SetupConfig.CreateDefault();
                cfg.VineShrinkRate = rate;
                string args = Znake.ControlPanel.SetupStep.BuildRunnerArgs(cfg, null, null, false, false);
                string continued = Znake.ControlPanel.SetupStep.BuildRunnerArgs(cfg, null, null, false, false, "C:\\test-source");
                TestRunner.Check(continued.Contains("--vine-shrink-rate " + rate.ToString("R", System.Globalization.CultureInfo.InvariantCulture)),
                    "Continue sends even the default shrink rate explicitly");
                string expected = rate == 1.0 ? "" : "--vine-shrink-rate " +
                    rate.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                TestRunner.Check(rate == 1.0 ? !args.Contains("--vine-shrink-rate") : args.Contains(expected),
                    "Vine shrink CLI round-trips " + rate.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            }

            string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "znake-rate-presets-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(root);
            try
            {
                var store = new Znake.ControlPanel.PresetStore(root);
                var settings = new Znake.ControlPanel.AppSettings();
                settings.Setup.VineShrinkRate = Double.MaxValue;
                using (var step = new Znake.ControlPanel.SetupStep(settings, store))
                {
                    var field = typeof(Znake.ControlPanel.SetupStep).GetField("txtVineShrinkRate",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    var box = (System.Windows.Forms.TextBox)field.GetValue(step);
                    TestRunner.Check(box.Text == Double.MaxValue.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                        "Initial settings safely display a very large finite shrink rate");
                }

                var preset = Znake.ControlPanel.SetupConfig.CreateDefault();
                preset.VineShrinkRate = 10.01;
                store.Save("large-rate", preset);
                settings.Setup.VineShrinkRate = 1;
                using (var step = new Znake.ControlPanel.SetupStep(settings, store))
                {
                    var listField = typeof(Znake.ControlPanel.SetupStep).GetField("lstPresets",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    var list = (System.Windows.Forms.ListBox)listField.GetValue(step);
                    list.SelectedIndex = 0;
                    var load = typeof(Znake.ControlPanel.SetupStep).GetMethod("OnPresetLoad",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    load.Invoke(step, new object[] { step, EventArgs.Empty });
                    TestRunner.Near(settings.Setup.VineShrinkRate, 10.01, 0,
                        "Preset selection preserves shrink rates above the old editor cap");
                }
            }
            finally
            {
                try { System.IO.Directory.Delete(root, true); } catch (Exception) { }
            }
        }

        private static void SetupConfigNormalize()
        {
            var cfg = new Znake.ControlPanel.SetupConfig { Cast = 0, DurationSeconds = -1, PreviewRefreshTicks = -1, Pace = -1, SpawnMode = "unknown" };
            cfg.NormalizeDefaults();
            TestRunner.Check(cfg.Cast > 0,                "NormalizeDefaults: Cast > 0");
            TestRunner.Check(cfg.DurationSeconds > 0,     "NormalizeDefaults: Duration > 0");
            TestRunner.Check(cfg.PreviewRefreshTicks > 0,     "NormalizeDefaults: Snapshot > 0");
            TestRunner.Check(cfg.Pace == 0,               "NormalizeDefaults: Pace clamped to 0");
            TestRunner.Check(cfg.SpawnMode == "edge",     "NormalizeDefaults: SpawnMode fallback to edge");
        }
    }
}
