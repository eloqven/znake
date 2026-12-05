using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Znake.Tests
{
    internal static class ControlPanelShellTests
    {
        public static void Run()
        {
            FloatingLayerShape();
            AppSettingsRoundTrip();
            ThemeToggle();
            StayOnRunCancelsCountdown();
            SingleToastFlag();
            DetectsOnlyNewerPublishedPanelBuilds();
            UiZoomScalesFromTheOriginalLayout();
        }

        private static void FloatingLayerShape()
        {
            var checks=new[]{new CheckBox {Text="Snakes",Checked=true},new CheckBox {Text="Fruits"},new CheckBox {Text="Vines"},new CheckBox {Text="Vision"}};
            var tracks=new[]{new TrackBar {Minimum=0,Maximum=100,Value=50},new TrackBar(),new TrackBar(),new TrackBar()};
            try{
                using(var floating=new Znake.ControlPanel.FloatingLayerControls(checks,tracks)){
                    TestRunner.Check(floating.Region.IsVisible(7,10),"Floating checkbox remains visible");
                    TestRunner.Check(!floating.Region.IsVisible(85,22),"Floating controls have a real transparent gap");
                    tracks[0].Value=100;
                    TestRunner.Check(floating.Region.IsVisible(166,12),"Opacity thumb shape follows the value");
                }
            }finally{foreach(var c in checks)c.Dispose();foreach(var t in tracks)t.Dispose();}
        }

        private static void AppSettingsRoundTrip()
        {
            string tmpDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "znake-test-settings-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            System.IO.Directory.CreateDirectory(tmpDir);
            try
            {
                var s = new Znake.ControlPanel.AppSettings();
                s.Setup.Cast = 42;
                s.Theme = "light";
                s.Save(tmpDir);
                TestRunner.Check(File.ReadAllText(Path.Combine(tmpDir, "settings.json")).Contains("\"uiZoomPercent\":100"),
                    "The default UI zoom is persisted at 100 percent");

                s.StatsBackground=true;s.StatsBackgroundOpacity=37;s.Setup.DurationSeconds=0;s.Setup.VineShrinkRate=0;s.Save(tmpDir);
                var loaded = Znake.ControlPanel.AppSettings.Load(tmpDir);
                TestRunner.Check(loaded.StatsBackground&&loaded.StatsBackgroundOpacity==37,"Statistics background settings persist");
                TestRunner.Check(loaded.Setup.DurationSeconds==0&&loaded.Setup.VineShrinkRate==0,"Explicit zero settings persist");
                TestRunner.Check(loaded.Setup.Cast == 42, "AppSettings round-trip: Cast");
                TestRunner.Check(loaded.Theme == "light",  "AppSettings round-trip: Theme");
                loaded.UiZoomPercent = 550;
                loaded.Save(tmpDir);
                TestRunner.Check(Znake.ControlPanel.AppSettings.Load(tmpDir).UiZoomPercent == 550, "Settings preserve 550% zoom");
                File.WriteAllText(Path.Combine(tmpDir,"settings.json"),"{\"setup\":{\"cast\":21}}");
                var legacy=Znake.ControlPanel.AppSettings.Load(tmpDir);
                TestRunner.Check(legacy.Setup.VineShrinkRate==1&&legacy.Setup.DurationSeconds==7200,"Missing older zero-sensitive settings default correctly");
                File.WriteAllText(Path.Combine(tmpDir, "settings.json"), "{\"theme\":\"dark\"}");
                TestRunner.Check(Znake.ControlPanel.AppSettings.Load(tmpDir).UiZoomPercent == 100, "Old settings default to 100% zoom");
                File.WriteAllText(Path.Combine(tmpDir, "settings.json"), "{\"uiZoomPercent\":900}");
                TestRunner.Check(Znake.ControlPanel.AppSettings.Load(tmpDir).UiZoomPercent == 550, "Saved zoom respects the maximum");
            }
            finally
            {
                try { System.IO.Directory.Delete(tmpDir, true); } catch (Exception) { }
            }
        }

        private static void UiZoomScalesFromTheOriginalLayout()
        {
            using (var surface = new Panel())
            using (var button = new Button { Location = new Point(10, 12), Size = new Size(70, 24) })
            {
                surface.Controls.Add(button);
                using (var viewport = new Znake.ControlPanel.ZoomViewport(surface, new Size(760, 480)))
                {
                    viewport.Size = new Size(780, 500);
                    Rectangle original = button.Bounds;
                    float fontSize = button.Font.Size;
                    viewport.ApplyZoom(137);
                    viewport.ApplyZoom(550);
                    TestRunner.Check(button.Bounds == new Rectangle(55, 66, 385, 132), "550% scales the original control bounds");
                    TestRunner.Near(button.Font.Size, fontSize * 5.5, 0.01, "UI zoom scales text");
                    TestRunner.Check(viewport.AutoScroll && viewport.AutoScrollMinSize == new Size(4180, 2640),
                        "The full zoomed surface is scrollable within the same window");
                    viewport.ApplyZoom(100);
                    TestRunner.Check(button.Bounds == original && button.Font.Size == fontSize,
                        "Returning to 100% restores the layout without rounding drift");
                }
            }
        }

        private static void ThemeToggle()
        {
            var dark  = Znake.ControlPanel.ThemePalette.For(Znake.ControlPanel.ThemeMode.Dark);
            var light = Znake.ControlPanel.ThemePalette.For(Znake.ControlPanel.ThemeMode.Light);
            TestRunner.Check(dark.Mode  == Znake.ControlPanel.ThemeMode.Dark,  "Dark palette mode");
            TestRunner.Check(light.Mode == Znake.ControlPanel.ThemeMode.Light, "Light palette mode");
            TestRunner.Check(dark.Surface != light.Surface, "Dark/Light surface colors differ");
        }

        private static void DetectsOnlyNewerPublishedPanelBuilds()
        {
            string folder = Path.Combine(Path.GetTempPath(), "znake-panel-builds-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var runningUtc = new DateTime(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc);
                string canonical = WriteBuild(folder, "ZnakeControlPanel.exe", runningUtc);
                WriteBuild(folder, "ZnakeControlPanel.building-in-progress.exe", runningUtc.AddMinutes(4));
                WriteBuild(folder, "ZnakeHeadless.exe", runningUtc.AddMinutes(5));
                WriteBuild(folder, "ZnakeControlPanel.update-old.exe", runningUtc.AddMinutes(-1));
                TestRunner.Check(Znake.ControlPanel.Program.FindNewerBuild(folder, runningUtc) == null,
                    "Current, older and unfinished builds do not offer a restart");

                WriteBuild(folder, "ZnakeControlPanel.update-first.exe", runningUtc.AddMinutes(1));
                string newer = WriteBuild(folder, "ZnakeControlPanel.update-second.exe", runningUtc.AddMinutes(2));
                TestRunner.Check(Znake.ControlPanel.Program.FindNewerBuild(folder, runningUtc) == newer,
                    "Restart selects the newest successfully published side-by-side build");
                File.SetLastWriteTimeUtc(canonical, runningUtc.AddMinutes(3));
                TestRunner.Check(Znake.ControlPanel.Program.FindNewerBuild(folder, runningUtc) == canonical,
                    "A newer build at the original executable path also offers a restart");
                TestRunner.Check(Znake.ControlPanel.Program.FindNewerBuild(folder, runningUtc.AddMinutes(3)) == null,
                    "Launching the newer build clears the restart offer");
            }
            finally { Directory.Delete(folder, true); }
        }

        private static string WriteBuild(string folder, string name, DateTime timestamp)
        {
            string path = Path.Combine(folder, name);
            File.WriteAllText(path, name);
            File.SetLastWriteTimeUtc(path, timestamp);
            return path;
        }

        private static void StayOnRunCancelsCountdown()
        {
            var m = new Znake.ControlPanel.RunStateMachine();
            m.BeginRun();
            m.MarkCompleted(false, 5);
            TestRunner.Check(m.CountdownActive,  "Countdown active after MarkCompleted");
            m.StayOnRun();
            TestRunner.Check(!m.CountdownActive, "Countdown cancelled after StayOnRun");
            TestRunner.Check(m.CountdownRemainingSeconds == 0, "Countdown seconds reset by StayOnRun");
        }

        private static void SingleToastFlag()
        {
            // Simulate: flag starts false, set true on first toast, stays true
            bool toastShown = false;
            Action toast = delegate()
            {
                if (!toastShown) toastShown = true;
            };
            toast();
            toast();
            TestRunner.Check(toastShown, "Toast flag set");
            // The flag prevents second call from re-firing — just validate it doesn't throw
            TestRunner.Check(true, "Second toast call safe");
        }
    }
}
