using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Click
{
    /// <summary>What the app knows about the battery. The mouse only reports steps of 10%.</summary>
    public sealed class BatteryState
    {
        public const int LowPercent = 20;

        /// <summary>-1 until the mouse has answered once.</summary>
        public int Percent = -1;
        public DateTime ReadAt;

        /// <summary>True while the mouse is awake and answering, so that Percent is current.</summary>
        public bool Fresh;

        public bool Low { get { return Percent >= 0 && Percent <= LowPercent; } }

        /// <summary>One line, such as "80%" or "80% when last awake, at 14:32".</summary>
        public string Words()
        {
            if (Percent < 0) return "not known yet";
            return Fresh ? Percent + "%" : Percent + "% when last awake, at " + ReadAt.ToString("t");
        }
    }

    /// <summary>A battery, drawn. Dimmed when the reading is an old one.</summary>
    public sealed class BatteryPicture : Control
    {
        private int percent = -1;
        private bool fresh;

        public BatteryPicture()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
        }

        public void Set(BatteryState battery)
        {
            percent = battery.Percent;
            fresh = battery.Fresh;
            AccessibleName = "Battery " + battery.Words();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(SystemColors.Window);
            Draw(e.Graphics, new Rectangle(0, 0, Width, Height), percent, fresh, SystemColors.WindowText);
        }

        /// <summary>The outline and the charge in one plain colour, as Windows draws its own battery; red when low.</summary>
        public static void Draw(Graphics graphics, Rectangle area, int percent, bool fresh, Color ink)
        {
            int line = Math.Max(1, area.Height / 16), knob = Math.Max(2, area.Width / 16);
            Rectangle body = new Rectangle(area.X, area.Y, area.Width - knob - 1, area.Height - 1);
            using (SolidBrush brush = new SolidBrush(ink))
            {
                graphics.FillRectangle(brush, body);
                graphics.FillRectangle(brush, body.Right, area.Y + area.Height / 3, knob, area.Height / 3);
            }
            Rectangle hollow = Rectangle.Inflate(body, -line, -line);
            graphics.FillRectangle(SystemBrushes.Window, hollow);
            if (percent < 0) return;
            Rectangle charge = Rectangle.Inflate(hollow, -Math.Max(1, line), -Math.Max(1, line));
            charge.Width = Math.Max(1, charge.Width * percent / 100);
            Color colour = percent <= BatteryState.LowPercent ? Low : fresh ? ink : SystemColors.GrayText;
            using (SolidBrush brush = new SolidBrush(colour)) graphics.FillRectangle(brush, charge);
        }

        public static readonly Color Low = Color.FromArgb(196, 43, 28);
    }

    /// <summary>The battery now, over the last two weeks, and a guess at when to charge.</summary>
    public sealed class BatteryPage : Page
    {
        private readonly BatteryHistory history;
        private readonly BatteryPicture picture;
        private readonly Label percent, when, guess, detail, trouble;
        private readonly BatteryLights lights;
        private readonly CheckBox colours;
        private readonly BatteryGraph graph;

        /// <summary>The person ticked or cleared the box for the battery colours.</summary>
        public event Action<bool> ColoursWanted;

        public BatteryPage(IEditor editor, BatteryHistory history, BatteryLights lights) : base(editor, "Battery")
        {
            this.lights = lights;
            this.history = history;
            GroupBox now = Ui.Group(this, "Now", 10, 8, 280, 112);
            picture = new BatteryPicture();
            picture.Bounds = Ui.R(16, 38, 96, 46);
            now.Controls.Add(picture);
            percent = Ui.Label(now, "", 126, 32, 146, 36);
            percent.Font = Ui.Big;
            when = Ui.Label(now, "", 128, 70, 144, 32);

            GroupBox next = Ui.Group(this, "When to charge", 300, 8, 522, 112);
            guess = Ui.Label(next, "", 14, 26, 494, 26);
            guess.Font = Ui.Heading;
            detail = Ui.Label(next, "", 14, 58, 494, 44);

            GroupBox past = Ui.Group(this, "The last two weeks", 10, 128, 812, 232);
            graph = new BatteryGraph();
            graph.Bounds = Ui.R(12, 22, 788, 200);
            past.Controls.Add(graph);

            Ui.Label(this, "The mouse reports steps of 10%, and only while it is awake. It falls asleep about 20 seconds after you stop moving it. " +
                "Levels are noted while the app is open, also when it is minimised to the clock. You get one message there when the level drops to " +
                BatteryState.LowPercent + "%.", 12, 368, 808, 36);
            colours = Ui.Check(this, "Turn the lights orange at " + BatteryLights.OrangeAt + "% and red at " + BatteryLights.RedAt +
                "%, and back to your own colour once charged", 14, 406, 600);
            colours.Checked = lights.On;
            colours.Enabled = lights.Usable;
            colours.CheckedChanged += delegate { if (ColoursWanted != null) ColoursWanted(colours.Checked); };
            trouble = Ui.Label(this, "", 32, 432, 788, 18);
        }

        public void ShowBattery(BatteryState battery, bool onCable, DateTime utcNow)
        {
            picture.Set(battery);
            percent.Text = battery.Percent < 0 ? "?" : battery.Percent + "%";
            when.Text = battery.Percent < 0 ? "Move the mouse to wake it."
                : battery.Fresh ? "Read just now" : "Asleep. Read at " + battery.ReadAt.ToString("t");

            BatteryGuess result = history.Guess(BatteryState.LowPercent);
            string line, more;
            Words(battery, onCable, result, utcNow, out line, out more);
            guess.Text = line;
            detail.Text = more;
            graph.Set(history.Readings, onCable ? null : result, utcNow);
            trouble.Text = lights.Problem != null ? lights.Problem
                : history.Problem != null ? "The history can't be kept on disk: " + history.Problem
                : lights.Showing(Editor.Mouse) ? "The lights show the battery now. Your own colour comes back at " + BatteryLights.BackAt + "%."
                : "A few small changes to the mouse per charge, at most " + BatteryLights.MostPerDay + " a day, and only while Click is open.";
        }

        /// <summary>The guess in words, no more exact than it is.</summary>
        public static void Words(BatteryState battery, bool onCable, BatteryGuess guess, DateTime utcNow, out string line, out string more)
        {
            more = guess == null ? "" : "A guess from " + (guess.FromEarlierCharge ? "the charge before this one" : "this charge so far") +
                ": about " + Math.Max(1, Math.Round(guess.PercentPerDay)) + "% a day, nights included.";
            if (onCable) line = "On the cable now";
            else if (battery.Low) line = "Now, when it suits you";
            else if (guess == null)
            {
                line = "Not known yet";
                more = "The app needs to see the level drop at least twice first.";
            }
            else
            {
                double days = (guess.LowAt - utcNow).TotalDays;
                DateTime day = guess.LowAt.ToLocalTime().Date;
                int away = (int)(day - utcNow.ToLocalTime().Date).TotalDays;
                line = days <= 0 ? "Soon" : away == 0 ? "Later today" : away == 1 ? "Around tomorrow"
                    : away <= 60 ? "Around " + day.ToString("dddd d MMMM") : "Not for months";
                more = "That's when it should reach " + BatteryState.LowPercent + "%. " + more;
            }
        }

        protected override void Fill() { }
    }

    /// <summary>The level over time as steps, with the guess dashed after now.</summary>
    public sealed class BatteryGraph : Control
    {
        private const int Days = 14;
        private static readonly TimeSpan Gap = TimeSpan.FromHours(2);

        private IList<BatteryReading> readings = new BatteryReading[0];
        private BatteryGuess guess;
        private DateTime now = DateTime.UtcNow;

        public BatteryGraph()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AccessibleName = "Battery level over the last two weeks";
        }

        public void Set(IList<BatteryReading> list, BatteryGuess next, DateTime utcNow)
        {
            readings = list;
            guess = next;
            now = utcNow;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            graphics.Clear(SystemColors.Window);
            Rectangle plot = Rectangle.FromLTRB(Ui.S(44), Ui.S(8), Width - Ui.S(10), Height - Ui.S(24));

            DateTime from = now.AddDays(-Days), to = now;
            if (guess != null && guess.LowAt > now) to = guess.LowAt < now.AddDays(7) ? guess.LowAt.AddHours(6) : now.AddDays(7);
            Func<DateTime, float> x = delegate(DateTime at) { return plot.Left + (float)((at - from).TotalHours / (to - from).TotalHours * plot.Width); };
            Func<double, float> y = delegate(double level) { return (float)(plot.Bottom - level / 100 * plot.Height); };

            bool contrast = SystemInformation.HighContrast;
            Color ink = contrast ? SystemColors.WindowText : Color.FromArgb(0, 103, 184);
            using (Pen grid = new Pen(contrast ? SystemColors.GrayText : Color.FromArgb(225, 225, 225)))
            using (SolidBrush words = new SolidBrush(contrast ? SystemColors.WindowText : Color.FromArgb(96, 96, 96)))
            using (Pen seen = new Pen(ink, Ui.S(2)))
            using (Pen unseen = new Pen(contrast ? SystemColors.GrayText : Color.FromArgb(150, 190, 222), Ui.S(2)))
            using (Pen ahead = new Pen(ink, Math.Max(1, Ui.S(1))))
            using (StringFormat right = new StringFormat())
            using (StringFormat centre = new StringFormat())
            {
                right.Alignment = StringAlignment.Far;
                right.LineAlignment = StringAlignment.Center;
                centre.Alignment = StringAlignment.Center;
                for (int level = 0; level <= 100; level += 20)
                {
                    graphics.DrawLine(grid, plot.Left, y(level), plot.Right, y(level));
                    graphics.DrawString(level + "%", Font, words, new RectangleF(0, y(level) - Ui.S(10), plot.Left - Ui.S(4), Ui.S(20)), right);
                }
                // Every day gets a line at midnight, every other one its date.
                int count = 0;
                for (DateTime day = from.ToLocalTime().Date.AddDays(1); day.ToUniversalTime() < to; day = day.AddDays(1), count++)
                {
                    float at = x(day.ToUniversalTime());
                    graphics.DrawLine(grid, at, plot.Top, at, plot.Bottom);
                    if (count % 2 == 0 && at > plot.Left + Ui.S(16) && at < plot.Right - Ui.S(16))
                        graphics.DrawString(day.ToString("d MMM"), Font, words, new RectangleF(at - Ui.S(40), plot.Bottom + Ui.S(4), Ui.S(80), Ui.S(20)), centre);
                }

                int first = readings.Count;
                while (first > 0 && readings[first - 1].At >= from) first--;
                if (first > 0) first--; // the one before shows where the line comes in
                if (first >= readings.Count)
                {
                    graphics.DrawString("Nothing noted yet", Font, words, new RectangleF(plot.X, plot.Y, plot.Width, plot.Height / 2F), centre);
                    return;
                }
                graphics.SetClip(plot);
                for (int i = first; i < readings.Count; i++)
                {
                    BatteryReading reading = readings[i];
                    bool last = i == readings.Count - 1;
                    DateTime until = last ? now : readings[i + 1].At;
                    float level = y(reading.Percent);
                    graphics.DrawLine(until - reading.At > Gap ? unseen : seen, x(reading.At), level, x(until), level);
                    if (!last && readings[i + 1].Percent != reading.Percent)
                        graphics.DrawLine(seen, x(until), level, x(until), y(readings[i + 1].Percent));
                    graphics.FillRectangle(seen.Brush, x(reading.At) - Ui.S(1), level - Ui.S(1), Ui.S(2), Ui.S(2));
                }
                graphics.ResetClip();
                if (guess == null || guess.LowAt <= now) return;
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                ahead.DashStyle = DashStyle.Dash;
                double lowest = readings[readings.Count - 1].Percent;
                double end = lowest - (lowest - BatteryState.LowPercent) * Math.Min(1, (to - now).TotalHours / (guess.LowAt - now).TotalHours);
                graphics.DrawLine(ahead, x(now), y(lowest), x(guess.LowAt < to ? guess.LowAt : to), y(end));
            }
        }
    }
}
