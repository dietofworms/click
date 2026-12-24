using System;
using System.Collections.Generic;
using System.Drawing;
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

    /// <summary>DPI levels, polling rate, and the battery.</summary>
    public sealed class DpiPage : Page
    {
        private readonly NumericUpDown[] numbers = new NumericUpDown[MouseImage.DpiLevels];
        private readonly Slider[] sliders = new Slider[MouseImage.DpiLevels];
        private readonly RadioButton[] rates = new RadioButton[MouseImage.PollingRates.Length];
        private readonly BatteryPicture picture;
        private readonly Label percent, when;

        public DpiPage(IEditor editor) : base(editor, "DPI and battery")
        {
            GroupBox levels = Ui.Group(this, "DPI levels", 10, 8, 522, 322);
            Ui.Label(levels, "The buttons behind the wheel step through these.", 14, 24, 490, 18);
            for (int i = 0; i < numbers.Length; i++)
            {
                int level = i;
                int y = 58 + i * 50;
                Ui.Label(levels, "Level " + (i + 1) + ":", 14, y + 4, 60, 18);
                sliders[i] = Ui.Slider(levels, Stops(), 76, y, 340, delegate(int value) { SetDpi(level, value); });
                sliders[i].AccessibleName = "DPI level " + (i + 1);
                NumericUpDown number = Ui.Number(levels, 424, y + 1, 84, Dpi.Min, Dpi.Max, Dpi.Step);
                number.AccessibleName = "DPI level " + (i + 1);
                number.ValueChanged += delegate
                {
                    if (!Filling) SetDpi(level, (int)Math.Round(number.Value / Dpi.Step) * Dpi.Step);
                };
                numbers[i] = number;
            }

            GroupBox polling = Ui.Group(this, "Polling rate", 10, 338, 522, 116);
            Ui.Label(polling, "How often the mouse reports to the PC. Lower rates save battery.", 14, 24, 490, 18);
            for (int i = 0; i < rates.Length; i++)
            {
                int rate = MouseImage.PollingRates[i];
                rates[i] = Ui.Radio(polling, rate + " Hz", 14 + i * 124, 60, 116,
                    delegate { Editor.Edit.PollingRate = rate; Editor.EditChanged(); });
            }

            GroupBox power = Ui.Group(this, "Battery", 542, 8, 280, 446);
            picture = new BatteryPicture();
            picture.Bounds = Ui.R(16, 36, 96, 46);
            power.Controls.Add(picture);
            percent = Ui.Label(power, "", 126, 30, 146, 36);
            percent.Font = Ui.Big;
            when = Ui.Label(power, "", 128, 68, 144, 36);
            Ui.Label(power, "The mouse reports its battery in steps of 10%, and only while it is awake. It falls asleep about 20 seconds " +
                "after you stop moving it. Until it wakes, you see the last level it gave.", 14, 122, 254, 108);
            Ui.Label(power, "Minimise the window and the level stays by the clock. You get one message when it drops to " +
                BatteryState.LowPercent + "%.", 14, 240, 254, 72);
        }

        public void ShowBattery(BatteryState battery)
        {
            picture.Set(battery);
            percent.Text = battery.Percent < 0 ? "?" : battery.Percent + "%";
            when.Text = battery.Percent < 0 ? "Move the mouse to wake it."
                : battery.Fresh ? "Read just now" : "Asleep. Read at " + battery.ReadAt.ToString("t");
        }

        /// <summary>Fine steps where they matter, coarser ones higher up; the box takes any hundred.</summary>
        private static int[] Stops()
        {
            List<int> stops = new List<int>();
            for (int i = 100; i < 3200; i += 100) stops.Add(i);
            for (int i = 3200; i < 6400; i += 200) stops.Add(i);
            for (int i = 6400; i <= 16000; i += 400) stops.Add(i);
            return stops.ToArray();
        }

        private void SetDpi(int level, int value)
        {
            Editor.Edit.SetDpi(level, value);
            Editor.EditChanged();
        }

        protected override void Fill()
        {
            for (int i = 0; i < numbers.Length; i++)
            {
                numbers[i].Value = Editor.Edit.GetDpi(i);
                sliders[i].Stop = Editor.Edit.GetDpi(i);
            }
            for (int i = 0; i < rates.Length; i++) rates[i].Checked = MouseImage.PollingRates[i] == Editor.Edit.PollingRate;
        }
    }
}
