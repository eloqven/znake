using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Znake.ControlPanel
{
    /// <summary>
    /// Step 1 — setup: background, dimensions, cast, seed, duration, preset sidebar.
    /// </summary>
    internal sealed class SetupStep : UserControl
    {
        private const string CpuRunInstruction = "Choose CPU to run a simulation.";
        private AppSettings settings;
        private readonly PresetStore presets;
        private bool suppressEvents;
        private Process diagnosticProcess;
        private RenderJob diagnosticJob;

        // ── controls ─────────────────────────────────────────────────────────
        private readonly TextBox txtBackground   = new TextBox { ReadOnly = false };
        private readonly Button  btnBrowseBg     = new Button  { Text = "...", Width = 28 };
        private readonly Label   lblDims         = new Label   { Text = "", AutoSize = true, Tag = "muted" };
        private readonly ComboBox cmbZoom        = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 70 };
        private readonly NumericUpDown nudCast   = new NumericUpDown { Minimum = 1, Maximum = 9999, DecimalPlaces = 0 };
        private readonly NumericUpDown nudSeed   = new NumericUpDown { Minimum = 0, Maximum = uint.MaxValue, DecimalPlaces = 0 };
        private readonly Button  btnRandomSeed   = new Button  { Text = "🎲", Width = 36 };
        private readonly TextBox txtSavedSnake   = new TextBox { ReadOnly = false };
        private readonly Button  btnBrowseSnake  = new Button  { Text = "...", Width = 28 };
        private readonly NumericUpDown nudDuration = new NumericUpDown { Minimum = 0, Maximum = 86400 * 7, DecimalPlaces = 0 };
        private readonly NumericUpDown nudSnapshot = new NumericUpDown { Minimum = 1, Maximum = int.MaxValue, DecimalPlaces = 0, Increment = 1 };
        private readonly NumericUpDown nudPace    = new NumericUpDown { Minimum = 0, Maximum = 1000, DecimalPlaces = 1, Increment = 0.1m };
        private readonly ComboBox cmbSpawn       = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };
        private readonly ComboBox cmbDevice = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 325 };
        private readonly CheckBox chkBrowserBerryAi = new CheckBox { Text = "Original Berry AI", AutoSize = true };
        private readonly CheckBox chkWrapEdges = new CheckBox { Text = "Wrap edges", AutoSize = true, Checked = true };
        private readonly CheckBox chkPreferBerryColors = new CheckBox { Text = "Prefer berry colors", AutoSize = true };
        private readonly CheckBox chkLifelongBond = new CheckBox { Text = "Lifelong family bond", AutoSize = true };
        private readonly CheckBox chkFallingDamage = new CheckBox { Text = "Falling damage", AutoSize = true };
        private readonly CheckBox chkFlashFallLanding = new CheckBox { Text = "Flash fall landing", AutoSize = true };
        private readonly CheckBox chkVineRegeneration = new CheckBox { Text = "Vine regeneration (experimental)", AutoSize = true };
        private readonly CheckBox chkIgnoreFullMoon = new CheckBox { Text = "Ignore full-moon incubation", AutoSize = true };
        private readonly TextBox txtVineShrinkRate = new TextBox { Text = "1", Width = 100 };
        private readonly TextBox txtOutputRoot   = new TextBox { ReadOnly = false };
        private readonly Button  btnBrowseOut    = new Button  { Text = "...", Width = 28 };
        private readonly RichTextBox txtCliPreview = new RichTextBox { ReadOnly = true, Multiline = true, WordWrap = true, ScrollBars = RichTextBoxScrollBars.None, DetectUrls = false, Height = 56, Anchor = AnchorStyles.Left | AnchorStyles.Right };
        private readonly Button btnCopyCommand = new Button { Text = "Copy Command", AutoSize = true };
        private ThemePalette currentPalette;
        private readonly Button  btnDryRun        = new Button  { Text = "Dry Run" };
        private readonly Label   lblDryResult     = new Label   { Text = "", AutoSize = true };
        private readonly TextBox txtGpuReport = new TextBox
        {
            AccessibleName = "GPU probe report", ReadOnly = true, Multiline = true, Height = 112,
            ScrollBars = ScrollBars.Vertical, Anchor = AnchorStyles.Left | AnchorStyles.Right, Visible = false
        };

        // preset sidebar
        private readonly ListBox lstPresets       = new ListBox { Width = 160 };
        private readonly TextBox txtPresetName    = new TextBox { Width = 120 };
        private readonly Button  btnPresetSave    = new Button  { Text = "Save" };
        private readonly Button  btnPresetRename  = new Button  { Text = "Rename" };
        private readonly Button  btnPresetDelete  = new Button  { Text = "Delete" };
        private readonly Button  btnPresetLoad    = new Button  { Text = "Load" };

        public event EventHandler SettingsChanged;

        public SetupStep(AppSettings settings, PresetStore presets)
        {
            this.settings = settings;
            this.presets  = presets;
            Build();
            LoadFromSettings();
        }

        // ── Public API ───────────────────────────────────────────────────────

        public void ApplyTheme(ThemePalette palette)
        {
            currentPalette = palette;
            ThemePalette.Apply(this, palette);
            ColorCommand();
        }

        public string ResolveOutputFolder()
        {
            return ResolveOutputFolder(settings.Setup.OutputRoot, settings.Setup.Seed, DateTime.Now);
        }

        private static string plannedFolder, plannedRoot;
        private static uint plannedSeed;
        internal static string PlannedOutput(SetupConfig cfg)
        {
            string root = String.IsNullOrWhiteSpace(cfg.OutputRoot) ? SetupConfig.CreateDefault().OutputRoot : cfg.OutputRoot;
            root = Path.GetFullPath(root);
            if (plannedFolder == null || plannedRoot != root || plannedSeed != cfg.Seed || Directory.Exists(plannedFolder))
            {
                plannedRoot = root; plannedSeed = cfg.Seed;
                plannedFolder = ResolveOutputFolder(root, cfg.Seed, DateTime.Now);
            }
            return plannedFolder;
        }
        internal static string PlannedStop(string folder) { return Path.Combine(folder, "stop.signal"); }
        internal static string PowerShellCommand(string exe, string args)
        {
            var command = new StringBuilder("& '" + exe.Replace("'", "''") + "'");
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(args, "\"([^\"]*)\"|([^\\s]+)"))
            {
                string token = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                command.Append(" '" + token.Replace("'", "''") + "'");
            }
            return command.ToString();
        }

        public static string ResolveOutputFolder(string root, uint seed, DateTime now)
        {
            if (String.IsNullOrWhiteSpace(root)) root = SetupConfig.CreateDefault().OutputRoot;
            string stamp = now.ToString("yyyyMMdd-HHmm", System.Globalization.CultureInfo.InvariantCulture);
            string baseName = "seed-" + seed + "-" + stamp;
            string candidate = Path.Combine(root, baseName);
            if (!Directory.Exists(candidate)) return candidate;
            for (int suffix = 2; suffix <= 999; suffix++)
            {
                string alt = candidate + "-" + suffix;
                if (!Directory.Exists(alt)) return alt;
            }
            return candidate + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
        }

        public string BuildRunnerArgs(string outputFolder, string stopFilePath)
        {
            return BuildRunnerArgs(settings.Setup, outputFolder, stopFilePath, false, false);
        }

        internal static string BuildRunnerArgs(SetupConfig cfg, string outputFolder, string stopFilePath,
            bool resume, bool validateOnly, string sourceFolder = null, string replacementBackground = null)
        {
            var sb = new StringBuilder();
            if (validateOnly) sb.Append("--validate-only ");
            if (sourceFolder == null)
            {
                sb.Append("--cast " + cfg.Cast);
                sb.Append(" --seed " + cfg.Seed);
                sb.Append(" --square " + cfg.Square);
            }
            else sb.Append("--continue-from \"" + sourceFolder + "\"");
            if (cfg.DurationSeconds == 0) sb.Append(" --until-extinction");
            else sb.Append(" --seconds " + cfg.DurationSeconds.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
            sb.Append(" --per-tick");
            sb.Append(cfg.SimulationDevice == "gpu" ? " --simulation-device gpu" : " --simulation-device cpu");
            if (cfg.Pace > 0)
                sb.Append(" --pace " + cfg.Pace.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
            if (sourceFolder == null) sb.Append(" --spawn " + cfg.SpawnMode);
            if (!resume && cfg.BrowserBerryRules != null) sb.Append(cfg.BrowserBerryRules.Arguments);
            if (!resume && cfg.FallingDamage) sb.Append(" --falling-damage");
            if (!resume && cfg.FlashFallLanding) sb.Append(" --flash-fall-landing");
            if (!resume && cfg.VineRegeneration) sb.Append(" --vine-regeneration");
            if (!resume && cfg.IgnoreFullMoonIncubation) sb.Append(" --ignore-full-moon-incubation");
            if (cfg.VineShrinkRate != 1.0 || (sourceFolder != null && !resume))
                sb.Append(" --vine-shrink-rate " + cfg.VineShrinkRate.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            if (sourceFolder == null && !String.IsNullOrWhiteSpace(cfg.SavedSnakePath))
                sb.Append(" --saved-snake \"" + cfg.SavedSnakePath + "\"");
            string background = sourceFolder == null ? cfg.BackgroundPath : replacementBackground;
            if (!resume && !String.IsNullOrWhiteSpace(background))
                sb.Append(" --background \"" + background + "\"");
            if (!String.IsNullOrWhiteSpace(outputFolder))
                sb.Append(" --folder \"" + outputFolder + "\"");
            if (!String.IsNullOrWhiteSpace(stopFilePath))
                sb.Append(" --stop-file \"" + stopFilePath + "\"");
            sb.Append(" --no-replay");
            if (resume) sb.Append(" --resume");
            return sb.ToString();
        }

        internal static string BuildDiagnosticArgs(SetupConfig cfg)
        {
            return cfg.SimulationDevice == "gpu" ? "--probe-gpu" : BuildRunnerArgs(cfg, null, null, false, true);
        }

        // ── Build UI ─────────────────────────────────────────────────────────

        private void Build()
        {
            cmbZoom.Items.AddRange(new object[] { 5, 8, 13, 21, 34, 55 });
            cmbZoom.SelectedIndex = 1;
            cmbSpawn.Items.AddRange(new object[] { "edge", "random" });
            cmbSpawn.SelectedIndex = 0;
            nudSnapshot.Value = 5;

            var main = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                Margin = Padding.Empty,
                Padding = new Padding(4)
            };
            main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            main.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var form = BuildFormPanel();
            var sidebar = BuildSidebarPanel();
            main.Controls.Add(form, 0, 0);
            main.Controls.Add(sidebar, 1, 0);
            Controls.Add(main);

            WireFormEvents();
            WirePresetEvents();
        }

        private Panel BuildFormPanel()
        {
            var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 8, 0) };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                AutoSize = false,
                Padding = Padding.Empty,
                Margin = Padding.Empty
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            layout.Dock = DockStyle.Top; layout.AutoSize = true; layout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            layout.ColumnCount = 4; layout.ColumnStyles.Clear();
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            int row = 0;
            PanelLayout.Full(layout,row++,"Background:","paths",PanelLayout.PathRow(txtBackground,btnBrowseBg));
            PanelLayout.Full(layout,row++,"Dimensions:","system",lblDims);
            PanelLayout.Pair(layout,row,0,"Zoom (px/cell):","system",cmbZoom,false);
            PanelLayout.Pair(layout,row++,2,"Cast:","population",nudCast,false);
            nudSeed.Width=110;
            PanelLayout.Pair(layout,row,0,"Seed:","population",BuildInlineRow(nudSeed,btnRandomSeed),false);
            PanelLayout.Pair(layout,row++,2,"Duration (s; 0=extinction):","timing",nudDuration,false);
            PanelLayout.Pair(layout,row,0,"Preview refresh (ticks):","timing",nudSnapshot,false);
            PanelLayout.Pair(layout,row++,2,"Pace (0=max):","timing",nudPace,false);
            PanelLayout.Full(layout,row++,"Saved snake:","paths",PanelLayout.PathRow(txtSavedSnake,btnBrowseSnake));
            cmbDevice.Items.AddRange(new object[] { "CPU", Znake.Headless.SimulationProbe.DefaultAdapter + " (probe only)" });
            PanelLayout.Full(layout,row++,"Simulation device:","system",cmbDevice);
            PanelLayout.Pair(layout,row,0,"Spawn:","population",cmbSpawn,false);
            PanelLayout.Pair(layout,row++,2,"Vine shrink rate:","ecology",txtVineShrinkRate,false);
            PanelLayout.Full(layout,row++,"Ecology:","ecology",BuildInlineRow(chkVineRegeneration,chkIgnoreFullMoon));
            PanelLayout.Full(layout,row++,"Steering:","gameplay",BuildInlineRow(chkBrowserBerryAi,chkWrapEdges,chkPreferBerryColors));
            PanelLayout.Full(layout,row++,"Gameplay:","gameplay",BuildInlineRow(chkLifelongBond,chkFallingDamage,chkFlashFallLanding));
            PanelLayout.Full(layout,row++,"Output root:","paths",PanelLayout.PathRow(txtOutputRoot,btnBrowseOut));
            PanelLayout.Wrap(txtCliPreview);
            PanelLayout.Full(layout,row++,"CLI preview:","system",txtCliPreview);
            PanelLayout.Full(layout,row++,"","system",BuildInlineRow(btnDryRun,btnCopyCommand,lblDryResult));
            PanelLayout.Full(layout,row++,"","system",txtGpuReport);
            panel.AutoScroll=true;

            panel.Controls.Add(layout);
            return panel;
        }

        private Panel BuildSidebarPanel()
        {
            var panel = new Panel { Width = 180, Dock = DockStyle.Right, Tag = "raised" };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                Padding = new Padding(4)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // label
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // list
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // name box
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // save/rename
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // load/delete

            layout.Controls.Add(new Label { Text = "Presets", AutoSize = true, Tag = "accent" }, 0, 0);
            lstPresets.Dock = DockStyle.Fill;
            layout.Controls.Add(lstPresets, 0, 1);
            txtPresetName.Dock = DockStyle.Fill;
            layout.Controls.Add(txtPresetName, 0, 2);

            var row3 = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
            row3.Controls.Add(btnPresetSave);
            row3.Controls.Add(btnPresetRename);
            layout.Controls.Add(row3, 0, 3);

            var row4 = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
            row4.Controls.Add(btnPresetLoad);
            btnPresetDelete.Tag = "danger";
            row4.Controls.Add(btnPresetDelete);
            layout.Controls.Add(row4, 0, 4);

            panel.Controls.Add(layout);
            return panel;
        }

        private static void AddRow(TableLayoutPanel layout, int row, string labelText, Control control)
        {
            while (layout.RowStyles.Count <= row) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var label = new Label { Text = labelText, AutoSize = true, Anchor = AnchorStyles.Right };
            layout.Controls.Add(label, 0, row);
            control.Dock = DockStyle.Fill;
            layout.Controls.Add(control, 1, row);
        }

        private static Panel BuildInlineRow(params Control[] controls)
        {
            var p = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            foreach (var c in controls) p.Controls.Add(c);
            return p;
        }

        // ── Wire Events ──────────────────────────────────────────────────────

        private void WireFormEvents()
        {
            btnBrowseBg.Click    += OnBrowseBackground;
            btnBrowseSnake.Click += OnBrowseSavedSnake;
            btnBrowseOut.Click   += OnBrowseOutputRoot;
            btnRandomSeed.Click  += OnRandomSeed;
            btnDryRun.Click      += OnDryRun;
            btnCopyCommand.Click += delegate { RefreshCliPreview(); if(!btnCopyCommand.Enabled)return; try { Clipboard.SetText(txtCliPreview.Text); lblDryResult.Text = "Command copied."; } catch (Exception ex) { lblDryResult.Text = ex.Message; } };
            chkBrowserBerryAi.CheckedChanged += delegate(object sender, EventArgs args)
            {
                UpdateBerryOptions();
                OnFormValueChanged(sender, args);
            };
            chkWrapEdges.CheckedChanged += OnFormValueChanged;
            chkPreferBerryColors.CheckedChanged += OnFormValueChanged;
            chkLifelongBond.CheckedChanged += OnFormValueChanged;
            chkFallingDamage.CheckedChanged += OnFormValueChanged;
            chkFlashFallLanding.CheckedChanged += OnFormValueChanged;
            txtVineShrinkRate.TextChanged += OnFormValueChanged;
            chkVineRegeneration.CheckedChanged += OnFormValueChanged;
            chkIgnoreFullMoon.CheckedChanged += OnFormValueChanged;
            cmbDevice.SelectedIndexChanged += OnFormValueChanged;

            txtBackground.TextChanged   += OnFormValueChanged;
            cmbZoom.SelectedIndexChanged += OnFormValueChanged;
            nudCast.ValueChanged    += OnFormValueChanged;
            nudSeed.ValueChanged    += OnFormValueChanged;
            txtSavedSnake.TextChanged   += OnFormValueChanged;
            nudDuration.ValueChanged    += OnFormValueChanged;
            nudSnapshot.ValueChanged    += OnFormValueChanged;
            nudPace.ValueChanged    += OnFormValueChanged;
            cmbSpawn.SelectedIndexChanged += OnFormValueChanged;
            txtOutputRoot.TextChanged    += OnFormValueChanged;
        }

        private void WirePresetEvents()
        {
            lstPresets.SelectedIndexChanged += OnPresetSelected;
            btnPresetLoad.Click   += OnPresetLoad;
            btnPresetSave.Click   += OnPresetSave;
            btnPresetRename.Click += OnPresetRename;
            btnPresetDelete.Click += OnPresetDelete;
        }

        // ── Event Handlers ───────────────────────────────────────────────────

        private void OnFormValueChanged(object sender, EventArgs e)
        {
            if (suppressEvents) return;
            PersistToSettings();
            RefreshCliPreview();
            if (SettingsChanged != null) SettingsChanged(this, EventArgs.Empty);
        }

        private void OnBrowseBackground(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog { Title = "Select background image", Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp|All files|*.*" })
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    txtBackground.Text = dlg.FileName;
                    RefreshDimensions(dlg.FileName);
                }
            }
        }

        private void OnBrowseSavedSnake(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog { Title = "Select saved-snake file", Filter = "JSON|*.json|All files|*.*" })
                if (dlg.ShowDialog() == DialogResult.OK)
                    txtSavedSnake.Text = dlg.FileName;
        }

        private void OnBrowseOutputRoot(object sender, EventArgs e)
        {
            using (var dlg = new FolderBrowserDialog { Description = "Select output root folder" })
                if (dlg.ShowDialog() == DialogResult.OK)
                    txtOutputRoot.Text = dlg.SelectedPath;
        }

        private void OnRandomSeed(object sender, EventArgs e)
        {
            var rng = new Random();
            nudSeed.Value = (decimal)(uint)rng.Next(0, int.MaxValue);
        }

        private async void OnDryRun(object sender, EventArgs e)
        {
            PersistToSettings();
            bool probeGpu = settings.Setup.SimulationDevice == "gpu";
            string args = BuildDiagnosticArgs(settings.Setup);
            lblDryResult.Text = probeGpu ? "Probing GPU…" : "Running…";
            lblDryResult.ForeColor = currentPalette == null ? Color.Gray : currentPalette.Muted;
            btnDryRun.Enabled = false;
            txtGpuReport.Hide();

            try
            {
                var start = new ProcessStartInfo(settings.ResolveRunnerExe(), args)
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                RenderJob job = RenderJob.Create();
                diagnosticJob = job;
                using (var proc = Process.Start(start))
                {
                    diagnosticProcess = proc;
                    if (job != null) job.TryAssign(proc);
                    var error = proc.StandardError.ReadToEndAsync();
                    var output = probeGpu ? proc.StandardOutput.ReadToEndAsync() : null;
                    Task readOutput = (Task)output ?? proc.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
                    await Task.WhenAll(readOutput, error);
                    await Task.Run(() => proc.WaitForExit());
                    if (!IsDisposed && args == BuildDiagnosticArgs(settings.Setup))
                    {
                        bool passed = proc.ExitCode == 0;
                        string detail = passed ? null : error.Result.Trim();
                        if (passed && probeGpu)
                        {
                            string report = output.Result.Trim();
                            passed = report.Length > 0;
                            detail = passed
                                ? "Hardware probe passed. " + CpuRunInstruction
                                : "The runner returned an empty GPU probe report.";
                            txtGpuReport.Text = report.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
                            txtGpuReport.Visible = passed;
                        }
                        SetDryResult(passed, detail);
                    }
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed && args == BuildDiagnosticArgs(settings.Setup))
                    SetDryResult(false, ex.Message);
            }
            finally
            {
                diagnosticProcess = null;
                RenderJob job = diagnosticJob;
                diagnosticJob = null;
                if (job != null) job.Dispose();
                if (!IsDisposed) btnDryRun.Enabled = true;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Process proc = diagnosticProcess;
                diagnosticProcess = null;
                RenderJob job = diagnosticJob;
                diagnosticJob = null;
                if (job != null) job.TryTerminate();
                if (job != null) job.Dispose();
                if (proc != null)
                {
                    try { if (!proc.HasExited) proc.Kill(); }
                    catch (Exception) { }
                }
            }
            base.Dispose(disposing);
        }

        private void SetDryResult(bool ok, string detail)
        {
            if (ok)
            {
                lblDryResult.Text = String.IsNullOrEmpty(detail) ? "✓ PASS" : detail;
                lblDryResult.ForeColor = Color.FromArgb(32, 160, 96);
            }
            else
            {
                lblDryResult.Text = "✗ FAIL: " + (String.IsNullOrEmpty(detail) ? "exit code non-zero" : detail);
                lblDryResult.ForeColor = Color.FromArgb(220, 80, 80);
            }
        }

        // ── Preset Event Handlers ────────────────────────────────────────────

        private void OnPresetSelected(object sender, EventArgs e)
        {
            // only update name textbox
            var item = lstPresets.SelectedItem as PresetEntry;
            if (item != null) txtPresetName.Text = item.Name;
        }

        private void OnPresetLoad(object sender, EventArgs e)
        {
            var item = lstPresets.SelectedItem as PresetEntry;
            if (item == null || item.Setup == null) return;
            settings.Setup = item.Setup.Clone();
            settings.Setup.NormalizeDefaults();
            if (!String.IsNullOrWhiteSpace(settings.Setup.BackgroundPath))
                settings.Setup.BackgroundSelectedUtc = DateTime.UtcNow.ToString("o");
            LoadFromSettings();
            if (SettingsChanged != null) SettingsChanged(this, EventArgs.Empty);
        }

        private void OnPresetSave(object sender, EventArgs e)
        {
            string name = txtPresetName.Text.Trim();
            if (String.IsNullOrEmpty(name)) { MessageBox.Show("Enter a preset name.", "Save Preset"); return; }
            PersistToSettings();
            if (presets.Contains(name))
            {
                if (MessageBox.Show("Overwrite preset '" + name + "'?", "Save Preset",
                    MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            }
            presets.Save(name, settings.Setup);
            RefreshPresetList(name);
        }

        private void OnPresetRename(object sender, EventArgs e)
        {
            var item = lstPresets.SelectedItem as PresetEntry;
            if (item == null) return;
            string to = txtPresetName.Text.Trim();
            if (String.IsNullOrEmpty(to)) return;
            if (!presets.Rename(item.Name, to))
                MessageBox.Show("Rename failed — name may already exist.", "Rename Preset");
            RefreshPresetList(to);
        }

        private void OnPresetDelete(object sender, EventArgs e)
        {
            var item = lstPresets.SelectedItem as PresetEntry;
            if (item == null) return;
            if (MessageBox.Show("Delete preset '" + item.Name + "'?", "Delete Preset",
                MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            presets.Delete(item.Name);
            RefreshPresetList(null);
        }

        // ── Helpers ──────────────────────────────────────────────────────────

        private void LoadFromSettings()
        {
            suppressEvents = true;
            try
            {
                SetupConfig cfg = settings.Setup;
                txtBackground.Text  = cfg.BackgroundPath ?? "";
                RefreshDimensions(cfg.BackgroundPath);
                SelectZoom(cfg.Square);
                nudCast.Value       = cfg.Cast;
                nudSeed.Value       = cfg.Seed;
                txtSavedSnake.Text  = cfg.SavedSnakePath ?? "";
                nudDuration.Value   = (decimal)cfg.DurationSeconds;
                nudSnapshot.Value   = cfg.PreviewRefreshTicks;
                nudPace.Value       = (decimal)cfg.Pace;
                cmbDevice.SelectedIndex = cfg.SimulationDevice == "gpu" ? 1 : 0;
                SelectSpawn(cfg.SpawnMode);
                chkBrowserBerryAi.Checked = cfg.BrowserBerryRules != null;
                chkWrapEdges.Checked = cfg.BrowserBerryRules == null || !cfg.BrowserBerryRules.Walls;
                chkPreferBerryColors.Checked = cfg.BrowserBerryRules != null && cfg.BrowserBerryRules.PreferBerryColors;
                chkLifelongBond.Checked = cfg.BrowserBerryRules != null && cfg.BrowserBerryRules.LifelongBond;
                chkFallingDamage.Checked = cfg.FallingDamage;
                chkFlashFallLanding.Checked = cfg.FlashFallLanding;
                txtVineShrinkRate.Text = cfg.VineShrinkRate.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                chkVineRegeneration.Checked = cfg.VineRegeneration;
                chkIgnoreFullMoon.Checked = cfg.IgnoreFullMoonIncubation;
                UpdateBerryOptions();
                txtOutputRoot.Text  = cfg.OutputRoot ?? "";
                RefreshPresetList(null);
                RefreshCliPreview();
            }
            finally
            {
                suppressEvents = false;
            }
        }

        private void PersistToSettings()
        {
            SetupConfig cfg = settings.Setup;
            string background = txtBackground.Text.Trim();
            if (!String.Equals(background, cfg.BackgroundPath, StringComparison.OrdinalIgnoreCase))
                cfg.BackgroundSelectedUtc = DateTime.UtcNow.ToString("o");
            cfg.BackgroundPath = background;
            cfg.Square          = cmbZoom.SelectedItem is int ? (int)cmbZoom.SelectedItem : 8;
            cfg.Cast            = (int)nudCast.Value;
            cfg.Seed            = (uint)nudSeed.Value;
            cfg.SavedSnakePath  = txtSavedSnake.Text.Trim();
            cfg.DurationSeconds = (double)nudDuration.Value;
            cfg.PreviewRefreshTicks = (int)nudSnapshot.Value;
            cfg.Pace            = (double)nudPace.Value;
            cfg.SimulationDevice = cmbDevice.SelectedIndex == 1 ? "gpu" : "cpu";
            cfg.SpawnMode       = cmbSpawn.SelectedItem != null ? cmbSpawn.SelectedItem.ToString() : "edge";
            cfg.BrowserBerryRules = chkBrowserBerryAi.Checked ? new BrowserBerryOptions
            {
                Walls = !chkWrapEdges.Checked,
                PreferBerryColors = chkPreferBerryColors.Checked,
                LifelongBond = chkLifelongBond.Checked
            } : null;
            cfg.FallingDamage = chkFallingDamage.Checked;
            cfg.FlashFallLanding = chkFlashFallLanding.Checked;
            double vineShrinkRate;
            if (Double.TryParse(txtVineShrinkRate.Text.Trim(),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out vineShrinkRate) &&
                !Double.IsNaN(vineShrinkRate) && !Double.IsInfinity(vineShrinkRate) && vineShrinkRate >= 0)
                cfg.VineShrinkRate = vineShrinkRate;
            cfg.VineRegeneration = chkVineRegeneration.Checked;
            cfg.IgnoreFullMoonIncubation = chkIgnoreFullMoon.Checked;
            cfg.OutputRoot      = txtOutputRoot.Text.Trim();
        }

        private void UpdateBerryOptions()
        {
            chkWrapEdges.Enabled = chkBrowserBerryAi.Checked;
            chkPreferBerryColors.Enabled = chkBrowserBerryAi.Checked;
            chkLifelongBond.Enabled = chkBrowserBerryAi.Checked;
        }

        private void RefreshCliPreview()
        {
            bool probeGpu = settings.Setup.SimulationDevice == "gpu";
            try
            {
                string folder = PlannedOutput(settings.Setup);
                string args = probeGpu ? BuildDiagnosticArgs(settings.Setup) : BuildRunnerArgs(folder, PlannedStop(folder));
                txtCliPreview.Text = PowerShellCommand(settings.ResolveRunnerExe(), args);
                btnCopyCommand.Enabled = true;
            }
            catch (Exception ex) { txtCliPreview.Text = "Invalid output path: " + ex.Message; btnCopyCommand.Enabled = false; }
            ColorCommand();
            PanelLayout.FitText(txtCliPreview);
            btnDryRun.Text = probeGpu ? "Probe GPU" : "Dry Run";
            lblDryResult.Text = probeGpu ? CpuRunInstruction : "";
            lblDryResult.ForeColor = currentPalette == null ? Color.Gray : currentPalette.Muted;
            txtGpuReport.Hide();
        }

        private void ColorCommand()
        {
            if (currentPalette == null) return;
            txtCliPreview.SelectAll(); txtCliPreview.SelectionColor = currentPalette.Ink;
            var matches = System.Text.RegularExpressions.Regex.Matches(txtCliPreview.Text, @"'(--[a-z-]+)'(?: '(?!-)[^']*')?");
            foreach (System.Text.RegularExpressions.Match m in matches)
            {
                txtCliPreview.Select(m.Index, m.Length);
                txtCliPreview.SelectionColor = PanelLayout.ParameterColor(currentPalette, PanelLayout.FlagGroup(m.Groups[1].Value));
            }
            txtCliPreview.Select(0,0);
        }

        private void RefreshDimensions(string path)
        {
            lblDims.Text = "";
            if (String.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var bmp = new System.Drawing.Bitmap(fs))
                    lblDims.Text = bmp.Width + "×" + bmp.Height;
            }
            catch (Exception) { }
        }

        private void SelectZoom(int square)
        {
            for (int i = 0; i < cmbZoom.Items.Count; i++)
                if (cmbZoom.Items[i] is int && (int)cmbZoom.Items[i] == square)
                { cmbZoom.SelectedIndex = i; return; }
            cmbZoom.SelectedIndex = 1;
        }

        private void SelectSpawn(string mode)
        {
            for (int i = 0; i < cmbSpawn.Items.Count; i++)
                if (String.Equals(cmbSpawn.Items[i].ToString(), mode, StringComparison.OrdinalIgnoreCase))
                { cmbSpawn.SelectedIndex = i; return; }
            cmbSpawn.SelectedIndex = 0;
        }

        private void RefreshPresetList(string selectName)
        {
            lstPresets.Items.Clear();
            foreach (var entry in presets.List())
                lstPresets.Items.Add(entry);
            lstPresets.DisplayMember = "Name";
            if (selectName != null)
                for (int i = 0; i < lstPresets.Items.Count; i++)
                {
                    var item = lstPresets.Items[i] as PresetEntry;
                    if (item != null && String.Equals(item.Name, selectName, StringComparison.OrdinalIgnoreCase))
                    { lstPresets.SelectedIndex = i; break; }
                }
        }
    }
}
