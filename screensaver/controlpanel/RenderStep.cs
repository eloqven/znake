using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Znake.ControlPanel
{
    /// <summary>
    /// Step 3 — render: launches ShowReplay, writes render.json, updates history.
    /// </summary>
    internal sealed class RenderStep : UserControl
    {
        private AppSettings settings;
        private readonly HistoryStore history;
        private bool browserBerryExport;
        private string sourceFolder;
        private bool loadingHistory;
        private ThemePalette currentPalette;
        private readonly ListView runList=new ListView { View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,Dock=DockStyle.Fill };
        private readonly Label lblSource=new Label { AutoSize=true,Tag="param:paths" };

        // controls
        private readonly ComboBox cmbFps     = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 90 };
        private readonly ComboBox cmbRatio   = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 90 };
        private readonly Label lblRate = new Label { AutoSize = true };
        private readonly CheckBox chkVision  = new CheckBox { Text = "Vision overlay", Checked = true };
        private readonly CheckBox statsBackground = new CheckBox { Text = "Statistics background", AutoSize = true };
        private readonly TrackBar statsOpacity = new TrackBar { Minimum=0, Maximum=100, TickStyle=TickStyle.None, AutoSize=false, Height=24, Width=150 };
        private readonly Label statsOpacityLabel = new Label { AutoSize=true };
        private readonly ComboBox cmbEncoder = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };
        private readonly TextBox  txtMp4     = new TextBox  { ReadOnly = false };
        private readonly Button   btnBrowseMp4 = new Button { Text = "...", Width = 28 };
        private readonly Button   btnRender  = new Button { Text = "▶ Render", Tag = "accent" };
        private readonly Button   btnPlay    = new Button { Text = "▶ Play" };
        private readonly Label    lblStatus  = new Label  { AutoSize = true };
        private readonly ProgressBar renderProgressBar = new ProgressBar { Minimum=0, Maximum=1000, Height=18 };
        private readonly Label renderProgressText = new Label { AutoSize=true, Text="0.0%" };
        private readonly Timer renderProgressTimer = new Timer { Interval=250 };
        private readonly object progressLock = new object();
        private RenderProgress latestProgress;
        private string latestError;
        private readonly Stopwatch exportClock = new Stopwatch();

        public event EventHandler RenderComplete;
        internal event EventHandler HistorySourceChosen;
        internal Control HistoryView { get; private set; }
        private readonly Label historyStatus = new Label { AutoSize = true };
        internal bool IsRendering { get; private set; }

        public RenderStep(AppSettings settings, HistoryStore history)
        {
            this.settings = settings;
            this.history  = history;
            Build();
        }

        public void ApplySettings(AppSettings s) { settings = s; SyncRenderSettings(); }

        public void ApplyTheme(ThemePalette palette) { currentPalette=palette; ThemePalette.Apply(this, palette); ThemePalette.Apply(HistoryView, palette); ColorHistory(); }

        private void ColorHistory()
        {
            if(currentPalette==null)return;
            foreach(ListViewItem item in runList.Items) { item.ForeColor=currentPalette.Ink; item.BackColor=currentPalette.Raised; item.UseItemStyleForSubItems=false; foreach(ListViewItem.ListViewSubItem sub in item.SubItems){sub.BackColor=currentPalette.Raised;sub.ForeColor=currentPalette.Ink;} item.SubItems[1].ForeColor=PanelLayout.ParameterColor(currentPalette,"paths"); }
        }
        internal void RefreshHistory()
        {
            loadingHistory=true; runList.BeginUpdate();
            try {
                runList.Items.Clear();
                foreach(var entry in history.List()) {
                    var item=new ListViewItem((entry.Starred?"* ":"")+(entry.StartedUtc??"")+" | "+entry.Status+" | "+entry.Population+"/"+entry.Cast);
                    item.SubItems.Add(entry.Folder); item.Tag=entry; runList.Items.Add(item);
                    if(String.Equals(entry.Folder,sourceFolder,StringComparison.OrdinalIgnoreCase))item.Selected=true;
                }
                ColorHistory();
            } finally { runList.EndUpdate(); loadingHistory=false; }
        }
        private void OpenHistoryPath(string folder)
        {
            try { if(!Directory.Exists(folder)){historyStatus.Text="Run folder no longer exists: "+folder;return;} Process.Start(new ProcessStartInfo(folder){UseShellExecute=true}); }
            catch(Exception ex){historyStatus.Text="Cannot open folder: "+ex.Message;}
        }

        public void SetSourceFolder(string folder)
        {
            if(IsRendering)return;
            sourceFolder = folder;
            lblSource.Text = folder ?? "Select a run";
            if (!String.IsNullOrEmpty(folder))
                txtMp4.Text = Path.Combine(folder, "output.mp4");
            browserBerryExport = false;
            if (!String.IsNullOrEmpty(folder))
            {
                var log = new LogTail(Path.Combine(folder, "show.log.jsonl"));
                var start = log.ReadStart();
                browserBerryExport = start != null && start.BrowserBerryRules != null;
            }
            chkVision.Checked = browserBerryExport ? settings.BurnBabyVisionOverlay : settings.BurnVisionOverlay;
            btnRender.Enabled = !IsRendering && !String.IsNullOrEmpty(folder) && Directory.Exists(folder);
            btnPlay.Enabled = File.Exists(txtMp4.Text);
            if(!loadingHistory){foreach(ListViewItem item in runList.Items){var entry=(HistoryEntry)item.Tag; if(String.Equals(entry.Folder,folder,StringComparison.OrdinalIgnoreCase)&&!item.Selected){loadingHistory=true; try{item.Selected=true;}finally{loadingHistory=false;}}}}
        }

        // ── Launch render ────────────────────────────────────────────────────

        private void StartRender()
        {
            if (IsRendering) return;
            if (String.IsNullOrEmpty(sourceFolder) || !Directory.Exists(sourceFolder))
            {
                lblStatus.Text = "No source folder set.";
                return;
            }

            string logPath = Path.Combine(sourceFolder, "show.log.jsonl");
            if (!File.Exists(logPath))
            {
                lblStatus.Text = "show.log.jsonl not found.";
                return;
            }

            string mp4 = txtMp4.Text.Trim();
            if (String.IsNullOrEmpty(mp4))
                mp4 = Path.Combine(sourceFolder, "output.mp4");

            double fps; FrameRatio ratio;
            if (!TryReadTimeline(out fps,out ratio)) { lblStatus.Text = "Enter a positive finite FPS and ticks/frame (e.g. 1/60)."; return; }
            string ticksPerFrame = ratio.ToString();
            try
            {
                var start = new LogTail(logPath).ReadStart();
                var progress = JsonFiles.Read<Znake.Headless.ProgressRecord>(Path.Combine(sourceFolder,"progress.json"),false);
                long frames = start != null && progress != null ? ratio.FrameCount(Math.Max(0,progress.Tick-start.InitialTick)) : 0;
                if (frames > 100000 || fps > 120 || ratio.Value < 0.1)
                    if (MessageBox.Show("This export may require substantial time and disk space (estimated frames: " + frames + "). Continue?", "Large export", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            }
            catch (Exception ex) { lblStatus.Text = ex.Message; return; }
            bool vision  = chkVision.Checked;
            string enc   = cmbEncoder.SelectedItem != null ? cmbEncoder.SelectedItem.ToString() : "auto";

            string replay = settings.ResolveReplayExe();
            int opacity = statsBackground.Checked ? statsOpacity.Value : 0;
            string args = BuildReplayArgs(logPath, mp4, fps, ticksPerFrame, enc, vision, opacity);

            var psi = new ProcessStartInfo(replay, args)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError  = true,
                CreateNoWindow = true
            };

            lock(progressLock) { latestProgress=null;latestError=null; }
            renderProgressBar.Value=0;
            renderProgressBar.Style=ProgressBarStyle.Marquee;
            renderProgressText.Text="Validating recording…";
            lblStatus.Text = "Rendering…";
            exportClock.Restart();
            renderProgressTimer.Start();
            IsRendering = true;
            runList.Enabled=false;
            btnRender.Enabled = false;
            btnPlay.Enabled   = false;

            var proc = new Process { StartInfo = psi };
            proc.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                RenderProgress parsed;
                if(RenderProgress.TryParse(e.Data,out parsed))
                    lock(progressLock) latestProgress=parsed;
            };
            proc.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if(!String.IsNullOrWhiteSpace(e.Data))
                    lock(progressLock) latestError=e.Data.Length>300?e.Data.Substring(0,300):e.Data;
            };

            try
            {
                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    int code=1;
                    try { proc.WaitForExit(); code=proc.ExitCode; }
                    catch(Exception ex) { lock(progressLock) latestError=ex.Message; }
                    finally { proc.Dispose(); }
                    try
                    {
                        if(!IsDisposed && IsHandleCreated)
                            BeginInvoke(new Action(delegate()
                            {
                                RefreshRenderProgress();
                                OnRenderExited(code,mp4,fps,ticksPerFrame,vision,enc,opacity);
                            }));
                    }
                    catch(InvalidOperationException) { }
                });
            }
            catch (Exception ex)
            {
                proc.Dispose();
                renderProgressTimer.Stop();
                exportClock.Stop();
                renderProgressBar.Style=ProgressBarStyle.Blocks;
                renderProgressText.Text="Render could not start";
                IsRendering = false;
                runList.Enabled=true;
                btnRender.Enabled = true;
                lblStatus.Text = "Error: " + ex.Message;
            }
        }

        private void RefreshRenderProgress()
        {
            RenderProgress progress;
            lock(progressLock) progress=latestProgress;
            if(progress==null) return;
            renderProgressBar.Style=progress.Total==0?ProgressBarStyle.Marquee:ProgressBarStyle.Blocks;
            renderProgressBar.Value=Math.Max(0,Math.Min(1000,(int)Math.Floor(progress.Percent*10)));
            if(progress.Phase=="validate"){renderProgressText.Text="Validating recording…";return;}
            if(progress.Phase=="select"){renderProgressText.Text="Selecting encoder…";return;}
            if(progress.Phase=="retry"){renderProgressText.Text="Hardware encoder failed; retrying CPU…";return;}
            if(progress.Phase=="finalize"){renderProgressText.Text="Finalizing MP4… (all frames submitted)";return;}
            if(progress.Phase=="complete"){renderProgressText.Text="100.0%";return;}
            string eta=progress.RemainingSeconds.HasValue?
                " | ETA "+FormatRenderDuration(progress.RemainingSeconds.Value):"";
            renderProgressText.Text=String.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0:F1}% | {1:N0} / {2:N0} frames | {3:F1} fps | {4} | elapsed {5}{6}",
                progress.Percent,progress.Done,progress.Total,progress.FramesPerSecond,progress.Codec,
                FormatRenderDuration(exportClock.Elapsed.TotalSeconds),eta);
        }

        private static string FormatRenderDuration(double seconds)
        {
            if(Double.IsNaN(seconds)||Double.IsInfinity(seconds)||seconds>TimeSpan.MaxValue.TotalSeconds-1) return "unknown";
            var span=TimeSpan.FromSeconds(Math.Max(0,seconds));
            return (span.Days>0?span.Days+"d ":"")+span.ToString(@"hh\:mm\:ss");
        }

        private void OnRenderExited(int exitCode, string mp4, double fps, string ticksPerFrame, bool vision, string enc, int opacity)
        {
            renderProgressTimer.Stop();
            exportClock.Stop();
            renderProgressBar.Style=ProgressBarStyle.Blocks;
            IsRendering = false;
            runList.Enabled=true;
            btnRender.Enabled = true;
            if (exitCode == 0 && File.Exists(mp4))
            {
                renderProgressBar.Value=1000;
                renderProgressText.Text="100.0% | "+FormatRenderDuration(exportClock.Elapsed.TotalSeconds);
                lblStatus.Text = "Render complete: " + mp4;
                btnPlay.Enabled = true;

                // write render.json and update history
                var sidecar = new RenderSidecar
                {
                    Fps           = fps,
                    TicksPerFrame = ticksPerFrame,
                    VisionOverlay = vision,
                    StatsBackgroundOpacity = opacity,
                    Encoder       = latestProgress!=null && latestProgress.Phase=="complete" ? latestProgress.Codec : enc,
                    Mp4File       = mp4,
                    RenderedUtc   = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture)
                };
                if (!String.IsNullOrEmpty(sourceFolder))
                    history.RecordRender(sourceFolder, sidecar);

                // persist to AppSettings
                settings.RenderFps     = fps;
                settings.TicksPerFrame = ticksPerFrame;
                settings.RenderTimelineVersion = 2;
                if (browserBerryExport) settings.BurnBabyVisionOverlay = vision;
                else settings.BurnVisionOverlay = vision;
                settings.EncoderMode   = enc;

                if(HistoryView.Visible) RefreshHistory();
                if (RenderComplete != null) RenderComplete(this, EventArgs.Empty);
            }
            else
            {
                renderProgressText.Text="Render failed";
                string error;
                lock(progressLock) error=latestError;
                lblStatus.Text = "Render failed (exit " + exitCode + "). " + (error??"See recording and encoder settings.");
            }
        }

        private void PlayMp4()
        {
            string mp4 = txtMp4.Text.Trim();
            if (String.IsNullOrEmpty(mp4) || !File.Exists(mp4))
            {
                lblStatus.Text = "MP4 file not found.";
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(mp4) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                lblStatus.Text = "Cannot open: " + ex.Message;
            }
        }

        public void Render()
        {
            btnRender.PerformClick();
        }

        public void Play()
        {
            PlayMp4();
        }

        internal static string BuildReplayArgs(string logPath, string mp4, double fps, string ticksPerFrame,
            string encoder, bool vision, int statsOpacity = 0)
        {
            string args = "--log \"" + logPath + "\""
                + " --out \"" + mp4 + "\""
                + " --fps " + fps.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                + " --ticks-per-frame " + FrameRatio.Parse(ticksPerFrame)
                + " --encoder " + encoder;
            if (vision) args += " --vision";
            if(statsOpacity>0)args += " --stats-background-opacity " + statsOpacity.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return args;
        }

        // ── Helpers ──────────────────────────────────────────────────────────

        private bool TryReadTimeline(out double fps, out FrameRatio ratio)
        {
            ratio = null;
            if (!Double.TryParse(cmbFps.Text,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out fps) || !FrameRatio.PositiveFinite(fps)) return false;
            try { ratio = FrameRatio.Parse(cmbRatio.Text); return true; } catch (Exception) { return false; }
        }

        private void UpdateRate()
        {
            double fps; FrameRatio ratio;
            lblRate.Text = TryReadTimeline(out fps,out ratio) ? (fps * ratio.Value).ToString("G8",System.Globalization.CultureInfo.InvariantCulture) + " ticks/s" : "Invalid timeline";
        }

        // ── Build UI ─────────────────────────────────────────────────────────

        private void SyncRenderSettings()
        {
            cmbFps.Text = settings.RenderFps.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            cmbRatio.Text = settings.TicksPerFrame ?? "1";
            UpdateRate();
            SelectItem(cmbEncoder, settings.EncoderMode, "auto");
            int opacity=Math.Max(0,Math.Min(100,settings.StatsBackgroundOpacity));bool bg=settings.StatsBackground;
            statsOpacity.Value=opacity;statsBackground.Checked=bg;statsOpacity.Enabled=bg;statsOpacityLabel.Text=opacity+"%";
            chkVision.Checked = browserBerryExport ? settings.BurnBabyVisionOverlay : settings.BurnVisionOverlay;
        }

        private static void SelectItem(ComboBox combo, string value, string fallback)
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (String.Equals(combo.Items[i].ToString(), value, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (String.Equals(combo.Items[i].ToString(), fallback, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
        }

        private void Build()
        {
            cmbFps.Items.AddRange(new object[] { "12.5", "24", "30", "60" });
            cmbRatio.Items.AddRange(new object[] { "1/60", "0.5", "1", "2", "3", "5", "8", "13", "21" });
            cmbFps.TextChanged += delegate { UpdateRate(); };
            cmbRatio.TextChanged += delegate { UpdateRate(); };
            cmbEncoder.Items.AddRange(new object[] { "auto", "cpu", "nvenc", "amf", "qsv" });
            SyncRenderSettings();

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 2,
                AutoSize = true,
                Padding = new Padding(4)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            int row = 0;
            PanelLayout.Pair(layout,row++,0,"Source:","paths",lblSource,true);
            PanelLayout.Pair(layout,row++,0,"Output FPS:","timing",cmbFps,false);
            PanelLayout.Pair(layout,row++,0,"Ticks per frame:","timing",cmbRatio,false);
            PanelLayout.Pair(layout,row++,0,"Effective rate:","timing",lblRate,false);
            PanelLayout.Pair(layout,row++,0,"Overlay:","gameplay",chkVision,false);
            PanelLayout.Pair(layout,row++,0,"Statistics:","gameplay",statsBackground,false);
            PanelLayout.Pair(layout,row++,0,"Background opacity:","gameplay",BuildInlineRow(statsOpacity,statsOpacityLabel),false);
            statsBackground.CheckedChanged+=delegate { settings.StatsBackground=statsBackground.Checked;statsOpacity.Enabled=statsBackground.Checked; };
            statsOpacity.ValueChanged+=delegate { settings.StatsBackgroundOpacity=statsOpacity.Value;statsOpacityLabel.Text=statsOpacity.Value+"%"; };
            PanelLayout.Pair(layout,row++,0,"Encoder:","system",cmbEncoder,false);
            PanelLayout.Pair(layout,row++,0,"MP4 path:","paths",PanelLayout.PathRow(txtMp4,btnBrowseMp4),true);
            layout.SizeChanged+=delegate {lblSource.MaximumSize=new Size(Math.Max(70,layout.Width-120),0);lblStatus.MaximumSize=lblSource.MaximumSize;};

            var btnRow = new FlowLayoutPanel { AutoSize = true };
            btnRow.Controls.Add(btnRender);
            btnRow.Controls.Add(btnPlay);
            layout.Controls.Add(new Label(), 0, row);
            layout.Controls.Add(btnRow, 1, row);
            row++;

            layout.Controls.Add(new Label(), 0, row);
            layout.Controls.Add(lblStatus, 1, row);
            row++;
            PanelLayout.Pair(layout,row++,0,"Progress:","timing",renderProgressBar,true);
            PanelLayout.Pair(layout,row++,0,"Rendering:","timing",renderProgressText,true);
            layout.SizeChanged+=delegate {renderProgressText.MaximumSize=new Size(Math.Max(70,layout.Width-120),0);};
            renderProgressTimer.Tick+=delegate {RefreshRenderProgress();};
            Disposed+=delegate {renderProgressTimer.Dispose();};

            var left=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1, RowCount=3 };
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var actions=new FlowLayoutPanel { AutoSize=true, Dock=DockStyle.Fill };
            var refresh=new Button { Text="Refresh history", AutoSize=true };
            refresh.Click+=delegate { RefreshHistory(); };
            var use=new Button { Text="Use selected run in Render", AutoSize=true };
            Action choose=delegate {
                if(IsRendering || runList.SelectedItems.Count==0)return;
                var entry=(HistoryEntry)runList.SelectedItems[0].Tag;
                SetSourceFolder(entry.Folder);
                if(!String.IsNullOrEmpty(entry.Mp4Path))txtMp4.Text=entry.Mp4Path;
                btnPlay.Enabled=File.Exists(txtMp4.Text);
                if(HistorySourceChosen!=null)HistorySourceChosen(this,EventArgs.Empty);
            };
            use.Click+=delegate { choose(); };
            actions.Controls.Add(refresh);actions.Controls.Add(use);
            left.Controls.Add(actions,0,0);left.Controls.Add(runList,0,1);left.Controls.Add(historyStatus,0,2);
            runList.Columns.Add("Recent runs",320);runList.Columns.Add("Folder (click to open)",600);
            runList.MouseUp+=delegate(object sender,MouseEventArgs e){if(e.Button!=MouseButtons.Left)return;var hit=runList.HitTest(e.Location);if(hit.Item!=null&&hit.SubItem==hit.Item.SubItems[1])OpenHistoryPath(((HistoryEntry)hit.Item.Tag).Folder);};
            HistoryView=left;
            var right=new Panel { Dock=DockStyle.Fill, AutoScroll=true };
            right.Controls.Add(layout);Controls.Add(right);
            var browseSource=new Button { Text="Select run folder", AutoSize=true };
            browseSource.Click+=delegate {
                using(var dlg=new FolderBrowserDialog { Description="Select a recorded run folder" })
                    if(dlg.ShowDialog()==DialogResult.OK)SetSourceFolder(dlg.SelectedPath);
            };
            btnRow.Controls.Add(browseSource);
            btnRender.Enabled = false;
            btnPlay.Enabled   = false;

            btnBrowseMp4.Click += delegate(object s, EventArgs e)
            {
                using (var dlg = new SaveFileDialog { Title = "Save MP4", Filter = "MP4|*.mp4" })
                    if (dlg.ShowDialog() == DialogResult.OK)
                        txtMp4.Text = dlg.FileName;
            };
            btnRender.Click += delegate(object s, EventArgs e) { StartRender(); };
            btnPlay.Click   += delegate(object s, EventArgs e) { PlayMp4(); };
        }

        private static void AddRow(TableLayoutPanel layout, int row, string labelText, Control control)
        {
            while (layout.RowStyles.Count <= row) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label { Text = labelText, AutoSize = true, Anchor = AnchorStyles.Right }, 0, row);
            control.Dock = DockStyle.Fill;
            layout.Controls.Add(control, 1, row);
        }

        private static Panel BuildInlineRow(params Control[] controls)
        {
            var p = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            foreach (var c in controls) p.Controls.Add(c);
            return p;
        }
    }
}
