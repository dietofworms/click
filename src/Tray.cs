using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Click
{
    /// <summary>The battery level as a small icon by the clock, for as long as the app is open.</summary>
    public sealed class Tray : IDisposable
    {
        private readonly NotifyIcon icon = new NotifyIcon();
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        // Each look is drawn once and kept; there are only a couple of dozen.
        private readonly Dictionary<string, Icon> icons = new Dictionary<string, Icon>();
        private bool warned;

        public Tray(Action open, Action quit)
        {
            menu.Items.Add("Open Click", null, delegate { open(); });
            menu.Items.Add("Close", null, delegate { quit(); });
            icon.ContextMenuStrip = menu;
            icon.MouseClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) open(); };
            Show(new BatteryState(), false);
            icon.Visible = true;
        }

        public void Show(BatteryState battery, bool connected)
        {
            string text = connected ? "Mouse battery: " + battery.Words() : "No mouse connected";
            if (text.Length > 63) text = text.Substring(0, 63); // Windows allows no more here
            icon.Text = text;

            string look = !connected || battery.Percent < 0 ? "?" : battery.Percent.ToString();
            string key = look + battery.Fresh;
            Icon drawn;
            if (!icons.TryGetValue(key, out drawn))
            {
                drawn = Draw(look, battery);
                icons.Add(key, drawn);
            }
            if (icon.Icon != drawn) icon.Icon = drawn;

            if (connected && battery.Fresh && battery.Low && !warned)
            {
                warned = true;
                icon.ShowBalloonTip(10000, "Mouse battery at " + battery.Percent + "%", "Plug in the cable when it suits you.", ToolTipIcon.Info);
            }
            if (battery.Percent > BatteryState.LowPercent) warned = false;
        }

        /// <summary>The level in white on a small square: blue, red when low, grey when the reading is old.</summary>
        internal static Icon Draw(string text, BatteryState battery)
        {
            int size = SystemInformation.SmallIconSize.Width;
            using (Bitmap bitmap = new Bitmap(size, size))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (Font font = Fitting(graphics, text, size))
            using (StringFormat centre = new StringFormat())
            {
                Color fill = battery.Low && battery.Fresh ? BatteryPicture.Low
                    : battery.Fresh ? Color.FromArgb(0, 103, 184) : Color.FromArgb(96, 96, 96);
                graphics.Clear(fill);
                graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                centre.Alignment = centre.LineAlignment = StringAlignment.Center;
                centre.FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                graphics.DrawString(text, font, Brushes.White, new RectangleF(-size, -size - size / 16F, size * 3, size * 3), centre);
                return Icon.FromHandle(bitmap.GetHicon());
            }
        }

        /// <summary>The largest font in which the number leaves a little edge on both sides.</summary>
        private static Font Fitting(Graphics graphics, string text, int size)
        {
            for (float height = size * 0.75F; ; height -= size / 32F)
            {
                Font font = new Font(Ui.Normal.FontFamily, height, FontStyle.Bold, GraphicsUnit.Pixel);
                float width = graphics.MeasureString(text, font, size * 9, StringFormat.GenericTypographic).Width;
                if (width <= size * 0.84F || height < size * 0.3F) return font;
                font.Dispose();
            }
        }

        public void Dispose()
        {
            icon.Visible = false;
            icon.Dispose();
            menu.Dispose();
        }
    }
}
