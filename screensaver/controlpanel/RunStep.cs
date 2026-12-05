using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using Znake.Headless;

namespace Znake.ControlPanel
{
    /// <summary>
    /// Step 2 — run: launches ZnakeHeadless, polls progress + log tail, graceful stop, resume.
    /// </summary>
    internal sealed class RunStep : UserControl
    {
        private AppSettings settings;
        private readonly HistoryStore history;
        private readonly RunStateMachine machine = new RunStateMachine();
        private readonly GridPreview preview;

        private Process runnerProcess;
        private string  outputFolder;
        private string  stopFilePath;
        private LogTail logTail;
        private string runStartedUtc;
        private string runBackground;
        private uint runSeed;
        private readonly Stopwatch stopWait = new Stopwatch();
        private bool runnerKilled;
        private string runnerError;
        private bool recordContinuingRun;
        private string pendingSourceFolder;
        private RunStepState pendingSourceState;
        private string continuationIssue;
        private int previewRefreshTicks; private long lastPreviewTick = -1;
        private long lastPreviewFallTick;
        private GridSceneState previewWithoutFlash;

        // timers
        private readonly Timer statsTimer    = new Timer { Interval = 750 };
        private readonly Timer geometryTimer = new Timer { Interval = 1000 };
        private readonly Timer countdownTimer = new Timer { Interval = 1000 };
        private readonly Timer flashPreviewTimer = new Timer();

        // stats controls
        private readonly Label lblState      = new Label { AutoSize = true };
        private readonly Label lblGameSecs   = new Label { AutoSize = true, Tag = "muted" };
        private readonly Label lblPopulation = new Label { AutoSize = true, Tag = "muted" };
        private readonly Label lblMoves      = new Label { AutoSize = true, Tag = "muted" };
        private readonly Label lblCountdown  = new Label { AutoSize = true, Tag = "warning" };
        private readonly Label lblLaunchNotice = new Label
        {
            AutoSize = true, Tag = "warning",
            Text = "GPU gameplay is unavailable. Choose CPU in Setup to start or resume."
        };

        private readonly Button btnStart  = new Button { Text = "▶ Start",  Tag = "accent" };
        private readonly Button btnStop   = new Button { Text = "■ Stop",   Tag = "danger" };
        private readonly Button btnResume = new Button { Text = "↺ Resume" };
        private readonly Button btnPause = new Button { Text = "Pause", AutoSize = true };
        private readonly NumericUpDown runPace = new NumericUpDown { Minimum=0, Maximum=1000, DecimalPlaces=1, Increment=0.1m, Width=70 };
        private bool pausePending, pauseConfirmed, resumePending;
        private bool headerActive;
        private Control[] headerControls;
        private readonly Button btnNewRun = new Button { Text = "New Run" };

        // summary
        private readonly Panel       pnlSummary = new Panel { Visible = false, Tag = "raised" };
        private readonly Label       lblSummaryText = new Label { AutoSize = true };
        private readonly Button      btnStayOnRun = new Button { Text = "Stay on Run" };
        private readonly Button      btnProceed   = new Button { Text = "Proceed →", Tag = "accent" };
        private readonly Button      btnContinue  = new Button { Text = "Continue from last run", AutoSize = true };
        private readonly Label lblContinuation = new Label { AutoSize = true, MaximumSize = new System.Drawing.Size(620, 0), Tag = "muted" };
        private readonly Label lblDevice = new Label { AutoSize = true, Tag = "muted" };

        public event EventHandler ProceedToRender;
        public event EventHandler<string> OutputFolderReady;
        public event EventHandler RunEnded;

        public string OutputFolder { get { return outputFolder; } }
        public RunStateMachine Machine { get { return machine; } }

        public RunStep(AppSettings settings, HistoryStore history, GridPreview preview)
        {
            this.settings = settings;
            this.history  = history;
            this.preview  = preview;
            Build();
            statsTimer.Tick    += OnStatsTick;
            geometryTimer.Tick += OnGeometryTick;
            countdownTimer.Tick += OnCountdownTick;
            flashPreviewTimer.Tick += delegate { EndPreviewFlash(); };
            UpdateButtons();
        }

        public void ApplySettings(AppSettings s)
        {
            settings = s;
            UpdateButtons();
        }

        private bool CanLaunch { get { return settings.Setup.SimulationDevice != "gpu"; } }

        public void ApplyTheme(ThemePalette palette) { ThemePalette.Apply(this, palette); }

        // ── Launch / Stop / Resume ───────────────────────────────────────────

        public void StartRun(string folder, bool resume)
        {
            StartRun(folder, resume, null, null);
        }

        private void StartRun(string folder, bool resume, ContinuationSource source, string replacement)
        {
            if (runnerProcess != null) return;
            if (!CanLaunch)
            {
                CancelCountdown();
                return;
            }

            countdownTimer.Stop();
            EndPreviewFlash();
            previewWithoutFlash = null;
            lastPreviewFallTick = -1; lastPreviewTick = -1;
            stopWait.Reset();
            pausePending = pauseConfirmed = resumePending = false;
            runPace.Value = (decimal)settings.Setup.Pace;
            runnerKilled = false;
            runnerError = null;
            recordContinuingRun = source != null;
            pendingSourceFolder = source == null ? null : source.Folder;
            pendingSourceState = machine.State;
            outputFolder = null;
            ClearRunStats();
            try
            {
                outputFolder = Path.GetFullPath(folder);
                // Each launch owns its signals, even when two launches pick the same recording folder.
                string signalFolder = Path.GetDirectoryName(outputFolder) ?? outputFolder;
                if (!resume) Directory.CreateDirectory(signalFolder);
                stopFilePath = Path.Combine(signalFolder, "stop-" + Guid.NewGuid().ToString("N") + ".signal");
                logTail = new LogTail(Path.Combine(outputFolder, "show.log.jsonl"));
                previewRefreshTicks = Math.Max(1, settings.Setup.PreviewRefreshTicks);
                geometryTimer.Interval = settings.Setup.FlashFallLanding ? 50 : 100;
                runSeed = source == null ? settings.Setup.Seed : source.World.ShowSeed;
                runBackground = source == null ? settings.Setup.BackgroundPath : source.Background;
                runStartedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                runnerProcess = Process.Start(BuildProcessStartInfo(settings.ResolveRunnerExe(), outputFolder, resume,
                    source == null ? null : source.Folder, replacement));
                if (runnerProcess == null) throw new InvalidOperationException("The runner could not be started.");
                runnerProcess.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs args)
                {
                    if (runnerError == null && !String.IsNullOrWhiteSpace(args.Data)) runnerError = args.Data;
                };
                runnerProcess.BeginErrorReadLine();
            }
            catch (Exception error)
            {
                if (RestoreRejectedContinuation(error.Message)) return;
                machine.MarkFailed(error.Message);
                lblState.Text = "Failed";
                ShowSummaryBanner();
                UpdateButtons();
                return;
            }
            machine.BeginRun();
            UpdateButtons();
            UpdateCountdownLabel();
            lblState.Text = "Running…";
            pnlSummary.Visible = false;

            statsTimer.Start();
            geometryTimer.Start();

            if (OutputFolderReady != null) OutputFolderReady(this, outputFolder);
        }

        private ProcessStartInfo BuildProcessStartInfo(string runner, string folder, bool resume,
            string sourceFolder, string replacement)
        {
            string args = SetupStep.BuildRunnerArgs(settings.Setup, folder, stopFilePath, resume, false,
                sourceFolder, replacement);

            return new ProcessStartInfo(runner, args)
            {
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow  = true
            };
        }

        internal void RestoreLastSummary()
        {
            if (machine.State != RunStepState.Idle) return;
            HistoryEntry entry = history.LatestCompletedRun();
            if (entry == null) return;
            outputFolder = entry.Folder;
            if (entry.Status == "stopped") machine.MarkStopped();
            else machine.MarkCompleted(entry.Status == "extinct", 0);
            lblState.Text = entry.Status == "stopped" ? "Last run stopped" : "Last run complete";
            lblGameSecs.Text = "Game: " + entry.GameSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "s";
            lblPopulation.Text = "Living: " + entry.Population + " · Starting cast: " + entry.Cast;
            lblMoves.Text = "Moves: " + entry.Moves;
            lblDevice.Text = "Run device: " + (entry.SimulationDevice ?? "CPU");
            ShowSummaryBanner();
            UpdateButtons();
        }

        internal void RefreshContinuation()
        {
            if (!machine.CanContinue || String.IsNullOrEmpty(outputFolder)) return;
            VerifyContinuation(false);
        }

        private void VerifyContinuation(bool launch)
        {
            continuationIssue = null;
            try
            {
                DateTimeOffset selected;
                ContinuationSource source = !String.IsNullOrWhiteSpace(settings.Setup.BackgroundPath) &&
                    DateTimeOffset.TryParse(settings.Setup.BackgroundSelectedUtc, out selected)
                    ? ContinuationSource.Load(outputFolder, settings.Setup.BackgroundPath, selected)
                    : ContinuationSource.Load(outputFolder, null);
                string replacement = source.ReplacesBackground ? source.Background : null;
                lblContinuation.Text = "Continue at tick " + source.World.Ticks + " on the saved " + source.World.Width +
                    "×" + source.World.Height + " grid. Uses current Setup duration, pace, snapshots and rules." +
                    (replacement == null ? " Keeps the source background." : " Uses the selected background.");
                if (launch)
                {
                    string folder = SetupStep.ResolveOutputFolder(settings.Setup.OutputRoot, source.World.ShowSeed, DateTime.Now);
                    StartRun(source.ValidateOutputFolder(folder), false, source, replacement);
                }
            }
            catch (Exception error)
            {
                continuationIssue = error.Message;
                lblContinuation.Text = "Continuation unavailable. " + continuationIssue;
            }
            UpdateButtons();
        }

        private void SendPaceControl(string value)
        {
            string path = stopFilePath + ".pace";
            string temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
            try { File.WriteAllText(temp,value); if(File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path); }
            finally { if(File.Exists(temp)) File.Delete(temp); }
        }
        private void RequestPause()
        {
            if(runnerProcess==null || pausePending || pauseConfirmed || resumePending || stopWait.IsRunning)return;
            try { SendPaceControl("pause"); pausePending=true; lblState.Text="Pausing..."; UpdateButtons(); }
            catch(Exception ex) { lblState.Text=ex.Message; }
        }
        private void ResumePaused()
        {
            if(!pauseConfirmed || resumePending)return;
            try { SendPaceControl(runPace.Value.ToString(CultureInfo.InvariantCulture)); resumePending=true; lblState.Text="Resuming..."; UpdateButtons(); }
            catch(Exception ex) { lblState.Text=ex.Message; }
        }

        public void RequestStop()
        {
            if (runnerProcess == null || stopWait.IsRunning || runnerProcess.HasExited) return;

            stopWait.Start();
            lblState.Text = "Stopping…";
            try { File.WriteAllText(stopFilePath, "stop"); }
            catch (IOException error) { lblState.Text = "Stop signal failed: " + error.Message; }
            catch (UnauthorizedAccessException error) { lblState.Text = "Stop signal failed: " + error.Message; }
            UpdateButtons();
        }

        // ── Timer Callbacks ──────────────────────────────────────────────────

        private void OnStatsTick(object sender, EventArgs e)
        {
            if (runnerProcess == null) return;
            bool exited = runnerProcess.HasExited;
            ProgressRecord onDisk = JsonFiles.Read<ProgressRecord>(Path.Combine(outputFolder, "progress.json"), false);
            ProgressRecord current = IsCurrentProgress(onDisk) ? onDisk : null;
            if (current != null)
            {
                if (current.Status == "paused" && pausePending && !stopWait.IsRunning) { pausePending=false; pauseConfirmed=true; lblState.Text="Paused"; UpdateButtons(); }
                if (current.Status == "running" && resumePending && !stopWait.IsRunning) { pauseConfirmed=false; resumePending=false; lblState.Text="Running"; UpdateButtons(); }
                lblGameSecs.Text   = "Game: " + current.GameSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "s";
                lblPopulation.Text = "Living: " + current.Population + " · Starting cast: " + current.Cast;
                lblMoves.Text      = "Moves: " + current.Moves;
                lblDevice.Text     = "Simulation: " + (current.SimulationDevice ?? "CPU");
                if (recordContinuingRun)
                {
                    recordContinuingRun = false;
                    pendingSourceFolder = null;
                    try { history.RecordOutcome(outputFolder, runSeed, runStartedUtc, current.Status, current); }
                    catch (IOException error) { lblState.Text = "History could not be saved: " + error.Message; }
                    catch (UnauthorizedAccessException error) { lblState.Text = "History could not be saved: " + error.Message; }
                }
            }
            if (exited)
            {
                FinishRun(current, onDisk);
            }
            else if (stopWait.ElapsedMilliseconds >= 4000 && !runnerKilled)
            {
                try
                {
                    runnerProcess.Kill();
                    runnerKilled = true;
                }
                catch (InvalidOperationException) { }
                catch (Win32Exception error)
                {
                    lblState.Text = "Could not stop the runner: " + error.Message;
                    stopWait.Restart();
                }
            }
        }

        private bool IsCurrentProgress(ProgressRecord progress)
        {
            if (progress == null) return false;
            if (progress.StopFile != null)
                return String.Equals(progress.StopFile, stopFilePath, StringComparison.OrdinalIgnoreCase);

            // Older runner overrides write the same UTC timestamp format but omit the stop-file path.
            return String.CompareOrdinal(progress.UpdatedUtc, runStartedUtc) >= 0;
        }

        private static bool IsOneOf(string status, params string[] candidates)
        {
            foreach (string candidate in candidates)
            {
                if (String.Equals(status, candidate, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private void OnGeometryTick(object sender, EventArgs e)
        {
            if (logTail == null) return;
            bool updated;
            try { updated = logTail.Poll(); }
            catch (InvalidDataException error)
            {
                geometryTimer.Stop();
                lblState.Text = "Replay preview stopped: " + error.Message;
                return;
            }
            if ((updated || runnerProcess == null) && logTail.StartRecord != null)
            {
                geometryTimer.Interval = logTail.StartRecord.FlashFallLanding ? 50 : 100;
                var snapshot = logTail.LatestSnapshot;
                FallFlash newFlash = logTail.LatestFall;
                bool flashDue = snapshot != null && newFlash != null && newFlash.Tick >= snapshot.Tick &&
                    newFlash.Tick > lastPreviewFallTick && runnerProcess != null;
                bool normalDue = snapshot == null ? previewWithoutFlash == null :
                    ShouldRefreshPreview(lastPreviewTick, snapshot.Tick, previewRefreshTicks, runnerProcess == null);
                if (!normalDue && !flashDue) return;
                if (normalDue && snapshot != null) lastPreviewTick = snapshot.Tick;
                string background = logTail.StartRecord.Background == null ? runBackground :
                    Path.Combine(outputFolder, logTail.StartRecord.Background);
                previewWithoutFlash = new GridSceneState
                {
                    BackgroundPath = background,
                    Start          = logTail.StartRecord,
                    Snapshot       = snapshot != null && snapshot.FallFlash != null ? snapshot.WithFallFlash(null) : snapshot
                };
                FallFlash flash = logTail.LatestFall;
                if (snapshot != null && machine.State == RunStepState.Stopped) flash = snapshot.FallFlash;
                if (snapshot == null || flash == null || flash.Tick < snapshot.Tick ||
                    (machine.State != RunStepState.Stopped && (runnerProcess == null || flash.Tick <= lastPreviewFallTick)))
                {
                    EndPreviewFlash();
                    return;
                }
                lastPreviewFallTick = flash.Tick;
                preview.UpdateScene(new GridSceneState
                {
                    BackgroundPath = background, Start = logTail.StartRecord, Snapshot = snapshot.WithFallFlash(flash)
                });
                if (runnerProcess != null)
                {
                    double pace = (double)runPace.Value;
                    flashPreviewTimer.Stop();
                    flashPreviewTimer.Interval = pace > 0 ? Math.Max(1, (int)Math.Round(1000 * World.StepSeconds / pace)) : 50;
                    flashPreviewTimer.Start();
                }
            }
        }

        internal static bool ShouldRefreshPreview(long last, long current, int interval, bool force)
        {
            return force || last < 0 || current < last || current - last >= Math.Max(1, interval);
        }

        private void EndPreviewFlash()
        {
            flashPreviewTimer.Stop();
            if (previewWithoutFlash != null) preview.UpdateScene(previewWithoutFlash);
        }

        private void FinishRun(ProgressRecord current, ProgressRecord onDisk)
        {
            int exitCode = runnerProcess.ExitCode;
            runnerProcess.WaitForExit();
            runnerProcess.Dispose();
            runnerProcess = null;
            string status = current == null ? null : current.Status;
            bool failed = IsOneOf(status, "failed", "error", "replay-failed", "replay-missing");
            if (exitCode == 0 && IsOneOf(status, "complete", "extinct", "time-limit"))
            {
                machine.MarkCompleted(String.Equals(status, "extinct", StringComparison.OrdinalIgnoreCase));
                lblState.Text = "Complete";
            }
            else if (runnerKilled || (exitCode == 0 &&
                (String.Equals(status, "stopped", StringComparison.OrdinalIgnoreCase) || (stopWait.IsRunning && !failed))))
            {
                status = "stopped";
                machine.MarkStopped();
                lblState.Text = "Stopped";
            }
            else
            {
                machine.MarkFailed(runnerError ?? (failed ? "Runner reported " + status + "."
                    : exitCode != 0 ? "Runner exited with code " + exitCode + "."
                    : "Runner exited without a final progress record."));
                status = "failed";
                lblState.Text = "Failed";
            }
            stopWait.Reset();
            statsTimer.Stop();
            geometryTimer.Stop();
            EndPreviewFlash();
            if (current != null) OnGeometryTick(this, EventArgs.Empty);
            pausePending = pauseConfirmed = resumePending = false;
            try { File.Delete(stopFilePath + ".pace"); File.Delete(stopFilePath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            if (machine.State == RunStepState.Failed && RestoreRejectedContinuation(machine.FailureMessage))
            {
                if (RunEnded != null) RunEnded(this, EventArgs.Empty);
                return;
            }
            ShowSummaryBanner();
            UpdateButtons();
            if (current != null || machine.State == RunStepState.Stopped)
            {
                try { history.RecordOutcome(outputFolder, runSeed, runStartedUtc, status, onDisk); }
                catch (IOException error) { lblState.Text = "History could not be saved: " + error.Message; }
                catch (UnauthorizedAccessException error) { lblState.Text = "History could not be saved: " + error.Message; }
            }
            if (RunEnded != null) RunEnded(this, EventArgs.Empty);
        }

        private bool RestoreRejectedContinuation(string message)
        {
            if (pendingSourceFolder == null) return false;
            outputFolder = pendingSourceFolder;
            pendingSourceFolder = null;
            if (pendingSourceState == RunStepState.Stopped) machine.MarkStopped();
            else machine.MarkCompleted(pendingSourceState == RunStepState.CompletedExtinction, 0);
            ShowSummaryBanner();
            UpdateButtons();
            lblState.Text = "Continuation failed. " + message;
            return true;
        }

        // ── Summary Banner ───────────────────────────────────────────────────

        private void ShowSummaryBanner()
        {
            lblSummaryText.Text = machine.State == RunStepState.CompletedExtinction
                ? "Run complete — extinction!"
                : machine.State == RunStepState.CompletedTimeLimit
                    ? "Run complete — time limit reached."
                    : machine.State == RunStepState.Failed
                    ? "Run failed: " + machine.FailureMessage
                    : "Run stopped.";
            pnlSummary.Visible = true;
            lblContinuation.Visible = machine.CanContinue;
            RefreshContinuation();
            UpdateCountdownLabel();
            if (machine.CountdownActive) countdownTimer.Start();
        }

        private void OnCountdownTick(object sender, EventArgs e)
        {
            if (machine.TickCountdown())
            {
                countdownTimer.Stop();
                UpdateCountdownLabel();
                UpdateButtons();
                if (ProceedToRender != null) ProceedToRender(this, EventArgs.Empty);
                return;
            }
            UpdateCountdownLabel();
        }

        private void UpdateCountdownLabel()
        {
            if (machine.CountdownActive)
            {
                lblCountdown.Text    = "Proceeding in " + machine.CountdownRemainingSeconds + "s…";
                lblCountdown.Visible = headerActive;
            }
            else
            {
                lblCountdown.Visible = false;
            }
        }

        // ── Button state ─────────────────────────────────────────────────────

        private void UpdateButtons()
        {
            lblLaunchNotice.Visible = headerActive && !CanLaunch && runnerProcess == null;
            btnStart.Enabled  = CanLaunch && machine.CanStart;
            btnStop.Enabled   = machine.CanStop && !stopWait.IsRunning;
            btnPause.Enabled = machine.CanStop && !stopWait.IsRunning && !pausePending && !pauseConfirmed && !resumePending;
            runPace.Enabled = pauseConfirmed && !resumePending && !stopWait.IsRunning;
            btnResume.Enabled = (pauseConfirmed && !resumePending && !stopWait.IsRunning) || (CanLaunch && (machine.CanResume || machine.State == RunStepState.Failed) &&
                outputFolder != null && File.Exists(Path.Combine(outputFolder, "world.json")));
            btnNewRun.Enabled = machine.CanNewRun;
            btnProceed.Enabled = machine.CanRender;
            btnContinue.Enabled = CanLaunch && machine.CanContinue && outputFolder != null && continuationIssue == null;
            btnStayOnRun.Enabled = machine.CountdownActive;
        }

        private void ClearRunStats()
        {
            lblGameSecs.Text = lblPopulation.Text = lblMoves.Text = lblDevice.Text = "";
        }

        private void CancelCountdown()
        {
            machine.StayOnRun();
            countdownTimer.Stop();
            UpdateCountdownLabel();
            UpdateButtons();
        }

        // ── Build UI ─────────────────────────────────────────────────────────

        private void Build()
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                Padding = new Padding(4)
            };

            headerControls = new Control[] { btnStart,btnPause,btnResume,btnStop,btnNewRun,
                PanelLayout.ParameterLabel("Pace:","timing"),runPace,lblState,lblGameSecs,lblPopulation,lblMoves,lblDevice,lblCountdown,lblLaunchNotice };
            var localHeader=new FlowLayoutPanel { Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=true };
            localHeader.Controls.AddRange(headerControls);
            layout.Controls.Add(localHeader);

            // summary banner
            BuildSummaryPanel();
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            layout.Controls.Add(pnlSummary);

            // grid preview (passed in)
            preview.Dock = DockStyle.Fill;
            layout.Controls.Add(preview);

            Controls.Add(layout);

            // wire button events
            btnStart.Click  += delegate(object s, EventArgs e)
            {
                string folder = SetupStep.PlannedOutput(settings.Setup);
                StartRun(folder, false);
            };
            btnStop.Click   += delegate(object s, EventArgs e) { RequestStop(); };
            btnPause.Click += delegate { RequestPause(); };
            btnResume.Click += delegate(object s, EventArgs e)
            {
                if (pauseConfirmed) ResumePaused();
                else if (!String.IsNullOrEmpty(outputFolder)) StartRun(outputFolder, true);
            };
            btnNewRun.Click += delegate(object s, EventArgs e)
            {
                if (machine.State == RunStepState.Running) return;
                machine.ResetToIdle();
                pnlSummary.Visible = false;
                lblState.Text = "";
                ClearRunStats();
                flashPreviewTimer.Stop();
                previewWithoutFlash = null;
                preview.UpdateScene(null);
                CancelCountdown();
            };
        }

        internal Control[] HeaderControls { get { return headerControls; } }
        internal void SetHeaderActive(bool active)
        {
            headerActive=active;
            foreach(Control c in headerControls)c.Visible=active;
            UpdateButtons(); UpdateCountdownLabel();
        }

        private void BuildSummaryPanel()
        {
            var inner = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
            inner.Controls.Add(lblSummaryText);
            inner.Controls.Add(btnStayOnRun);
            inner.Controls.Add(btnProceed);
            inner.Controls.Add(btnContinue);
            var rows = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 1 };
            rows.Controls.Add(inner);
            rows.Controls.Add(lblContinuation);
            pnlSummary.Controls.Add(rows);
            pnlSummary.AutoSize = true;

            btnStayOnRun.Click += delegate(object s, EventArgs e)
            {
                CancelCountdown();
            };
            btnProceed.Tag = "accent";
            btnProceed.Click += delegate(object s, EventArgs e)
            {
                CancelCountdown();
                if (ProceedToRender != null) ProceedToRender(this, EventArgs.Empty);
            };
            btnContinue.Click += delegate
            {
                if (!machine.CanContinue || runnerProcess != null || outputFolder == null) return;
                CancelCountdown();
                VerifyContinuation(true);
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (runnerProcess != null)
                {
                    RequestStop();
                    runnerProcess.Dispose();
                    runnerProcess = null;
                }
                statsTimer.Dispose();
                geometryTimer.Dispose();
                countdownTimer.Dispose();
                flashPreviewTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
