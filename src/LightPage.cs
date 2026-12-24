using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace Click
{
    /// <summary>The RGB light: effect, colour, brightness and speed, with a preview.</summary>
    public sealed class LightPage : Page
    {
        private static readonly LightMode[] Modes = { LightMode.Steady, LightMode.Breathing, LightMode.Neon, LightMode.Off };

        private static readonly Color[] Presets =
        {
            Color.FromArgb(255, 0, 0), Color.FromArgb(255, 80, 0), Color.FromArgb(255, 180, 0), Color.FromArgb(0, 255, 0),
            Color.FromArgb(0, 255, 160), Color.FromArgb(0, 180, 255), Color.FromArgb(0, 0, 255), Color.FromArgb(140, 0, 255),
            Color.FromArgb(255, 0, 140), Color.FromArgb(255, 255, 255)
        };

        private readonly RadioButton[] modeButtons = new RadioButton[Modes.Length];
        private readonly List<Swatch> swatches = new List<Swatch>();
        private readonly ColourPicker picker;
        private readonly TextBox code;
        private readonly Slider brightness, speed;
        private readonly GroupBox colourGroup;
        private readonly Label brightnessLabel, speedLabel;
        private readonly LightPreview preview;

        public LightPage(IEditor editor) : base(editor, "Lighting")
        {
            GroupBox effect = Ui.Group(this, "Effect", 10, 8, 522, 58);
            for (int i = 0; i < Modes.Length; i++)
            {
                LightMode mode = Modes[i];
                modeButtons[i] = Ui.Radio(effect, mode.ToString(), 14 + i * 124, 24, 116,
                    delegate { Editor.Edit.Light = mode; Editor.EditChanged(); });
            }

            colourGroup = Ui.Group(this, "Colour", 10, 74, 522, 232);
            picker = new ColourPicker();
            picker.Bounds = Ui.R(14, 26, 300, 190);
            picker.AccessibleName = "Colour";
            picker.Picked += SetColour;
            colourGroup.Controls.Add(picker);

            Ui.Label(colourGroup, "Ready-made:", 334, 24, 170, 18);
            for (int i = 0; i < Presets.Length; i++)
            {
                Swatch swatch = new Swatch();
                swatch.Colour = Presets[i];
                swatch.AccessibleName = "Colour " + CodeOf(Presets[i]);
                swatch.Bounds = Ui.R(334 + i % 5 * 34, 46 + i / 5 * 34, 30, 30);
                Color preset = Presets[i];
                swatch.Click += delegate { SetColour(preset); };
                colourGroup.Controls.Add(swatch);
                swatches.Add(swatch);
            }
            Ui.Label(colourGroup, "Code:", 334, 128, 50, 18);
            code = Ui.Text(colourGroup, 388, 125, 110, 7);
            code.AccessibleName = "Colour code";
            code.TextChanged += delegate { if (!Filling) CodeTyped(); };
            Ui.Button(colourGroup, "More colours...", 334, 162, 164, 28, MoreColours);

            GroupBox amount = Ui.Group(this, "Brightness and speed", 10, 314, 522, 140);
            brightnessLabel = Ui.Label(amount, "", 14, 24, 490, 18);
            brightness = Ui.Slider(amount, Ui.Range(5, 100, 5), 8, 42, 504,
                delegate(int value) { Editor.Edit.Brightness = value * 255 / 100; Editor.EditChanged(); });
            brightness.AccessibleName = "Brightness";
            speedLabel = Ui.Label(amount, "", 14, 80, 490, 18);
            speed = Ui.Slider(amount, Ui.Range(1, 5, 1), 8, 98, 504,
                delegate(int value) { Editor.Edit.LightSpeed = value; Editor.EditChanged(); });
            speed.AccessibleName = "Speed";

            GroupBox look = Ui.Group(this, "Roughly how it will look", 542, 8, 280, 446);
            preview = new LightPreview();
            preview.Bounds = Ui.R(12, 24, 256, 250);
            look.Controls.Add(preview);
            Ui.Label(look, "The coloured lights share this one setting, so they can't have different colours.", 12, 284, 256, 40);
            Ui.Label(look, "The thumb buttons always light up red. Nothing lights up while the mouse is in eco mode.", 12, 328, 256, 60);
            Ui.Label(look, "Lights use a good part of the battery.", 12, 394, 256, 40);
        }

        private static string CodeOf(Color colour)
        {
            return "#" + colour.R.ToString("X2") + colour.G.ToString("X2") + colour.B.ToString("X2");
        }

        private void SetColour(Color colour)
        {
            Editor.Edit.LightColour = colour;
            Editor.EditChanged();
        }

        private void MoreColours()
        {
            using (ColorDialog dialog = new ColorDialog())
            {
                dialog.FullOpen = true;
                dialog.Color = Editor.Edit.LightColour;
                if (dialog.ShowDialog(this) == DialogResult.OK) SetColour(dialog.Color);
            }
        }

        private void CodeTyped()
        {
            int number;
            string digits = code.Text.TrimStart('#');
            if (digits.Length == 6 && int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out number))
                SetColour(Color.FromArgb(number >> 16 & 0xFF, number >> 8 & 0xFF, number & 0xFF));
        }

        protected override void Fill()
        {
            MouseImage edit = Editor.Edit;
            LightMode mode = edit.Light;
            for (int i = 0; i < Modes.Length; i++) modeButtons[i].Checked = Modes[i] == mode;

            bool hasColour = mode == LightMode.Steady || mode == LightMode.Breathing;
            bool hasSpeed = mode == LightMode.Breathing || mode == LightMode.Neon;
            Color colour = edit.LightColour;
            colourGroup.Text = hasColour ? "Colour"
                : mode == LightMode.Neon ? "Colour (Neon goes through all of them by itself)" : "Colour (the light is off)";
            colourGroup.Enabled = hasColour;
            picker.Colour = colour;
            foreach (Swatch swatch in swatches) swatch.Chosen = hasColour && swatch.Colour.ToArgb() == colour.ToArgb();
            if (!code.Focused) code.Text = CodeOf(colour);

            int percent = Math.Max(1, (edit.Brightness * 100 + 127) / 255);
            brightness.Enabled = brightnessLabel.Enabled = mode == LightMode.Steady;
            brightness.Stop = percent;
            brightnessLabel.Text = brightness.Enabled ? "Brightness: " + percent + "%" : "Brightness (only for Steady)";

            speed.Enabled = speedLabel.Enabled = hasSpeed;
            speed.Stop = edit.LightSpeed;
            speedLabel.Text = hasSpeed ? "Speed: " + edit.LightSpeed + " of 5" : "Speed (only for Breathing and Neon)";

            preview.Set(mode, colour, percent, edit.LightSpeed);
        }
    }

    /// <summary>A small square of one colour, like those in Paint.</summary>
    public sealed class Swatch : Button
    {
        private bool chosen;
        public Color Colour { get; set; }

        public bool Chosen
        {
            get { return chosen; }
            set
            {
                if (chosen == value) return;
                chosen = value;
                AccessibleDescription = value ? "chosen" : null;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            graphics.Clear(SystemColors.Window);
            int gap = Ui.S(3);
            Rectangle inside = new Rectangle(gap, gap, Width - 2 * gap - 1, Height - 2 * gap - 1);
            using (SolidBrush fill = new SolidBrush(Enabled ? Colour : SystemColors.Control)) graphics.FillRectangle(fill, inside);
            using (Pen edge = new Pen(Ui.EdgeColour)) graphics.DrawRectangle(edge, inside);
            if (chosen || Focused)
                using (Pen ring = new Pen(SystemColors.Highlight, chosen ? Ui.S(2) : 1))
                    graphics.DrawRectangle(ring, ring.Width / 2, ring.Width / 2, Width - ring.Width - 1, Height - ring.Width - 1);
        }
    }

    /// <summary>A field of shades for one hue, with a strip of hues beside it.</summary>
    public sealed class ColourPicker : Control
    {
        private float hue;        // 0 to 360
        private float saturation; // 0 to 1
        private float value = 1;  // 0 to 1
        private bool onStrip;

        public event Action<Color> Picked;

        public ColourPicker()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer, true);
            TabStop = true;
            Cursor = Cursors.Cross;
        }

        public Color Colour
        {
            get { return FromHsv(hue, saturation, value); }
            set
            {
                if (Colour.ToArgb() == value.ToArgb()) return;
                float max = Math.Max(value.R, Math.Max(value.G, value.B)) / 255F;
                float min = Math.Min(value.R, Math.Min(value.G, value.B)) / 255F;
                if (max > min) hue = value.GetHue(); // greys keep the hue that was there
                saturation = max > 0 ? (max - min) / max : 0;
                this.value = max;
                Invalidate();
            }
        }

        public static Color FromHsv(double hue, double saturation, double value)
        {
            double sector = (hue % 360 + 360) % 360 / 60;
            double chroma = value * saturation;
            double other = chroma * (1 - Math.Abs(sector % 2 - 1));
            double r = 0, g = 0, b = 0;
            switch ((int)sector)
            {
                case 0: r = chroma; g = other; break;
                case 1: r = other; g = chroma; break;
                case 2: g = chroma; b = other; break;
                case 3: g = other; b = chroma; break;
                case 4: r = other; b = chroma; break;
                default: r = chroma; b = other; break;
            }
            double low = value - chroma;
            return Color.FromArgb((int)Math.Round((r + low) * 255), (int)Math.Round((g + low) * 255), (int)Math.Round((b + low) * 255));
        }

        private Rectangle Field { get { return new Rectangle(0, 0, Width - Ui.S(40), Height - 1); } }
        private Rectangle Strip { get { return new Rectangle(Width - Ui.S(26), 0, Ui.S(25), Height - 1); } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            onStrip = e.X >= Field.Right + Ui.S(6);
            Follow(e.Location);
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) Follow(e.Location);
            base.OnMouseMove(e);
        }

        private void Follow(Point point)
        {
            float down = Math.Max(0, Math.Min(1, point.Y / (float)Field.Height));
            if (onStrip) hue = Math.Min(359.9F, down * 360);
            else
            {
                saturation = Math.Max(0, Math.Min(1, point.X / (float)Field.Width));
                value = 1 - down;
            }
            Report();
        }

        private void Report()
        {
            Invalidate();
            if (Picked != null) Picked(Colour);
        }

        protected override bool IsInputKey(Keys key)
        {
            Keys plain = key & Keys.KeyCode;
            return plain == Keys.Left || plain == Keys.Right || plain == Keys.Up || plain == Keys.Down || base.IsInputKey(key);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            // Arrows move in the field; with Shift, up and down move along the strip.
            const float step = 0.02F;
            if (e.Shift && e.KeyCode == Keys.Up) hue = Math.Max(0, hue - 4);
            else if (e.Shift && e.KeyCode == Keys.Down) hue = Math.Min(359.9F, hue + 4);
            else if (e.KeyCode == Keys.Left) saturation = Math.Max(0, saturation - step);
            else if (e.KeyCode == Keys.Right) saturation = Math.Min(1, saturation + step);
            else if (e.KeyCode == Keys.Up) value = Math.Min(1, value + step);
            else if (e.KeyCode == Keys.Down) value = Math.Max(0, value - step);
            else { base.OnKeyDown(e); return; }
            Report();
        }

        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            graphics.Clear(SystemColors.Window);
            Rectangle field = Field, strip = Strip;
            using (Pen edge = new Pen(Ui.EdgeColour))
            {
                if (!Enabled)
                {
                    graphics.FillRectangle(SystemBrushes.Control, field);
                    graphics.FillRectangle(SystemBrushes.Control, strip);
                    graphics.DrawRectangle(edge, field);
                    graphics.DrawRectangle(edge, strip);
                    return;
                }
            }

            // White to the full hue going right, then darker going down.
            using (LinearGradientBrush across = new LinearGradientBrush(Grow(field), Color.White, FromHsv(hue, 1, 1), 0F))
                graphics.FillRectangle(across, field);
            using (LinearGradientBrush downwards = new LinearGradientBrush(Grow(field), Color.FromArgb(0, 0, 0, 0), Color.Black, 90F))
                graphics.FillRectangle(downwards, field);
            for (int y = 0; y < strip.Height; y++)
                using (Pen pen = new Pen(FromHsv(y * 360.0 / strip.Height, 1, 1)))
                    graphics.DrawLine(pen, strip.Left, strip.Top + y, strip.Right, strip.Top + y);

            using (Pen edge = new Pen(Focused ? SystemColors.Highlight : Ui.EdgeColour))
            {
                graphics.DrawRectangle(edge, field);
                graphics.DrawRectangle(edge, strip);
            }
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int size = Ui.S(12);
            int x = field.Left + (int)(saturation * field.Width), top = field.Top + (int)((1 - value) * field.Height);
            using (Pen light = new Pen(Color.White, Ui.S(2)))
            using (Pen dark = new Pen(Color.Black))
            {
                Rectangle ring = new Rectangle(x - size / 2, top - size / 2, size, size);
                graphics.DrawEllipse(light, ring);
                graphics.DrawEllipse(dark, Rectangle.Inflate(ring, Ui.S(1), Ui.S(1)));
                int mark = strip.Top + (int)(hue / 360 * strip.Height);
                graphics.DrawRectangle(light, strip.Left, mark - Ui.S(3), strip.Width, Ui.S(6));
            }
        }

        /// <summary>Gradients repeat at their edge, which shows as a stray line without this.</summary>
        private static Rectangle Grow(Rectangle area) { return Rectangle.Inflate(area, 1, 1); }
    }

    /// <summary>A drawing of the mouse with its lights, moving about as fast as the setting says.</summary>
    public sealed class LightPreview : Control
    {
        private LightMode mode;
        private Color colour;
        private int percent;
        private int speed;
        private readonly Timer timer = new Timer();
        private double phase;

        public LightPreview()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            AccessibleName = "Preview of the light";
            timer.Interval = 50;
            timer.Tick += delegate
            {
                phase = (phase + 0.004 * speed) % 1;
                Invalidate();
            };
        }

        public void Set(LightMode newMode, Color newColour, int newPercent, int newSpeed)
        {
            mode = newMode;
            colour = newColour;
            percent = newPercent;
            speed = Math.Max(1, Math.Min(5, newSpeed));
            RunIfNeeded();
            Invalidate();
        }

        private void RunIfNeeded()
        {
            timer.Enabled = Visible && (mode == LightMode.Breathing || mode == LightMode.Neon);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            RunIfNeeded();
            base.OnVisibleChanged(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }

        private Color Now(out double strength)
        {
            strength = 1;
            switch (mode)
            {
                case LightMode.Off: strength = 0; return Color.Gray;
                case LightMode.Steady: strength = 0.25 + 0.75 * percent / 100; return colour;
                case LightMode.Breathing: strength = (1 - Math.Cos(phase * 2 * Math.PI)) / 2; return colour;
                default: return ColourPicker.FromHsv(phase * 360, 1, 1);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            graphics.Clear(SystemColors.Window);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            double strength;
            Color light = Now(out strength);
            Color shell = Color.FromArgb(45, 45, 48), seamColour = Color.FromArgb(85, 85, 90);

            Rectangle body = new Rectangle((Width - Ui.S(144)) / 2, 1, Ui.S(144), Height - 3);
            int middle = body.Left + body.Width / 2;
            using (GraphicsPath shape = Ui.Rounded(body, Ui.S(60)))
            using (SolidBrush fill = new SolidBrush(shell))
            using (Pen seam = new Pen(seamColour))
            {
                graphics.FillPath(fill, shape);
                graphics.SetClip(shape);
                Glow(graphics, new Rectangle(body.Left - Ui.S(40), body.Top + Ui.S(86), Ui.S(90), Ui.S(120)), light, strength * 0.5);
                Glow(graphics, new Rectangle(body.Right - Ui.S(50), body.Top + Ui.S(86), Ui.S(90), Ui.S(120)), light, strength * 0.5);
                Glow(graphics, new Rectangle(middle - Ui.S(46), body.Bottom - Ui.S(112), Ui.S(92), Ui.S(92)), light, strength * 0.6);
                graphics.DrawLine(seam, middle, body.Top, middle, body.Top + Ui.S(90));
                graphics.DrawLine(seam, body.Left, body.Top + Ui.S(90), body.Right, body.Top + Ui.S(90));
                graphics.ResetClip();
            }

            Color lit = Mix(seamColour, light, strength);
            using (Pen strips = new Pen(lit, Ui.S(4)))
            using (SolidBrush brush = new SolidBrush(lit))
            using (SolidBrush dark = new SolidBrush(Color.FromArgb(25, 25, 27)))
            using (GraphicsPath well = Ui.Rounded(new Rectangle(middle - Ui.S(10), body.Top + Ui.S(26), Ui.S(20), Ui.S(46)), Ui.S(8)))
            using (GraphicsPath wheel = Ui.Rounded(new Rectangle(middle - Ui.S(4), body.Top + Ui.S(33), Ui.S(8), Ui.S(32)), Ui.S(3)))
            {
                strips.StartCap = strips.EndCap = LineCap.Round;
                graphics.DrawLine(strips, body.Left + Ui.S(9), body.Top + Ui.S(108), body.Left + Ui.S(9), body.Bottom - Ui.S(68));
                graphics.DrawLine(strips, body.Right - Ui.S(9), body.Top + Ui.S(108), body.Right - Ui.S(9), body.Bottom - Ui.S(68));
                graphics.FillPath(dark, well);
                graphics.FillPath(brush, wheel);
                // A plain round lamp stands for the logo.
                graphics.FillEllipse(brush, middle - Ui.S(16), body.Bottom - Ui.S(82), Ui.S(32), Ui.S(32));
            }
        }

        private static Color Mix(Color from, Color to, double share)
        {
            return Color.FromArgb((int)(from.R + (to.R - from.R) * share), (int)(from.G + (to.G - from.G) * share),
                (int)(from.B + (to.B - from.B) * share));
        }

        private static void Glow(Graphics graphics, Rectangle area, Color colour, double strength)
        {
            if (strength <= 0.01) return;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(area);
                using (PathGradientBrush brush = new PathGradientBrush(path))
                {
                    brush.CenterColor = Color.FromArgb((int)(255 * strength), colour);
                    brush.SurroundColors = new[] { Color.FromArgb(0, colour) };
                    graphics.FillPath(brush, path);
                }
            }
        }
    }
}
