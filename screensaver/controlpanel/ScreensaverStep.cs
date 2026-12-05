using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace Znake.ControlPanel
{
    internal sealed class ScreensaverStep : UserControl
    {
        private readonly string profile;
        private readonly string executable;
        private readonly Label status = new Label { AutoSize=true };
        private readonly TextBox speed = new TextBox { Width=90 };
        private readonly TextBox shrink = new TextBox { Width=90 };
        private readonly CheckBox regeneration = new CheckBox { Text="Vine regeneration (experimental)", AutoSize=true };
        private readonly Button launch = ButtonFor("Launch Windows screensaver");
        private readonly Button interactive = ButtonFor("Start interactive");
        private readonly Button pause = ButtonFor("Pause");
        private readonly Button step = ButtonFor("Step tick");
        private readonly Button stop = ButtonFor("Stop");
        private readonly Button save = ButtonFor("Save world");
        private readonly Button apply = ButtonFor("Apply settings");
        private readonly Button configure = ButtonFor("Graphics, rules and birth genes");
        private readonly Timer refresh = new Timer { Interval=750 };
        private StateStore store;
        private ScreenOverlay overlay;
        private Process normal;
        private string feedback;
        private bool loaded;
        private bool disposingProfile;
        private static Button ButtonFor(string text) { return new Button{Text=text,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,MinimumSize=new Size(0,28)}; }
        private static FlowLayoutPanel Row(params Control[] controls)
        {
            var row=new FlowLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Dock=DockStyle.Top,WrapContents=true};
            row.Controls.AddRange(controls); return row;
        }
        private static Label Caption(string text){return new Label{Text=text,AutoSize=true,Margin=new Padding(3,7,3,3)};}
        public ScreensaverStep() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Znake"),
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Znake.scr")) {}
        internal ScreensaverStep(string profile,string executable)
        {
            this.profile=profile;this.executable=executable;
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new Padding(12)};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            Controls.Add(layout);
            var header=Caption("Screensaver | Desktop ecosystem");header.Font=new Font(SystemFonts.MessageBoxFont,FontStyle.Bold);
            layout.Controls.Add(header,0,0);
            layout.Controls.Add(Caption("Windows mode dismisses on input. Interactive mode remains on the desktop while you use the computer."),0,1);
            layout.Controls.Add(Row(launch,interactive,pause,step,stop,save),0,2);
            layout.Controls.Add(status,0,3);
            layout.Controls.Add(Row(Caption("Simulation speed (0 = paused):"),speed,Caption("Vine shrink rate:"),shrink,regeneration,apply),0,4);
            layout.Controls.Add(Row(configure),0,5);
            layout.Controls.Add(Caption("Settings and world are separate from the widget and recorded simulations. Birth overrides affect new worlds, not existing snake genes."),0,6);
            layout.Controls.Add(Caption("Profile: "+profile),0,7);
            launch.Click+=delegate{Guard(StartNormal);};
            interactive.Click+=delegate{Guard(StartInteractive);};
            pause.Click+=delegate{if(overlay!=null){overlay.SetDebugPause(!overlay.DebugPaused);RefreshStatus();}};
            step.Click+=delegate{if(overlay!=null)overlay.StepDebug();};
            stop.Click+=delegate{Guard(Stop);};
            save.Click+=delegate{Guard(delegate{if(overlay!=null)feedback=overlay.SaveNow()?"World saved.":"World save failed.";});};
            apply.Click+=delegate{Guard(Apply);};
            configure.Click+=delegate{Guard(Configure);};
            refresh.Tick+=delegate{RefreshStatus();};
            RefreshStatus();
        }
        internal void ActivateTab()
        {
            if(!loaded)Guard(LoadFields);
            refresh.Start();RefreshStatus();
        }
        internal void DeactivateTab(){refresh.Stop();}
        private void Guard(Action action)
        {
            try{feedback=null;action();}
            catch(Exception error){feedback=error.Message;}
            RefreshStatus();
        }
        private void LoadFields()
        {
            var s=SaverSettings.Load(profile);
            speed.Text=(s.TimeScale??1).ToString("R",CultureInfo.InvariantCulture);
            shrink.Text=(s.VineShrinkRate??1).ToString("R",CultureInfo.InvariantCulture);
            regeneration.Checked=s.VineRegeneration;loaded=true;
        }
        private static double Number(string value,string name)
        {
            double n;
            if(!(Double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out n)||
                Double.TryParse(value,NumberStyles.Float,CultureInfo.CurrentCulture,out n))||!Numbers.Nonnegative(n))
                throw new InvalidDataException(name+" must be finite and nonnegative.");
            return n;
        }
        private void WithSettingsLock(Action action)
        {
            if(overlay!=null){action();return;}
            using(var exclusive=StateStore.Open(profile))
            {
                if(exclusive==null)throw new IOException("Screensaver profile is in use. Close the other screensaver first.");
                action();
            }
        }
        private void Apply()
        {
            if(!loaded)throw new InvalidDataException("Settings were not loaded; correct the profile error first.");
            double time=Number(speed.Text,"Speed"), rate=Number(shrink.Text,"Vine shrink rate");
            WithSettingsLock(delegate{
                var s=SaverSettings.Load(profile);
                s.TimeScale=time;s.VineShrinkRate=rate;s.VineRegeneration=regeneration.Checked;
                s.Save(profile);
                if(overlay!=null)overlay.ApplySettings(s);
            });
            feedback="Settings saved.";
        }
        private void Configure()
        {
            WithSettingsLock(delegate{
                using(var dialog=new SettingsDialog(profile))
                {
                    if(dialog.ShowDialog(FindForm())==DialogResult.OK)
                    {
                        if(overlay!=null)overlay.ApplySettings(SaverSettings.Load(profile));
                        LoadFields();feedback="Settings saved.";
                    }
                }
            });
        }
        private void StartNormal()
        {
            if(overlay!=null||NormalRunning)throw new InvalidOperationException("Stop the current screensaver first.");
            if(!File.Exists(executable))throw new FileNotFoundException("Build the current Znake.scr first.",executable);
            using(var probe=StateStore.Open(profile)){if(probe==null)throw new IOException("Screensaver profile is already in use.");}
            normal=Process.Start(new ProcessStartInfo(executable,"/s"){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(executable)});
            if(normal==null)throw new InvalidOperationException("Screensaver could not start.");
            feedback="Windows screensaver launched; input dismisses it.";
        }
        private void StartInteractive()
        {
            if(overlay!=null||NormalRunning)throw new InvalidOperationException("Stop the current screensaver first.");
            var s=SaverSettings.Load(profile);
            store=StateStore.Open(profile);
            if(store==null)throw new IOException("Screensaver profile is already in use.");
            try{
                var world=store.LoadOverlay(DateTime.UtcNow);
                overlay=new ScreenOverlay(store,s,world,interactiveDesktop:true);
                overlay.FinalSaveFailed += message =>
                {
                    feedback = "World save failed. Interactive mode is paused. Retry Save world or Stop. " + message;
                    RefreshStatus();
                };
                overlay.Disposed += delegate
                {
                    overlay = null;
                    ReleaseStore();
                    if (!disposingProfile) RefreshStatus();
                };
                overlay.Show();
                feedback=overlay==null?"Desktop overlay could not start.":"Interactive overlay running.";
            }catch{if(overlay!=null){overlay.Dispose();overlay=null;}ReleaseStore();throw;}
        }
        private void ReleaseStore(){if(store!=null){store.Dispose();store=null;}}
        private bool NormalRunning
        {
            get{
                if(normal==null)return false;
                if(!normal.HasExited)return true;
                if (normal.ExitCode != 0) feedback = "The Windows screensaver exited with an error. Its final save could not be confirmed.";
                normal.Dispose();normal=null;return false;
            }
        }
        private void Stop()
        {
            if (overlay != null)
            {
                if (TryCloseInteractive()) feedback = "Interactive world stopped and saved.";
            }
            else if(NormalRunning){if(!normal.CloseMainWindow())throw new IOException("Use mouse or keyboard to dismiss the Windows screensaver.");feedback="Close requested.";}
        }
        internal bool TryCloseInteractive(CloseReason reason = CloseReason.UserClosing)
        {
            if (overlay != null) overlay.CloseFor(reason);
            return overlay == null;
        }
        private void RefreshStatus()
        {
            bool ownNormal=NormalRunning, active=overlay!=null;
            launch.Enabled=interactive.Enabled=!active&&!ownNormal;
            stop.Enabled=active||ownNormal;
            pause.Enabled=save.Enabled=active;
            step.Enabled=active&&overlay.SimulationPaused;
            pause.Text=active&&overlay.DebugPaused?"Resume":"Pause";
            apply.Enabled=loaded&&!ownNormal;configure.Enabled=!ownNormal;
            status.Text=(active?"Interactive | tick "+overlay.Tick+(overlay.SimulationPaused?" | paused":" | running"):
                ownNormal?"Windows screensaver process running":"Stopped / other instances may hold the profile")+
                (String.IsNullOrEmpty(feedback)?"":" | "+feedback);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                disposingProfile = true;
                refresh.Dispose();
                if (overlay != null) overlay.Dispose();
                ReleaseStore();
                if (normal != null) { normal.Dispose(); normal = null; }
            }
            base.Dispose(disposing);
        }
    }
}