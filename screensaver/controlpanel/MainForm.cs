using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Media;
using System.Windows.Forms;

namespace Znake.ControlPanel
{
    /// <summary>
    /// Studio navigation for Setup, Run, Render, Settings and History.
    /// F5=Start, F6=Stop, F7=Render, F8=Play.
    /// </summary>
    internal sealed class MainForm : Form
    {
        private readonly string        dataRoot;
        private          AppSettings   settings;
        private          ThemePalette  palette;

        private readonly PresetStore   presets;
        private readonly HistoryStore  history;
        private readonly GridPreview   preview;
        private          IGridRenderer renderer;

        private readonly SetupStep  setupStep;
        private readonly RunStep    runStep;
        private readonly RenderStep renderStep;
        private readonly ScreensaverStep screensaverStep = new ScreensaverStep();

        // step pill buttons
        private readonly Button btnSetupPill  = new Button { Text = "1 · Setup" };
        private readonly Button btnRunPill    = new Button { Text = "2 · Run"   };
        private readonly Button btnRenderPill = new Button { Text = "3 · Render" };
        private readonly Button btnHistory = new Button { Text = "4 · History", AutoSize = true };
        private readonly Button btnScreensaver = new Button { Text = "5 · Screensaver", AutoSize = true };
        private readonly Button btnSettings = new Button { Text = "Settings" };
        private readonly CrazyWildTile btnEe = new CrazyWildTile();
        private readonly EeKeySequence eeSequence = new EeKeySequence();
        private readonly Button btnTheme      = new Button { Text = "☀ Light"  };
        private readonly Button btnRestart    = new Button { Text = "Restart to update", AutoSize = true, Visible = false, Tag = "accent" };
        private readonly Timer updateTimer = new Timer { Interval = 1500 };
        private readonly DateTime runningBuildUtc = File.GetLastWriteTimeUtc(Application.ExecutablePath);
        private bool restarting;

        // panels
        private readonly Panel pnlSetup  = new Panel { Dock = DockStyle.Fill };
        private readonly Panel pnlRun    = new Panel { Dock = DockStyle.Fill };
        private readonly Panel pnlRender = new Panel { Dock = DockStyle.Fill };
        private readonly Panel pnlHistory = new Panel { Dock = DockStyle.Fill };
        private readonly Panel pnlScreensaver = new Panel { Dock = DockStyle.Fill };
        private readonly Panel pnlSettings = new Panel { Dock = DockStyle.Fill };
        private readonly NumericUpDown uiZoom = new NumericUpDown
        {
            Minimum = AppSettings.MinUiZoomPercent, Maximum = AppSettings.MaxUiZoomPercent,
            Increment = 25, Width = 90, AccessibleName = "UI zoom percent"
        };
        private ZoomViewport viewport;

        private int currentStep;

        // toast — only once per completion
        private NotifyIcon notifyIcon;
        private bool       toastShownForCurrentRun;

        public MainForm(string dataRoot, AppSettings settings, ThemePalette palette)
        {
            this.dataRoot = dataRoot;
            this.settings = settings;
            this.palette  = palette;

            Text            = "Znake Control Panel";
            Size            = new Size(1100, 760);
            MinimumSize     = new Size(800, 540);
            StartPosition   = FormStartPosition.CenterScreen;

            presets = new PresetStore(dataRoot);
            history = new HistoryStore(dataRoot);
            preview = new GridPreview();

            // create renderer
            renderer = GridRendererFactory.Create(settings.UseGpuPreview);
            preview.SetRenderer(renderer);
            preview.ApplySettings(settings);

            setupStep   = new SetupStep(settings, presets);
            runStep     = new RunStep(settings, history, preview);
            renderStep  = new RenderStep(settings, history);

            BuildForm();
            WireEvents();
            runStep.RestoreLastSummary();
            ApplyTheme();
            ShowStep(0);
            viewport.ApplyZoom(settings.UiZoomPercent);

            SetupNotifyIcon();
        }

        // ── Build ─────────────────────────────────────────────────────────────

        private void BuildForm()
        {
            var root = new TableLayoutPanel
            {
                RowCount = 2,
                ColumnCount = 1,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var toolbar = BuildToolbar();
            root.Controls.Add(toolbar, 0, 0);
            bool sizingToolbar = false;
            Action fitToolbar = delegate {
                if(sizingToolbar || root.ClientSize.Width < 100)return;
                sizingToolbar=true;
                try { int height=Math.Max(36,toolbar.GetPreferredSize(new Size(root.ClientSize.Width,0)).Height+4); if(Math.Abs(root.RowStyles[0].Height-height)>0.5f)root.RowStyles[0].Height=height; }
                finally{sizingToolbar=false;}
            };
            root.SizeChanged+=delegate{fitToolbar();};
            toolbar.Layout+=delegate{fitToolbar();};

            var body = new Panel { Dock = DockStyle.Fill };
            pnlSetup.Controls.Add(setupStep);    setupStep.Dock = DockStyle.Fill;
            pnlRun.Controls.Add(runStep);         runStep.Dock   = DockStyle.Fill;
            pnlRender.Controls.Add(renderStep);   renderStep.Dock = DockStyle.Fill;
            pnlHistory.Controls.Add(renderStep.HistoryView);
            BuildSettings();
            body.Controls.Add(pnlSetup);
            body.Controls.Add(pnlRun);
            body.Controls.Add(pnlRender);
            body.Controls.Add(pnlHistory);
            body.Controls.Add(pnlSettings);
            pnlScreensaver.Controls.Add(screensaverStep); screensaverStep.Dock=DockStyle.Fill;
            body.Controls.Add(pnlScreensaver);
            root.Controls.Add(body, 0, 1);

            viewport = new ZoomViewport(root, new Size(760, 480));
            Controls.Add(viewport);
        }

        private void BuildSettings()
        {
            var layout = new FlowLayoutPanel
            {
                Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, AutoSize = true,
                WrapContents = false, Padding = new Padding(8)
            };
            uiZoom.Value = AppSettings.NormalizeUiZoom(settings.UiZoomPercent);
            var apply = new Button { Text = "Apply", AutoSize = true, Tag = "accent" };
            apply.Click += delegate
            {
                int previous = settings.UiZoomPercent;
                int next = (int)uiZoom.Value;
                if (next == previous) return;
                settings.UiZoomPercent = next;
                try { settings.Save(dataRoot); }
                catch (Exception error)
                {
                    if (!(error is IOException) && !(error is UnauthorizedAccessException)) throw;
                    settings.UiZoomPercent = previous;
                    MessageBox.Show(this, error.Message, "Could not save zoom", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                viewport.ApplyZoom(settings.UiZoomPercent);
            };
            layout.Controls.Add(new Label { Text = "UI zoom (%)", AutoSize = true });
            layout.Controls.Add(uiZoom);
            layout.Controls.Add(apply);
            pnlSettings.Controls.Add(layout);
        }

        private Control BuildToolbar()
        {
            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize=false, AutoSizeMode=AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Padding = new Padding(2)
            };
            foreach (var btn in new[] { btnSetupPill, btnRunPill, btnRenderPill, btnHistory, btnScreensaver, btnSettings })
            {
                btn.Height = 28;
                btn.FlatStyle = FlatStyle.Flat;
                flow.Controls.Add(btn);
            }
            btnEe.Height = 28;
            flow.Controls.Add(btnEe);
            flow.Controls.Add(new Panel { Width = 8 }); // spacer
            btnTheme.Height = 28;
            btnTheme.FlatStyle = FlatStyle.Flat;
            flow.Controls.Add(btnTheme);
            btnRestart.MinimumSize = new Size(0, 28);
            flow.Controls.Add(btnRestart);
            Control oldHeader=runStep.HeaderControls[0].Parent;
            foreach(Control c in runStep.HeaderControls){c.Anchor=AnchorStyles.Top|AnchorStyles.Left;flow.Controls.Add(c);}
            if(oldHeader!=null){oldHeader.Visible=false;oldHeader.Height=0;}
            return flow;
        }

        // ── Wire Events ──────────────────────────────────────────────────────

        private void WireEvents()
        {
            btnSetupPill.Click  += delegate(object s, EventArgs e) { ShowStep(0); };
            btnRunPill.Click    += delegate(object s, EventArgs e) { ShowStep(1); };
            btnRenderPill.Click += delegate(object s, EventArgs e) { ShowStep(2); };
            btnHistory.Click += delegate { ShowStep(4); };
            btnScreensaver.Click += delegate { ShowStep(5); };
            btnSettings.Click   += delegate(object s, EventArgs e) { ShowStep(3); };
            btnEe.Click         += delegate { LaunchEeLevel(); };
            renderStep.HistorySourceChosen += delegate { ShowStep(2); };
            btnTheme.Click      += OnToggleTheme;
            btnRestart.Click    += OnRestart;
            updateTimer.Tick    += delegate { RefreshRestartButton(); };
            Shown += delegate
            {
                RefreshRestartButton();
                updateTimer.Start();
            };

            setupStep.SettingsChanged += delegate(object s, EventArgs e)
            {
                runStep.ApplySettings(settings);
                settings.Save(dataRoot);
            };

            runStep.ProceedToRender += delegate(object s, EventArgs e)
            {
                ShowStep(2);
                renderStep.SetSourceFolder(runStep.OutputFolder);
                if (!toastShownForCurrentRun)
                {
                    toastShownForCurrentRun = true;
                    ToastComplete();
                }
            };

            runStep.OutputFolderReady += delegate(object s, string folder)
            {
                toastShownForCurrentRun = false;
            };

            renderStep.RenderComplete += delegate(object s, EventArgs e)
            {
                settings.Save(dataRoot);
            };

            bool closeAfterRun = false;
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                bool shutdown = e.CloseReason == CloseReason.WindowsShutDown;
                if (runStep.Machine.State == RunStepState.Running)
                {
                    runStep.RequestStop();
                    if (!shutdown)
                    {
                        e.Cancel = true;
                        closeAfterRun = true;
                        return;
                    }
                }
                if (!screensaverStep.TryCloseInteractive(e.CloseReason) && !shutdown)
                { e.Cancel=true; MessageBox.Show(this,"Could not save the interactive screensaver world.","Save failed"); return; }
                if (!renderStep.CancelAndWaitForExit(shutdown ? 2000 : 15000) && !shutdown)
                {
                    e.Cancel = true;
                    MessageBox.Show(this,"The render process could not be stopped before closing.","Render in progress");
                    return;
                }
                if (!restarting) PersistSettings();
                CleanupNotifyIcon();
            };
            runStep.RunEnded += delegate
            {
                if (!closeAfterRun) return;
                closeAfterRun = false;
                Close();
            };
        }

        private void PersistSettings()
        {
            preview.PersistToSettings(settings);
            settings.Save(dataRoot);
        }

        private void RevealEeLevel()
        {
            if (btnEe.Visible) return;
            btnEe.Visible = true;
            EeSoundBank.PlayCueOnce(EeCue.Unlock);
        }

        private void LaunchEeLevel()
        {
            EeSoundBank.PlayCueOnce(EeCue.Unlock);
            using (var ee = new EeLiveForm(EeLevel.DefaultSeed, EeLiveForm.DefaultFolder(), null, true))
                ee.ShowDialog(this);
        }

        private bool CanRestart
        {
            get { return runStep.Machine.State != RunStepState.Running && !renderStep.IsRendering; }
        }

        private void RefreshRestartButton()
        {
            btnRestart.Visible = Program.FindNewerBuild(AppDomain.CurrentDomain.BaseDirectory, runningBuildUtc) != null;
            btnRestart.Enabled = CanRestart;
        }

        private void OnRestart(object sender, EventArgs e)
        {
            if (!CanRestart) return;
            string latest = Program.FindNewerBuild(AppDomain.CurrentDomain.BaseDirectory, runningBuildUtc);
            if (latest == null)
            {
                btnRestart.Hide();
                return;
            }

            // Settle every close prerequisite before starting a replacement, so
            // a vetoed save or a stuck render cannot leave two panels alive.
            if (!screensaverStep.TryCloseInteractive())
            {
                MessageBox.Show(this, "Could not save the interactive screensaver world.", "Save failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (!renderStep.CancelAndWaitForExit(15000))
            {
                MessageBox.Show(this, "The render process could not be stopped.", "Restart canceled",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            try
            {
                PersistSettings();
                var info = new ProcessStartInfo(latest) { UseShellExecute = false };
                using (Process replacement = Process.Start(info))
                {
                    if (replacement == null) throw new InvalidOperationException("The updated control panel did not start.");
                }
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.Message, "Could not restart", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            restarting = true;
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) updateTimer.Dispose();
            base.Dispose(disposing);
        }

        // ── Keyboard Shortcuts ───────────────────────────────────────────────

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // suppress shortcuts when a text input is focused
            Control focused = FindFocusedControl(this);
            if (focused is TextBoxBase || focused is ComboBox || focused is NumericUpDown || focused is ListBox || focused is ListView)
                return base.ProcessCmdKey(ref msg, keyData);

            // Hidden EE entry: two distinct E presses (key repeat rejected via
            // the previous-key-state bit) reveal the Crazy Wild tile. Other
            // keys reset the sequence; reveal latches until the panel closes.
            // Once revealed, E is no longer consumed so ordinary controls keep it.
            bool keyRepeat = EeKeySequence.IsKeyRepeat(msg.LParam.ToInt64());
            if (!eeSequence.Revealed)
            {
                if (keyData == Keys.E)
                {
                    if (!keyRepeat && eeSequence.Feed(true, false)) RevealEeLevel();
                    return true;
                }
                if (!keyRepeat) eeSequence.Feed(false, false);
            }

            if (keyData == Keys.F5)
            {
                ShowStep(1);
                string folder = SetupStep.PlannedOutput(settings.Setup);
                runStep.StartRun(folder, false);
                return true;
            }
            if (keyData == Keys.F6)
            {
                runStep.RequestStop();
                return true;
            }
            if (keyData == Keys.F7)
            {
                ShowStep(2);
                renderStep.Render();
                return true;
            }
            if (keyData == Keys.F8)
            {
                ShowStep(2);
                renderStep.Play();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private static Control FindFocusedControl(Control root)
        {
            if (!root.ContainsFocus) return null;
            foreach (Control c in root.Controls)
            {
                Control found = FindFocusedControl(c);
                if (found != null) return found;
            }
            return root.Focused ? root : null;
        }

        // ── Step Navigation ──────────────────────────────────────────────────

        private void ShowStep(int step)
        {
            if (step == 1) runStep.RefreshContinuation();
            currentStep = step;
            pnlSetup.Visible  = step == 0;
            pnlRun.Visible    = step == 1;
            pnlRender.Visible = step == 2;
            pnlSettings.Visible = step == 3;
            pnlHistory.Visible = step == 4;
            pnlScreensaver.Visible = step == 5;
            if(step==5)screensaverStep.ActivateTab();else screensaverStep.DeactivateTab();
            runStep.SetHeaderActive(step==1);
            if(step==4)renderStep.RefreshHistory();
            viewport.AutoScrollPosition = Point.Empty;
            UpdatePillStyles();
        }

        private void UpdatePillStyles()
        {
            SetPillActive(btnSetupPill,  currentStep == 0);
            SetPillActive(btnRunPill,    currentStep == 1);
            SetPillActive(btnRenderPill, currentStep == 2);
            SetPillActive(btnSettings, currentStep == 3);
            SetPillActive(btnHistory, currentStep == 4);
            SetPillActive(btnScreensaver, currentStep == 5);
        }

        private void SetPillActive(Button btn, bool active)
        {
            btn.BackColor = active ? palette.Accent   : palette.Raised;
            btn.ForeColor = active ? palette.AccentInk : palette.Ink;
        }

        // ── History ──────────────────────────────────────────────────────────

        private void OnShowHistory(object sender, EventArgs e)
        {
            var entries = history.List();
            var msg = new System.Text.StringBuilder();
            msg.AppendLine("Recent runs (" + entries.Count + "):");
            foreach (var entry in entries)
            {
                string star = entry.Starred ? "★ " : "  ";
                msg.AppendLine(star + entry.StartedUtc + " | " + entry.Status
                    + " | pop=" + entry.Population + "/" + entry.Cast
                    + " | " + entry.Folder);
            }
            MessageBox.Show(msg.ToString(), "Run History", MessageBoxButtons.OK, MessageBoxIcon.None);
        }

        // ── Theme ────────────────────────────────────────────────────────────

        private void OnToggleTheme(object sender, EventArgs e)
        {
            ThemeMode next = palette.Mode == ThemeMode.Dark ? ThemeMode.Light : ThemeMode.Dark;
            palette  = ThemePalette.For(next);
            settings.Theme = next == ThemeMode.Dark ? "dark" : "light";
            settings.Save(dataRoot);
            ApplyTheme();
        }

        private void ApplyTheme()
        {
            ThemePalette.Apply(this, palette);
            setupStep.ApplyTheme(palette);
            runStep.ApplyTheme(palette);
            renderStep.ApplyTheme(palette);
            btnTheme.Text = palette.Mode == ThemeMode.Dark ? "☀ Light" : "🌙 Dark";
            UpdatePillStyles();
        }

        // ── Notify Icon / Toast ──────────────────────────────────────────────

        private void SetupNotifyIcon()
        {
            try
            {
                notifyIcon = new NotifyIcon
                {
                    Text    = "Znake Control Panel",
                    Icon    = Icon.ExtractAssociatedIcon(Application.ExecutablePath),
                    Visible = true
                };
            }
            catch (Exception)
            {
                notifyIcon = null;
            }
        }

        private void ToastComplete()
        {
            SystemSounds.Asterisk.Play();
            if (notifyIcon != null)
            {
                try
                {
                    notifyIcon.BalloonTipTitle = "Znake Run Complete";
                    notifyIcon.BalloonTipText  = "Your run has finished. Proceeding to render.";
                    notifyIcon.ShowBalloonTip(4000);
                }
                catch (Exception) { }
            }
        }

        private void CleanupNotifyIcon()
        {
            if (notifyIcon != null)
            {
                notifyIcon.Visible = false;
                notifyIcon.Dispose();
                notifyIcon = null;
            }
        }
    }

    /// <summary>
    /// Crazy Wild EE tile: procedurally drawn irregular neon serpent/vine
    /// trails over a dark ground with a readable EE label. Concealed until
    /// the hidden E-E sequence reveals it; matches panel tile height and
    /// remains fully keyboard/screen-reader reachable once visible.
    /// </summary>
    internal sealed class CrazyWildTile : Button
    {
        internal CrazyWildTile()
        {
            Text = "EE level";
            Width = 124;
            Visible = false;
            FlatStyle = FlatStyle.Flat;
            TabStop = true;
            AccessibleName = "EE level";
            AccessibleDescription = "Hidden EE level. Activate to start the fullscreen EE simulation.";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            MouseEnter += delegate { hotTile = true; Invalidate(); };
            MouseLeave += delegate { hotTile = false; Invalidate(); };
        }

        private bool hotTile;
        private bool pressedTile;

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            pressedTile = true;
            Invalidate();
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            pressedTile = false;
            Invalidate();
            base.OnMouseUp(mevent);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintTile(e.Graphics);
        }

        private void PaintTile(Graphics g)
        {
            Rectangle bounds = ClientRectangle;
            bool pressed = pressedTile;
            bool focused = Focused;
            bool hot = hotTile;

            using (var ground = new SolidBrush(Color.FromArgb(18, 4, 32)))
                g.FillRectangle(ground, bounds);
            using (var wash = new SolidBrush(Color.FromArgb(pressed ? 70 : hot ? 48 : 26, 255, 43, 214)))
                g.FillRectangle(wash, new Rectangle(bounds.X, bounds.Y + bounds.Height - 7, bounds.Width, 7));

            var trail = new Random(20261209);
            Color[] neon =
            {
                Color.FromArgb(64, 255, 140), Color.FromArgb(255, 43, 214),
                Color.FromArgb(43, 226, 255), Color.FromArgb(255, 214, 64)
            };
            for (int lane = 0; lane < 4; lane++)
            {
                using (var pen = new Pen(neon[lane], lane % 2 == 0 ? 2.4f : 1.4f))
                {
                    var points = new System.Collections.Generic.List<Point>();
                    int y = 4 + lane * 6 + (lane == 3 ? 0 : 2);
                    for (int x = 2; x <= bounds.Width - 4; x += 11)
                    {
                        points.Add(new Point(bounds.X + x, bounds.Y + y + trail.Next(-3, 4)));
                        if (lane % 2 == 0) points.Add(new Point(bounds.X + x + 5, bounds.Y + y + trail.Next(-5, 6)));
                    }
                    g.DrawLines(pen, points.ToArray());
                }
            }

            using (var border = new Pen(hot || focused ? Color.FromArgb(255, 214, 64) : Color.FromArgb(64, 255, 140), 1.6f))
                g.DrawRectangle(border, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);

            using (var font = new Font(Font, FontStyle.Bold))
            {
                string label = "EE level";
                SizeF size = g.MeasureString(label, font);
                float x = bounds.X + (bounds.Width - size.Width) / 2;
                float y = bounds.Y + (bounds.Height - size.Height) / 2 + (pressed ? 1 : 0);
                using (var shadow = new SolidBrush(Color.FromArgb(255, 43, 214)))
                    g.DrawString(label, font, shadow, x + 2, y + 2);
                using (var ink = new SolidBrush(Color.White))
                    g.DrawString(label, font, ink, x, y);
            }
            if (focused) ControlPaint.DrawFocusRectangle(g, bounds, ForeColor, BackColor);
        }
    }
}
