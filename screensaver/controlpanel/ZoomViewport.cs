using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Znake.ControlPanel
{
    internal sealed class ZoomViewport : Panel
    {
        private readonly Control content;
        private readonly Size minimumContentSize;
        private readonly Font baseFont;
        private readonly List<ControlMetrics> baseLayout = new List<ControlMetrics>();
        private Font zoomFont;
        private int zoomPercent = AppSettings.MinUiZoomPercent;

        internal ZoomViewport(Control content, Size minimumContentSize)
        {
            this.content = content;
            this.minimumContentSize = minimumContentSize;
            AutoScroll = true;
            Dock = DockStyle.Fill;
            content.Size = minimumContentSize;
            Controls.Add(content);
            baseFont = content.Font;
            CaptureLayout(content);
            ResizeContent();
        }

        internal void ApplyZoom(int percent)
        {
            percent = AppSettings.NormalizeUiZoom(percent);
            if (percent == zoomPercent) return;
            float scale = percent / 100f;
            Font nextFont = percent == AppSettings.MinUiZoomPercent ? null :
                new Font(baseFont.FontFamily, baseFont.Size * scale, baseFont.Style, baseFont.Unit);
            Font previousFont = zoomFont;

            SuspendLayout();
            foreach (ControlMetrics metric in baseLayout) metric.Control.SuspendLayout();
            try
            {
                AutoScrollPosition = Point.Empty;
                content.Font = nextFont ?? baseFont;
                zoomFont = nextFont;
                zoomPercent = percent;
                foreach (ControlMetrics metric in baseLayout) metric.Apply(scale);
                ResizeContent();
            }
            finally
            {
                foreach (ControlMetrics metric in baseLayout) metric.Control.ResumeLayout(true);
                ResumeLayout(true);
                if (previousFont != null) previousFont.Dispose();
            }
        }

        private void CaptureLayout(Control parent)
        {
            baseLayout.Add(new ControlMetrics(parent));
            if (parent is Panel || parent is UserControl)
                foreach (Control child in parent.Controls) CaptureLayout(child);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (content != null) ResizeContent();
        }

        private void ResizeContent()
        {
            float scale = zoomPercent / 100f;
            Size minimum = ScaleSize(minimumContentSize, scale);
            AutoScrollMinSize = minimum;
            content.Size = new Size(Math.Max(minimum.Width, ClientSize.Width), Math.Max(minimum.Height, ClientSize.Height));
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && zoomFont != null)
            {
                zoomFont.Dispose();
                zoomFont = null;
            }
        }

        private static int Scaled(int value, float scale) { return (int)Math.Round(value * scale); }

        private static Size ScaleSize(Size size, float scale)
        {
            return new Size(Scaled(size.Width, scale), Scaled(size.Height, scale));
        }

        private static Padding ScalePadding(Padding padding, float scale)
        {
            return new Padding(Scaled(padding.Left, scale), Scaled(padding.Top, scale),
                Scaled(padding.Right, scale), Scaled(padding.Bottom, scale));
        }

        private sealed class ControlMetrics
        {
            internal readonly Control Control;
            private readonly Rectangle bounds;
            private readonly Size minimum, maximum;
            private readonly Padding padding, margin;

            internal ControlMetrics(Control control)
            {
                Control = control;
                bounds = control.Bounds;
                minimum = control.MinimumSize;
                maximum = control.MaximumSize;
                padding = control.Padding;
                margin = control.Margin;
            }

            internal void Apply(float scale)
            {
                Control.MinimumSize = ScaleSize(minimum, scale);
                Control.MaximumSize = ScaleSize(maximum, scale);
                Control.Padding = ScalePadding(padding, scale);
                Control.Margin = ScalePadding(margin, scale);
                Control.SetBounds(Scaled(bounds.X, scale), Scaled(bounds.Y, scale),
                    Scaled(bounds.Width, scale), Scaled(bounds.Height, scale));
            }
        }
    }
}
