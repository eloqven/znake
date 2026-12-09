using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace Znake
{
    /// <summary>
    /// Live EE level: fullscreen paced native simulation on a fixed black field.
    /// No desktop sampling and no MP4 rendering. Per-tick founder telemetry is
    /// written to the run folder; the evolving environmental field is painted
    /// from the world's own sampled field (sensed tints: imprints, ecology,
    /// vine traces), then fruits, eggs and bodies.
    /// Controls: Esc/Q exit, Space pause, M mute, F toggle fullscreen.
    /// </summary>
    internal sealed class EeLiveForm : Form
    {
        private readonly EeLevel.Spec spec;
        private readonly string folder;
        private readonly long? maxTicks;
        private readonly bool startFullScreen;
        private readonly Timer timer = new Timer { Interval = 40 };
        private readonly Stopwatch clock = new Stopwatch();
        private readonly EeSoundBank sound = new EeSoundBank();
        private readonly Dictionary<EeCue, long> lastCueTick = new Dictionary<EeCue, long>();
        private StreamWriter telemetry;
        private string telemetryFailed;
        private double lastTime;
        private double pending;
        private bool shown;
        private bool paused;

        internal EeLiveForm(uint seed, string folder, long? maxTicks, bool fullScreen)
        {
            spec = EeLevel.Create(seed);
            spec.World.SampleField(spec.BlackGrid, EeLevel.Night);
            this.folder = folder;
            this.maxTicks = maxTicks;
            startFullScreen = fullScreen;

            Text = "EE level";
            DoubleBuffered = true;
            BackColor = Color.Black;
            KeyPreview = true;
            if (fullScreen)
            {
                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Maximized;
                TopMost = true;
            }
            else
            {
                FormBorderStyle = FormBorderStyle.FixedSingle;
                MaximizeBox = true;
                MinimizeBox = false;
                StartPosition = FormStartPosition.CenterScreen;
                ClientSize = new Size(EeLevel.Width * 3, EeLevel.Height * 3);
            }
            timer.Tick += delegate { Frame(); };
        }

        internal World World { get { return spec.World; } }
        internal string Folder { get { return folder; } }
        internal bool Paused { get { return paused; } }

        internal static string DefaultFolder()
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Znake", "ee-level", stamp);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            shown = true;
            try
            {
                Directory.CreateDirectory(folder);
                WriteMeta();
                telemetry = new StreamWriter(Path.Combine(folder, "telemetry.csv"), false, Encoding.UTF8);
                telemetry.WriteLine("tick,initial_length,id,present,segments,moves,energy,stress,head_x,head_y,fruit_count,vine_count,living_count");
                RecordTick();
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                telemetryFailed = error.Message;
                if (telemetry != null) { telemetry.Dispose(); telemetry = null; }
            }
            clock.Start();
            lastTime = 0;
            timer.Start();
            sound.Play(EeCue.Unlock);
            sound.StartAmbient();
            Focus();
        }

        private void WriteMeta()
        {
            var text = new StringBuilder();
            text.AppendLine("EE level live run (no MP4 rendering)");
            text.AppendLine("started_utc=" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            text.AppendLine("seed=" + spec.Seed);
            text.AppendLine("night=" + EeLevel.Night.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("grid=" + EeLevel.Width + "x" + EeLevel.Height);
            text.AppendLine("nominal_cell_pixels=" + EeLevel.CellPixels);
            text.AppendLine("nominal_output=" + (EeLevel.Width * EeLevel.CellPixels) + "x" + (EeLevel.Height * EeLevel.CellPixels));
            text.AppendLine("full_screen=" + (startFullScreen ? "true" : "false"));
            text.AppendLine("max_ticks=" + (maxTicks.HasValue ? maxTicks.Value.ToString(CultureInfo.InvariantCulture) : "unbounded"));
            text.AppendLine("genes (identical for all founders):");
            for (int i = 0; i < spec.GenomeValues.Length; i++)
                text.AppendLine(((Gene)i) + "=" + spec.GenomeValues[i].ToString("R", CultureInfo.InvariantCulture));
            text.AppendLine("founders:");
            foreach (Snake founder in spec.Founders)
                text.AppendLine(founder.Id + " len=" + founder.Body.Count + " head=" + founder.Body[0].X + "," + founder.Body[0].Y
                    + " heading=" + founder.Heading);
            text.AppendLine("vines:");
            foreach (List<Cell> cells in spec.VineCells)
                text.AppendLine(string.Join(" ", cells.Select(c => c.X + "," + c.Y)));
            File.WriteAllText(Path.Combine(folder, "meta.txt"), text.ToString(), Encoding.UTF8);
        }

        private void RecordTick()
        {
            if (telemetry == null) return;
            try { RecordTickCore(); }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                telemetryFailed = error.Message;
                telemetry.Dispose();
                telemetry = null;
            }
        }

        private void RecordTickCore()
        {
            World world = spec.World;
            for (int i = 0; i < spec.Founders.Count; i++)
            {
                Snake snake = spec.Founders[i];
                bool present = world.Snakes.Contains(snake);
                Cell head = snake.Body.Count > 0 ? snake.Body[0] : new Cell(-1, -1);
                telemetry.WriteLine(String.Join(",", new[]
                {
                    world.Ticks.ToString(CultureInfo.InvariantCulture),
                    (3 + i).ToString(CultureInfo.InvariantCulture),
                    snake.Id.ToString(CultureInfo.InvariantCulture),
                    present ? "1" : "0",
                    snake.Body.Count.ToString(CultureInfo.InvariantCulture),
                    snake.Moves.ToString(CultureInfo.InvariantCulture),
                    snake.Energy.ToString("R", CultureInfo.InvariantCulture),
                    snake.Stress.ToString("R", CultureInfo.InvariantCulture),
                    head.X.ToString(CultureInfo.InvariantCulture),
                    head.Y.ToString(CultureInfo.InvariantCulture),
                    world.Fruits.Count.ToString(CultureInfo.InvariantCulture),
                    world.Vines.Count.ToString(CultureInfo.InvariantCulture),
                    world.Snakes.Count.ToString(CultureInfo.InvariantCulture)
                }));
            }
            telemetry.Flush();
        }

        private void Frame()
        {
            if (!shown || IsDisposed) return;
            double time = clock.Elapsed.TotalSeconds;
            double elapsed = time - lastTime;
            lastTime = time;
            if (!paused)
            {
                pending += Math.Min(elapsed, World.StepSeconds * 4);
                int steps = 0;
                while (pending >= World.StepSeconds && steps < 4)
                {
                    StepOnce();
                    pending -= World.StepSeconds;
                    steps++;
                    if (IsDisposed) return;
                }
                if (pending >= World.StepSeconds) pending = 0;
            }
            Invalidate();
        }

        private void StepOnce()
        {
            World world = spec.World;
            var beforeLengths = new Dictionary<long, int>();
            foreach (Snake snake in world.Snakes) beforeLengths[snake.Id] = snake.Body.Count;
            var beforeSnakeIds = new HashSet<long>(beforeLengths.Keys);
            var beforeFruitIds = new HashSet<long>(world.Fruits.Select(f => f.Id));

            world.Step(spec.BlackGrid, EeLevel.Night);

            // Ecology.Eat stamps LastFruitTick with the pre-increment tick;
            // World.Advance increments Ticks afterwards, so compare to Ticks-1.
            bool fruitEaten = world.Snakes.Any(s => s.LastFruitTick.HasValue && s.LastFruitTick.Value == world.Ticks - 1);
            if (fruitEaten) Cue(EeCue.Fruit, 6);
            if (beforeSnakeIds.Any(id => !world.Snakes.Exists(s => s.Id == id)))
                Cue(EeCue.Death, 0);
            if (world.Snakes.Any(s =>
                beforeLengths.ContainsKey(s.Id) && s.Body.Count > beforeLengths[s.Id])) Cue(EeCue.Growth, 12);
            if (world.Fruits.Any(f => !beforeFruitIds.Contains(f.Id) && !f.Antifruit)) Cue(EeCue.Vine, 25);

            RecordTick();
            if (maxTicks.HasValue && world.Ticks >= maxTicks.Value) Close();
        }

        private void Cue(EeCue cue, long minimumIntervalTicks)
        {
            long tick = spec.World.Ticks;
            long last;
            if (lastCueTick.TryGetValue(cue, out last) && tick - last < minimumIntervalTicks) return;
            lastCueTick[cue] = tick;
            sound.Play(cue);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Q)
            {
                Close();
            }
            else if (e.KeyCode == Keys.Space)
            {
                paused = !paused;
                if (!paused && clock.IsRunning) lastTime = clock.Elapsed.TotalSeconds;
                Invalidate();
            }
            else if (e.KeyCode == Keys.M)
            {
                sound.Muted = !sound.Muted;
                if (sound.Muted) sound.StopAmbient(); else sound.StartAmbient();
                Invalidate();
            }
            else if (e.KeyCode == Keys.F)
            {
                ToggleFullScreen();
            }
        }

        private void ToggleFullScreen()
        {
            if (FormBorderStyle == FormBorderStyle.None)
            {
                FormBorderStyle = FormBorderStyle.FixedSingle;
                WindowState = FormWindowState.Normal;
                TopMost = false;
                ClientSize = new Size(EeLevel.Width * 3, EeLevel.Height * 3);
            }
            else
            {
                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Maximized;
                TopMost = true;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            World world = spec.World;
            int cell = Math.Max(1, Math.Min(ClientSize.Width / EeLevel.Width, ClientSize.Height / EeLevel.Height));
            var offset = new Point(
                (ClientSize.Width - EeLevel.Width * cell) / 2,
                (ClientSize.Height - EeLevel.Height * cell) / 2);
            Graphics graphics = e.Graphics;
            graphics.Clear(Color.Black);
            if (world.Field == null) return;

            foreach (Vine vine in world.Vines)
            {
                if (Ecology.IsActive(vine)) continue;
                foreach (VineSquare square in vine.Squares)
                {
                    Tint trace = square.ColorTrace();
                    if (trace.Alpha < 0.001) continue;
                    using (var brush = new SolidBrush(trace.Color.ToColor(trace.Alpha)))
                        graphics.FillRectangle(brush, Tile(square.Position, cell, offset));
                }
            }

            foreach (KeyValuePair<Cell, Tint> tint in world.Field.Tints(true))
            {
                if (tint.Value.Alpha < 0.001) continue;
                using (var brush = new SolidBrush(tint.Value.Color.ToColor(tint.Value.Alpha)))
                    graphics.FillRectangle(brush, Tile(tint.Key, cell, offset));
            }

            foreach (Fruit fruit in world.Fruits)
            {
                Rectangle mark = Tile(fruit.Position, cell, offset);
                int inset = Math.Max(0, cell / 4);
                mark.Inflate(-inset, -inset);
                if (mark.Width <= 0 || mark.Height <= 0) continue;
                using (var brush = new SolidBrush(fruit.Tone.ToColor(1)))
                    graphics.FillEllipse(brush, mark);
            }

            if (world.Eggs != null)
            {
                using (var brush = new SolidBrush(Color.FromArgb(230, 255, 235, 176)))
                    foreach (Egg egg in world.Eggs.Values)
                    {
                        if (!world.Contains(egg.Position)) continue;
                        Rectangle mark = Tile(egg.Position, cell, offset);
                        mark.Inflate(-cell / 4, -cell / 8);
                        if (mark.Width > 0 && mark.Height > 0) graphics.FillEllipse(brush, mark);
                    }
            }

            ScreenOverlay.DrawBodies(graphics, world, EeLevel.Night, cell, offset);
            DrawHud(graphics, cell);
        }

        private static Rectangle Tile(Cell cell, int size, Point offset)
        {
            return new Rectangle(offset.X + cell.X * size, offset.Y + cell.Y * size, size, size);
        }

        private void DrawHud(Graphics graphics, int cell)
        {
            World world = spec.World;
            int foundersAlive = spec.Founders.Count(s => world.Snakes.Contains(s));
            string[] lines =
            {
                "EE LEVEL",
                "tick " + world.Ticks + "   snakes " + world.Snakes.Count + "   founders " + foundersAlive + "/8",
                "fruit " + world.Fruits.Count + "   vines " + world.Vines.Count + (paused ? "   PAUSED" : "") + (sound.Muted ? "   MUTED" : "") + (telemetryFailed != null ? "   TELEMETRY OFF" : ""),
                "Esc/Q exit · Space pause · M mute · F fullscreen"
            };
            using (var font = new Font("Consolas", Math.Max(9, Math.Min(16, cell * 2)), FontStyle.Bold, GraphicsUnit.Pixel))
            {
                float width = 0;
                foreach (string line in lines) width = Math.Max(width, graphics.MeasureString(line, font).Width);
                float height = font.GetHeight(graphics) * lines.Length + 12;
                using (var panel = new SolidBrush(Color.FromArgb(170, 6, 10, 18)))
                    graphics.FillRectangle(panel, 12, 12, width + 20, height);
                using (var brush = new SolidBrush(Color.FromArgb(235, 190, 242, 255)))
                    for (int i = 0; i < lines.Length; i++)
                        graphics.DrawString(lines[i], font, brush, 22, 18 + i * (font.GetHeight(graphics) + 1));
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Stop();
                timer.Dispose();
                clock.Stop();
                if (telemetry != null)
                {
                    telemetry.Flush();
                    telemetry.Dispose();
                    telemetry = null;
                }
                sound.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
