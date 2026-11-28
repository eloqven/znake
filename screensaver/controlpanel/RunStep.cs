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

        // timers
        private readonly Timer statsTimer    = new Timer { Interval = 750 };
        private readonly Timer geometryTimer = new Timer { Interval = 1000 };
        private readonly Timer countdownTimer = new Timer { Interval = 1000 };

        // stats controls
        private readonly Label lblState      = new Label { AutoSize = true };
        private readonly Label lblGameSecs   = new Label { AutoSize = true, Tag = "muted" };
        private readonly Label lblPopulation = new Label { AutoSize = true, Tag = "muted" };
        private readonly Label lblMoves      = new Label { AutoSize = true, Tag = "muted" };
        private readonly Label lblCountdown  = new Label { AutoSize = true, Tag = "warning" };

        private readonly Button btnStart  = new Button { Text = "▶ Start",  Tag = "accent" };
        private readonly Button btnStop   = new Button { Text = "■ Stop",   Tag = "danger" };
        private readonly Button btnResume = new Button { Text = "↺ Resume" };
        private readonly Button btnNewRun = new Button { Text = "New Run" };

        // summary
        private readonly Panel       pnlSummary = new Panel { Visible = false, Tag = "raised" };
        private readonly Label       lblSummaryText = new Label { AutoSize = true };
        private readonly Button      btnStayOnRun = new Button { Text = "Stay on Run" };
        private readonly Button      btnProceed   = new Button { Text = "Proceed →", Tag = "accent" };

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
            UpdateButtons();
        }

        public void ApplySettings(AppSettings s) { settings = s; }

        public void ApplyTheme(ThemePalette palette) { ThemePalette.Apply(this, palette); }

        // ── Launch / Stop / Resume ───────────────────────────────────────────

        public void StartRun(string folder, bool resume)
        {
            if (runnerProcess != null) return;

            countdownTimer.Stop();
            stopWait.Reset();
            runnerKilled = false;
            outputFolder = null;
            lblGameSecs.Text = lblPopulation.Text = lblMoves.Text = "";
            try
            {
                outputFolder = Path.GetFullPath(folder);
                if (!resume) Directory.CreateDirectory(outputFolder);
                stopFilePath = Path.Combine(outputFolder, "stop-" + Guid.NewGuid().ToString("N") + ".signal");
                logTail = new LogTail(Path.Combine(outputFolder, "show.log.jsonl"));
                geometryTimer.Interval = Math.Max(500, (int)(settings.Setup.SnapshotSeconds * 1000));
                runSeed = settings.Setup.Seed;
                runBackground = settings.Setup.BackgroundPath;
                runStartedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                runnerProcess = Process.Start(BuildProcessStartInfo(settings.ResolveRunnerExe(), outputFolder, resume));
                if (runnerProcess == null) throw new InvalidOperationException("The runner could not be started.");
            }
            catch (Exception error)
            {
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

        private ProcessStartInfo BuildProcessStartInfo(string runner, string folder, bool resume)
        {
            string args = SetupStep.BuildRunnerArgs(settings.Setup, folder, stopFilePath, resume, false);

            return new ProcessStartInfo(runner, args)
            {
                UseShellExecute = false,
                CreateNoWindow  = true
            };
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
                lblGameSecs.Text   = "Game: " + current.GameSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "s";
                lblPopulation.Text = "Pop: " + current.Population + "/" + current.Cast;
                lblMoves.Text      = "Moves: " + current.Moves;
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
            if (logTail.Poll() && logTail.StartRecord != null)
            {
                var scene = new GridSceneState
                {
                    BackgroundPath = runBackground,
                    Start          = logTail.StartRecord,
                    Snapshot       = logTail.LatestSnapshot
                };
                preview.UpdateScene(scene);
            }
        }

        private void FinishRun(ProgressRecord current, ProgressRecord onDisk)
        {
            int exitCode = runnerProcess.ExitCode;
            runnerProcess.Dispose();
            runnerProcess = null;
            string status = current == null ? null : current.Status;
            bool failed = IsOneOf(status, "failed", "error", "replay-failed", "replay-missing");
            if (exitCode == 0 && IsOneOf(status, "complete", "extinct", "time-limit"))
            {
                machine.MarkCompleted(String.Equals(status, "extinct", StringComparison.OrdinalIgnoreCase) ||
                    current.Population == 0);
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
                machine.MarkFailed(failed ? "Runner reported " + status + "."
                    : exitCode != 0 ? "Runner exited with code " + exitCode + "."
                    : "Runner exited without a final progress record.");
                status = "failed";
                lblState.Text = "Failed";
            }
            stopWait.Reset();
            statsTimer.Stop();
            geometryTimer.Stop();
            if (current != null) OnGeometryTick(this, EventArgs.Empty);
            try { File.Delete(stopFilePath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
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
                lblCountdown.Visible = true;
            }
            else
            {
                lblCountdown.Visible = false;
            }
        }

        // ── Button state ─────────────────────────────────────────────────────

        private void UpdateButtons()
        {
            btnStart.Enabled  = machine.CanStart;
            btnStop.Enabled   = machine.CanStop && !stopWait.IsRunning;
            btnResume.Enabled = (machine.CanResume || machine.State == RunStepState.Failed) &&
                outputFolder != null && File.Exists(Path.Combine(outputFolder, "world.json"));
            btnNewRun.Enabled = machine.CanNewRun;
            btnProceed.Enabled = machine.CanRender;
            btnStayOnRun.Enabled = machine.CountdownActive;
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

            // button row
            var btnRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
            btnRow.Controls.Add(btnStart);
            btnRow.Controls.Add(btnStop);
            btnRow.Controls.Add(btnResume);
            btnRow.Controls.Add(btnNewRun);
            layout.Controls.Add(btnRow);

            // stats row
            var statsRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
            statsRow.Controls.Add(lblState);
            statsRow.Controls.Add(lblGameSecs);
            statsRow.Controls.Add(lblPopulation);
            statsRow.Controls.Add(lblMoves);
            statsRow.Controls.Add(lblCountdown);
            layout.Controls.Add(statsRow);

            // summary banner
            BuildSummaryPanel();
            layout.Controls.Add(pnlSummary);

            // grid preview (passed in)
            preview.Dock = DockStyle.Fill;
            layout.Controls.Add(preview);

            Controls.Add(layout);

            // wire button events
            btnStart.Click  += delegate(object s, EventArgs e)
            {
                string folder = SetupStep.ResolveOutputFolder(
                    settings.Setup.OutputRoot, settings.Setup.Seed, DateTime.Now);
                StartRun(folder, false);
            };
            btnStop.Click   += delegate(object s, EventArgs e) { RequestStop(); };
            btnResume.Click += delegate(object s, EventArgs e)
            {
                if (!String.IsNullOrEmpty(outputFolder)) StartRun(outputFolder, true);
            };
            btnNewRun.Click += delegate(object s, EventArgs e)
            {
                if (machine.State == RunStepState.Running) return;
                machine.ResetToIdle();
                pnlSummary.Visible = false;
                lblState.Text = "";
                CancelCountdown();
            };
        }

        private void BuildSummaryPanel()
        {
            var inner = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
            inner.Controls.Add(lblSummaryText);
            inner.Controls.Add(btnStayOnRun);
            inner.Controls.Add(btnProceed);
            pnlSummary.Controls.Add(inner);
            pnlSummary.Height = 48;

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
            }
            base.Dispose(disposing);
        }
    }
}
