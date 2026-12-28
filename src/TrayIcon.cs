using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TrackmanControl
{
    /// <summary>The icon near the clock and its menu.</summary>
    sealed class TrayIcon : IDisposable
    {
        readonly NotifyIcon icon = new NotifyIcon();
        readonly ToolStripMenuItem enabled = new ToolStripMenuItem("Button changes");

        public TrayIcon(Action show, Action toggle, Action exit)
        {
            enabled.Click += delegate { toggle(); };
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Settings...", null, delegate { show(); });
            menu.Items.Add(enabled);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { exit(); });
            icon.ContextMenuStrip = menu;
            icon.Icon = Draw(32);
            icon.DoubleClick += delegate { show(); };
            icon.Visible = true;
        }

        public void Update(bool on)
        {
            enabled.Checked = on;
            icon.Text = on ? "Trackman Control" : "Trackman Control (off)";
        }

        public void Dispose()
        {
            icon.Visible = false;
            icon.Dispose();
        }

        /// <summary>A small trackball: graphite body, silver buttons, red ball.</summary>
        public static Icon Draw(int size)
        {
            using (Bitmap bmp = new Bitmap(size, size))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                using (Brush body = new SolidBrush(Color.FromArgb(0x55, 0x58, 0x69)))
                using (Brush ball = new SolidBrush(Color.FromArgb(0xC4, 0x26, 0x3C)))
                using (Brush shine = new SolidBrush(Color.FromArgb(150, Color.White)))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.ScaleTransform(size / 32f, size / 32f);
                    g.FillEllipse(body, 5, 4, 22, 28);
                    g.FillEllipse(Brushes.Gainsboro, 7, 14, 5, 10);
                    g.FillEllipse(Brushes.Gainsboro, 20, 14, 5, 10);
                    g.FillEllipse(ball, 9, 0, 14, 14);
                    g.FillEllipse(shine, 12, 2, 4, 3);
                }
                IntPtr h = bmp.GetHicon();
                try { using (Icon i = Icon.FromHandle(h)) return (Icon)i.Clone(); }
                finally { Native.DestroyIcon(h); }
            }
        }
    }
}
