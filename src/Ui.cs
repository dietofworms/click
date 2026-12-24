using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Click
{
    /// <summary>
    /// Makes Windows' own controls in the right place and size. Colours and fonts all come
    /// from Windows, so the app follows its theme, its contrast setting and its scaling.
    /// </summary>
    public static class Ui
    {
        public static readonly Font Normal = SystemFonts.MessageBoxFont;
        public static readonly Font Heading = new Font(Normal.FontFamily, Normal.SizeInPoints * 4 / 3);
        public static readonly Font Big = new Font(Normal.FontFamily, Normal.SizeInPoints * 2);

        private static readonly float scale = FindScale();

        private static float FindScale()
        {
            using (Graphics graphics = Graphics.FromHwnd(IntPtr.Zero)) return graphics.DpiX / 96F;
        }

        /// <summary>The blue Windows uses for the main line of its own messages.</summary>
        public static Color HeadingColour
        {
            get { return SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(0, 51, 153); }
        }

        /// <summary>The edge of a text box in the current theme.</summary>
        public static Color EdgeColour
        {
            get { return Application.RenderWithVisualStyles ? System.Windows.Forms.VisualStyles.VisualStyleInformation.TextControlBorder : SystemColors.ControlDark; }
        }

        /// <summary>A size in pixels at 100%, turned into pixels on this screen.</summary>
        public static int S(int pixels) { return (int)Math.Round(pixels * scale); }

        public static Rectangle R(int x, int y, int width, int height)
        {
            return new Rectangle(S(x), S(y), S(width), S(height));
        }

        private static T Place<T>(Control parent, T control, int x, int y, int width, int height) where T : Control
        {
            control.Bounds = R(x, y, width, height);
            parent.Controls.Add(control);
            return control;
        }

        public static GroupBox Group(Control parent, string text, int x, int y, int width, int height)
        {
            GroupBox group = new GroupBox();
            group.Text = text;
            return Place(parent, group, x, y, width, height);
        }

        public static Label Label(Control parent, string text, int x, int y, int width, int height)
        {
            Label label = new Label();
            label.Text = text;
            label.UseMnemonic = false;
            return Place(parent, label, x, y, width, height);
        }

        public static Button Button(Control parent, string text, int x, int y, int width, int height, Action click)
        {
            Button button = new Button();
            button.Text = text;
            button.UseVisualStyleBackColor = true;
            if (click != null) button.Click += delegate { click(); };
            return Place(parent, button, x, y, width, height);
        }

        /// <summary>One of a group of choices. It reports a click; the page decides what is chosen.</summary>
        public static RadioButton Radio(Control parent, string text, int x, int y, int width, Action click)
        {
            RadioButton radio = new RadioButton();
            radio.Text = text;
            radio.AutoCheck = false;
            radio.UseVisualStyleBackColor = true;
            radio.Click += delegate { click(); };
            return Place(parent, radio, x, y, width, 24);
        }

        public static CheckBox Check(Control parent, string text, int x, int y, int width)
        {
            CheckBox check = new CheckBox();
            check.Text = text;
            check.UseVisualStyleBackColor = true;
            return Place(parent, check, x, y, width, 24);
        }

        public static ComboBox Combo(Control parent, int x, int y, int width)
        {
            ComboBox combo = new ComboBox();
            combo.DropDownStyle = ComboBoxStyle.DropDownList;
            combo.MaxDropDownItems = 16;
            return Place(parent, combo, x, y, width, 24);
        }

        public static NumericUpDown Number(Control parent, int x, int y, int width, int min, int max, int step)
        {
            NumericUpDown number = new NumericUpDown();
            number.Minimum = min;
            number.Maximum = max;
            number.Increment = step;
            return Place(parent, number, x, y, width, 24);
        }

        public static TextBox Text(Control parent, int x, int y, int width, int length)
        {
            TextBox box = new TextBox();
            box.MaxLength = length;
            return Place(parent, box, x, y, width, 24);
        }

        public static Slider Slider(Control parent, int[] stops, int x, int y, int width, Action<int> moved)
        {
            Slider slider = new Slider(stops);
            slider.BackColor = SystemColors.Window; // a slider doesn't take the page's colour by itself
            slider.Moved += moved;
            return Place(parent, slider, x, y, width, 32);
        }

        /// <summary>A list with columns; each column is "Title:width".</summary>
        public static ListView List(Control parent, int x, int y, int width, int height, params string[] columns)
        {
            ListView list = new ListView();
            list.View = View.Details;
            list.FullRowSelect = true;
            list.MultiSelect = false;
            list.HideSelection = false;
            list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            foreach (string column in columns)
            {
                string[] parts = column.Split(':');
                list.Columns.Add(parts[0], S(int.Parse(parts[1])));
            }
            // The same row colours as in File Explorer.
            list.HandleCreated += delegate { SetWindowTheme(list.Handle, "Explorer", null); };
            return Place(parent, list, x, y, width, height);
        }

        /// <summary>The chosen row, or -1.</summary>
        public static int Chosen(ListView list)
        {
            return list.SelectedIndices.Count > 0 ? list.SelectedIndices[0] : -1;
        }

        public static void Choose(ListView list, int index)
        {
            if (index < 0 || index >= list.Items.Count) return;
            if (!list.Items[index].Selected) list.Items[index].Selected = true;
            list.Items[index].Focused = true;
            list.EnsureVisible(index);
        }

        public static int[] Range(int first, int last, int step)
        {
            List<int> values = new List<int>();
            for (int i = first; i <= last; i += step) values.Add(i);
            return values.ToArray();
        }

        public static GraphicsPath Rounded(Rectangle area, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int size = Math.Max(2, radius * 2);
            path.AddArc(area.X, area.Y, size, size, 180, 90);
            path.AddArc(area.Right - size, area.Y, size, size, 270, 90);
            path.AddArc(area.Right - size, area.Bottom - size, size, size, 0, 90);
            path.AddArc(area.X, area.Bottom - size, size, size, 90, 90);
            path.CloseFigure();
            return path;
        }

        /// <summary>The window's icon, drawn here so that no picture file has to come along.</summary>
        public static Icon MakeIcon(int size)
        {
            using (Bitmap bitmap = new Bitmap(size, size))
            {
                using (Graphics graphics = Graphics.FromImage(bitmap))
                using (SolidBrush blue = new SolidBrush(Color.FromArgb(0, 103, 184)))
                using (GraphicsPath body = Rounded(new Rectangle(size / 8, 0, size * 3 / 4, size - 1), size / 3))
                {
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    graphics.FillPath(blue, body);
                    int dot = Math.Max(1, size / 9), pitch = Math.Max(2, size / 6);
                    int left = (size - 2 * pitch - dot) / 2, top = (size - 3 * pitch - dot) / 2;
                    graphics.SmoothingMode = SmoothingMode.None;
                    for (int row = 0; row < 4; row++)
                        for (int column = 0; column < 3; column++)
                            graphics.FillRectangle(Brushes.White, left + column * pitch, top + row * pitch, dot, dot);
                }
                return Icon.FromHandle(bitmap.GetHicon());
            }
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr window, string application, string parts);
    }

    /// <summary>One mouse button in the overview: a push button that stays down while it is chosen.</summary>
    public sealed class Tile : RadioButton
    {
        public Tile()
        {
            Appearance = Appearance.Button;
            AutoCheck = false; // the page decides, because the tiles sit in two groups
            TextAlign = ContentAlignment.MiddleCenter;
            UseMnemonic = false;
            UseVisualStyleBackColor = true;
        }
    }

    /// <summary>Windows' slider, but over a list of values.</summary>
    public sealed class Slider : TrackBar
    {
        private readonly int[] stops;

        /// <summary>Raised when the person moves it, not when the program does.</summary>
        public event Action<int> Moved;

        public Slider(int[] stops)
        {
            this.stops = stops;
            AutoSize = false;
            TickStyle = TickStyle.None;
            Maximum = stops.Length - 1;
            LargeChange = Math.Max(1, stops.Length / 10);
        }

        public int Stop
        {
            get { return stops[Value]; }
            set
            {
                int nearest = 0;
                for (int i = 1; i < stops.Length; i++)
                    if (Math.Abs(stops[i] - value) < Math.Abs(stops[nearest] - value)) nearest = i;
                if (Value != nearest) Value = nearest;
            }
        }

        protected override void OnScroll(EventArgs e)
        {
            base.OnScroll(e);
            if (Moved != null) Moved(Stop);
        }
    }
}
