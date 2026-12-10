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
        private readonly Button   btnCancel  = new Button { Text = "Cancel render", Enabled = false };
        private readonly Label    lblStatus  = new Label  { AutoSize = true };
        private readonly ProgressBar renderProgressBar = new ProgressBar { Minimum=0, Maximum=1000, Height=18 };
        private readonly Label renderProgressText = new Label { AutoSize=true, Text="0.0%" };
        private readonly Timer renderProgressTimer = new Timer { Interval=250 };
        private readonly object progressLock = new object();
        private RenderProgress latestProgress;
        private string latestError;
        private readonly Stopwatch exportClock = new Stopwatch();
        private Process renderProcess;
        private RenderJob renderJob;
        private string renderCancelFile;
        private string renderOutputPath;
        private volatile bool publishWindow;
        private bool cancelRequested;
        private bool suppressCompletion;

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
            bool allowLargeExport = false;
            try
            {
                var start = new LogTail(logPath).ReadStart();
                string backgroundPath = start != null && !String.IsNullOrEmpty(start.Background)
                    ? Path.Combine(sourceFolder, start.Background) : null;
                // Select, normalize and validate the destination once on the panel
                // side. ShowReplay repeats the same check under its log lock.
                mp4 = Znake.Replay.Program.ValidateOutputPath(logPath, mp4, backgroundPath);
                var progress = JsonFiles.Read<Znake.Headless.ProgressRecord>(Path.Combine(sourceFolder,"progress.json"),false);
                long frames = start != null && progress != null
                    ? ratio.FrameCount(Math.Max(0,progress.Tick-start.InitialTick)) : -1;
                bool large = frames < 0 || frames > RenderLimits.WarnExportFrameLimit || fps > 120 || ratio.Value < 0.1;
                if (large)
                {
                    string detail = frames < 0
                        ? "The final frame count is not available from the run metadata."
                        : "Estimated frames: " + frames.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".";
                    if (MessageBox.Show(this, detail + " This export may require substantial time and disk space. Continue?",
                        "Large export", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                    allowLargeExport = true;
                }
            }
            catch (Exception ex) { lblStatus.Text = "Invalid export destination: " + ex.Message; return; }

            bool vision  = chkVision.Checked;
            string enc   = cmbEncoder.SelectedItem != null ? cmbEncoder.SelectedItem.ToString() : "auto";
            string replay = settings.ResolveReplayExe();
            int opacity = statsBackground.Checked ? statsOpacity.Value : 0;
            string cancelFile = Path.Combine(Path.GetTempPath(), "znake-render-" + Guid.NewGuid().ToString("N") + ".cancel");
            string args = BuildReplayArgs(logPath, mp4, fps, ticksPerFrame, enc, vision, opacity, allowLargeExport, cancelFile);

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
            cancelRequested = false;
            suppressCompletion = false;
            publishWindow = false;
            renderOutputPath = mp4;
            renderCancelFile = cancelFile;
            runList.Enabled=false;
            btnRender.Enabled = false;
            btnPlay.Enabled   = false;
            btnCancel.Enabled = true;

            RenderJob job = RenderJob.Create();
            renderJob = job;
            var proc = new Process { StartInfo = psi };
            renderProcess = proc;
            proc.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                RenderProgress parsed;
                if(RenderProgress.TryParse(e.Data,out parsed))
                {
                    lock(progressLock) latestProgress=parsed;
                    // The publication window is the short span in which the new
                    // movie and its metadata are renamed into place.
                    if(parsed.Phase=="publish") publishWindow=true;
                    else if(parsed.Phase=="complete") publishWindow=false;
                }
            };
            proc.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if(!String.IsNullOrWhiteSpace(e.Data))
                    lock(progressLock) latestError=e.Data.Length>300?e.Data.Substring(0,300):e.Data;
            };

            try
            {
                proc.Start();
                // Own the whole tree (ShowReplay plus FFmpeg). Closing the job
                // terminates anything that outlives the panel.
                if (job != null) job.TryAssign(proc);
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
                renderProcess = null;
                renderJob = null;
                if (job != null) job.Dispose();
                CleanupCancelFile();
                renderProgressTimer.Stop();
                exportClock.Stop();
                renderProgressBar.Style=ProgressBarStyle.Blocks;
                renderProgressText.Text="Render could not start";
                IsRendering = false;
                runList.Enabled=true;
                btnRender.Enabled = true;
                btnCancel.Enabled = false;
                lblStatus.Text = "Error: " + ex.Message;
            }
        }

        internal void CancelRender()
        {
            if (!IsRendering) return;
            cancelRequested = true;
            btnCancel.Enabled = false;
            renderProgressText.Text = "Canceling…";
            lblStatus.Text = "Canceling render…";
            try
            {
                if (!String.IsNullOrEmpty(renderCancelFile))
                    File.WriteAllText(renderCancelFile, "cancel");
            }
            catch (Exception ex) { lock(progressLock) latestError = "Could not signal cancellation: " + ex.Message; }

            Process process = renderProcess;
            RenderJob job = renderJob;
            if (process != null && job != null)
            {
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        // Give the replay a chance to remove its staged MP4 and
                        // preserve the previous pair, then bound a stuck encoder.
                        // During the publication window the tree is never force
                        // terminated: killing it between the two renames could
                        // split the published pair.
                        if (!process.WaitForExit(10000) && !InPublishWindow()) job.TryTerminate();
                    }
                    catch (Exception) { }
                });
            }
        }

        internal bool CancelAndWaitForExit(int timeoutMilliseconds)
        {
            if (!IsRendering) return true;
            suppressCompletion = true;
            CancelRender();
            Process process = renderProcess;
            RenderJob job = renderJob;
            bool exited = AwaitCancellation(process, job, InPublishWindow(), timeoutMilliseconds);
            if (!exited)
            {
                suppressCompletion = false;
                return false;
            }
            IsRendering = false;
            cancelRequested = false;
            btnCancel.Enabled = false;
            renderProgressTimer.Stop();
            exportClock.Stop();
            renderJob = null;
            if (job != null) job.Dispose();
            renderProcess = null;
            CleanupCancelFile();
            return true;
        }

        // Wait for the replay to unwind on its own, then bound a stuck encoder.
        // The process tree is never force terminated while the new pair is
        // being published: a kill between the two renames could leave the
        // destination with a new movie beside stale metadata.
        internal static bool AwaitCancellation(Process process, RenderJob job, bool publishWindow, int timeoutMilliseconds)
        {
            if (process == null) return true;
            bool exited = WaitForProcess(process, timeoutMilliseconds);
            if (!exited && job != null && !publishWindow)
            {
                job.TryTerminate();
                exited = WaitForProcess(process, 5000);
            }
            if (!exited && process != null && !publishWindow)
            {
                try { if (!process.HasExited) process.Kill(); } catch (Exception) { }
                exited = WaitForProcess(process, 2000);
            }
            return exited;
        }

        // True while the replay is renaming the new movie and its metadata into
        // place. The progress stream is the primary signal; the publication
        // journal is the on-disk fallback for a panel that missed the line.
        private bool InPublishWindow()
        {
            if (publishWindow) return true;
            try
            {
                if (String.IsNullOrEmpty(renderOutputPath)) return false;
                string output = Path.GetFullPath(renderOutputPath);
                return File.Exists(Znake.Replay.Program.RenderPublishJournalPath(output));
            }
            catch (Exception) { return false; }
        }

        private static bool WaitForProcess(Process process, int milliseconds)
        {
            try { return process.WaitForExit(Math.Max(0, milliseconds)); }
            catch (InvalidOperationException) { return true; }
            catch (SystemException) { return true; }
        }

        private void CleanupCancelFile()
        {
            string path = renderCancelFile;
            renderCancelFile = null;
            if (String.IsNullOrEmpty(path)) return;
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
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
            if(progress.Phase=="publish"){renderProgressText.Text="Publishing MP4 and metadata…";return;}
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
            btnCancel.Enabled = false;
            bool wasCanceled = cancelRequested;
            cancelRequested = false;
            RenderJob finishedJob = renderJob;
            renderJob = null;
            renderProcess = null;
            CleanupCancelFile();
            if (finishedJob != null) finishedJob.Dispose();
            if (suppressCompletion) { suppressCompletion = false; return; }

            RenderOutcome outcome = ClassifyRenderOutcome(exitCode, wasCanceled, File.Exists(mp4));
            if (outcome == RenderOutcome.Complete)
            {
                renderProgressBar.Value=1000;
                renderProgressText.Text="100.0% | "+FormatRenderDuration(exportClock.Elapsed.TotalSeconds);
                lblStatus.Text = "Render complete: " + mp4;
                btnPlay.Enabled = true;

                Znake.Replay.ReplayRenderMetadata metadata =
                    Znake.Replay.Program.TryReadRenderMetadata(mp4 + ".render.json");
                if (metadata == null) lblStatus.Text += " (render metadata sidecar missing)";

                // Prefer the replay executable's published provenance. The
                // progress stream reports submitted frames only, not encode
                // completion or the fallback that actually ran.
                string actualEncoder = metadata != null && !String.IsNullOrEmpty(metadata.ActualEncoder)
                    ? metadata.ActualEncoder
                    : (latestProgress!=null && latestProgress.Phase=="complete" ? latestProgress.Codec : enc);
                var sidecar = new RenderSidecar
                {
                    Fps           = fps,
                    TicksPerFrame = ticksPerFrame,
                    VisionOverlay = vision,
                    StatsBackgroundOpacity = opacity,
                    Encoder       = actualEncoder,
                    RequestedEncoder = metadata != null && !String.IsNullOrEmpty(metadata.RequestedEncoder) ? metadata.RequestedEncoder : enc,
                    Renderer      = metadata == null ? null : metadata.Renderer,
                    Fallback      = metadata != null && metadata.Fallback,
                    FallbackReason = metadata == null ? null : metadata.FallbackReason,
                    FrameCount    = metadata == null ? 0 : metadata.FrameCount,
                    InitialTick   = metadata == null ? 0 : metadata.InitialTick,
                    FinalTick     = metadata == null ? 0 : metadata.FinalTick,
                    ValidationSeconds = metadata == null ? (double?)null : metadata.ValidationSeconds,
                    EncodeSeconds = metadata == null ? (double?)null : metadata.EncodeSeconds,
                    PaintSeconds  = metadata == null ? (double?)null : metadata.PaintSeconds,
                    HudSeconds    = metadata == null ? (double?)null : metadata.HudSeconds,
                    ReadbackSeconds = metadata == null ? (double?)null : metadata.ReadbackSeconds,
                    PipeSeconds   = metadata == null ? (double?)null : metadata.PipeSeconds,
                    QueueWaitSeconds = metadata == null ? (double?)null : metadata.QueueWaitSeconds,
                    OverlappedSeconds = metadata == null ? (double?)null : metadata.OverlappedSeconds,
                    EncodeMuxFinalizeSeconds = metadata == null ? (double?)null : metadata.EncodeMuxFinalizeSeconds,
                    RenderCpuSeconds = metadata == null ? (double?)null : metadata.RenderCpuSeconds,
                    EncoderCpuSeconds = metadata == null ? (double?)null : metadata.EncoderCpuSeconds,
                    RenderCpuUtilizationPercent = metadata == null ? (double?)null : metadata.RenderCpuUtilizationPercent,
                    EncoderCpuCores = metadata == null ? (double?)null : metadata.EncoderCpuCores,
                    EncoderCpuSource = metadata == null ? null : metadata.EncoderCpuSource,
                    EncoderProcesses = metadata == null || metadata.EncoderProcesses <= 0 ? (int?)null : metadata.EncoderProcesses,
                    ThroughputFps = metadata == null ? (double?)null : metadata.ThroughputFps,
                    OutputDurationSeconds = metadata == null ? (double?)null : metadata.OutputDurationSeconds,
                    RealtimeFactor = metadata == null ? (double?)null : metadata.RealtimeFactor,
                    PipelineDepth = metadata == null || metadata.PipelineDepth <= 0 ? (int?)null : metadata.PipelineDepth,
                    EncoderProbeSeconds = metadata == null ? (double?)null : metadata.EncoderProbeSeconds,
                    FfmpegVersion = metadata == null ? null : metadata.FfmpegVersion,
                    EncoderProbe = metadata == null ? null : metadata.EncoderProbe,
                    ColorConversion = metadata == null ? null : metadata.ColorConversion,
                    PublishSeconds = metadata == null ? null : metadata.PublishSeconds,
                    TotalSeconds  = metadata == null ? null : metadata.TotalSeconds,
                    Mp4File       = PathForHistory(sourceFolder, mp4),
                    RenderedUtc   = metadata != null && !String.IsNullOrEmpty(metadata.RenderedUtc)
                        ? metadata.RenderedUtc
                        : DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture)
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
            else if (outcome == RenderOutcome.Canceled)
            {
                renderProgressText.Text="Render canceled";
                lblStatus.Text = "Render canceled. Any previously published MP4 was preserved.";
                btnPlay.Enabled = File.Exists(txtMp4.Text.Trim());
            }
            else
            {
                renderProgressText.Text="Render failed";
                string error;
                lock(progressLock) error=latestError;
                lblStatus.Text = "Render failed (exit " + exitCode + "). " + (error??"See recording and encoder settings.");
                btnPlay.Enabled = File.Exists(txtMp4.Text.Trim());
            }
        }

        internal enum RenderOutcome { Complete, Canceled, Failed }

        // The published pair is the only proof of success. A canceled run never
        // reports completion, even when an older movie is still on disk.
        internal static RenderOutcome ClassifyRenderOutcome(int exitCode, bool wasCanceled, bool movieExists)
        {
            if (exitCode == 0 && movieExists) return RenderOutcome.Complete;
            if (wasCanceled || exitCode == 3) return RenderOutcome.Canceled;
            return RenderOutcome.Failed;
        }

        // Store a run-relative movie name when it lives in the run folder and an
        // absolute path otherwise, so History stays correct for either choice.
        private static string PathForHistory(string folder, string mp4)
        {
            if (String.IsNullOrEmpty(folder)) return Path.GetFullPath(mp4);
            string folderFull = Path.GetFullPath(folder);
            if (!folderFull.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
                folderFull += Path.DirectorySeparatorChar;
            string mp4Full = Path.GetFullPath(mp4);
            return mp4Full.StartsWith(folderFull, StringComparison.OrdinalIgnoreCase)
                ? mp4Full.Substring(folderFull.Length)
                : mp4Full;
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
            string encoder, bool vision, int statsOpacity = 0, bool allowLargeExport = false, string cancelFile = null)
        {
            string args = "--log \"" + logPath + "\""
                + " --out \"" + mp4 + "\""
                + " --fps " + fps.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                + " --ticks-per-frame " + FrameRatio.Parse(ticksPerFrame)
                + " --encoder " + encoder;
            if (vision) args += " --vision";
            if(statsOpacity>0)args += " --stats-background-opacity " + statsOpacity.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (allowLargeExport) args += " --allow-large-export";
            if (!String.IsNullOrEmpty(cancelFile)) args += " --cancel-file \"" + cancelFile + "\"";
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
            btnRow.Controls.Add(btnCancel);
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
            btnCancel.Click += delegate { CancelRender(); };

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

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (IsRendering) CancelAndWaitForExit(5000);
                renderProgressTimer.Dispose();
                RenderJob job = renderJob;
                renderJob = null;
                if (job != null) job.Dispose();
                CleanupCancelFile();
            }
            base.Dispose(disposing);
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
