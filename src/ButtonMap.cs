using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;

namespace Click
{
    /// <summary>
    /// What each thumb button is for in a game: a name per button, and more names for when
    /// Shift, Ctrl or Alt is held on the keyboard. It is only a note; the mouse never sees it.
    /// </summary>
    public sealed class ButtonMap
    {
        public const int ButtonCount = 12;
        public const int MaxLength = 40;
        private const string FirstLine = "Click button map 1";

        /// <summary>The key held on the keyboard. The first is none.</summary>
        public static readonly string[] Held = { "", "Shift", "Ctrl", "Alt" };

        /// <summary>Where the mouse stores side buttons 1 to 12.</summary>
        public static readonly int[] Slots = { 0, 1, 2, 3, 4, 5, 8, 9, 12, 13, 14, 15 };

        private readonly string[,] labels = new string[Held.Length, ButtonCount];

        public string Title = "World of Warcraft";

        /// <summary>Never null. held is an index into Held, button counts from 0.</summary>
        public string this[int held, int button]
        {
            get { return labels[held, button] ?? ""; }
            set { labels[held, button] = Tidy(value); }
        }

        private static string Tidy(string text)
        {
            text = (text ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            return text.Length > MaxLength ? text.Substring(0, MaxLength) : text;
        }

        public bool Uses(int held)
        {
            for (int i = 0; i < ButtonCount; i++) if (this[held, i].Length > 0) return true;
            return false;
        }

        public bool IsEmpty
        {
            get
            {
                for (int held = 0; held < Held.Length; held++) if (Uses(held)) return false;
                return true;
            }
        }

        // ---- the file, which is plain text so that it can be read and edited without the app ----

        public static string FilePath { get { return Path.Combine(BackupFile.DataFolder, "Button map.txt"); } }

        public string ToText()
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine(FirstLine);
            text.AppendLine("title = " + Tidy(Title));
            for (int held = 0; held < Held.Length; held++)
                for (int button = 0; button < ButtonCount; button++)
                    if (this[held, button].Length > 0) text.AppendLine(Key(held, button) + " = " + this[held, button]);
            return text.ToString();
        }

        private static string Key(int held, int button)
        {
            return (held > 0 ? Held[held] + " + " : "") + "side " + (button + 1);
        }

        public static ButtonMap FromText(string text)
        {
            string[] lines = text.Split('\n');
            if (lines[0].Trim() != FirstLine) throw new InvalidDataException("That file is not a Click button map.");
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length; i++)
            {
                int equals = lines[i].IndexOf('=');
                if (equals > 0) values[lines[i].Substring(0, equals).Trim()] = lines[i].Substring(equals + 1);
            }
            ButtonMap map = new ButtonMap();
            string value;
            if (values.TryGetValue("title", out value)) map.Title = Tidy(value);
            for (int held = 0; held < Held.Length; held++)
                for (int button = 0; button < ButtonCount; button++)
                    if (values.TryGetValue(Key(held, button), out value)) map[held, button] = value;
            return map;
        }

        /// <summary>A new, empty map if there is no file yet. Throws when the file is there but can't be used.</summary>
        public static ButtonMap Load(string path)
        {
            return File.Exists(path) ? FromText(File.ReadAllText(path, Encoding.UTF8)) : new ButtonMap();
        }

        /// <summary>Writes a new file first, so that a crash halfway can't cost the old one.</summary>
        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string next = path + ".new";
            File.WriteAllText(next, ToText(), Encoding.UTF8);
            if (File.Exists(path)) File.Replace(next, path, null);
            else File.Move(next, path);
        }
    }

    /// <summary>Draws the map on one page, laid out like the buttons on the mouse.</summary>
    public static class CheatSheet
    {
        /// <summary>keys are what the twelve buttons send, in the same order.</summary>
        public static void Draw(Graphics graphics, RectangleF area, ButtonMap map, string[] keys)
        {
            float unit = area.Height / 100;
            using (Pen line = new Pen(Color.Gray, unit / 6))
            using (StringFormat left = new StringFormat())
            {
                left.Trimming = StringTrimming.EllipsisCharacter;
                left.FormatFlags = StringFormatFlags.NoWrap;
                left.LineAlignment = StringAlignment.Center;
                Write(graphics, map.Title, new RectangleF(area.X, area.Y, area.Width, unit * 9), unit * 6, FontStyle.Bold, Brushes.Black, left);

                float top = area.Y + unit * 11, width = area.Width / 3, height = (area.Bottom - top) / 4;
                for (int button = 0; button < ButtonMap.ButtonCount; button++)
                {
                    RectangleF cell = new RectangleF(area.X + button % 3 * width, top + button / 3 * height, width, height);
                    graphics.DrawRectangle(line, cell.X, cell.Y, cell.Width, cell.Height);
                    cell.Inflate(-unit * 1.6F, -unit * 0.8F);

                    Write(graphics, "Side " + (button + 1) + "   sends " + keys[button],
                        new RectangleF(cell.X, cell.Y, cell.Width, unit * 3.4F), unit * 2.2F, FontStyle.Regular, Brushes.DimGray, left);
                    Write(graphics, map[0, button],
                        new RectangleF(cell.X, cell.Y + unit * 3.6F, cell.Width, unit * 6.4F), unit * 4.4F, FontStyle.Bold, Brushes.Black, left);
                    float y = cell.Y + unit * 10.4F;
                    for (int held = 1; held < ButtonMap.Held.Length; held++)
                    {
                        if (map[held, button].Length == 0) continue;
                        Write(graphics, ButtonMap.Held[held] + ":  " + map[held, button],
                            new RectangleF(cell.X, y, cell.Width, unit * 3.4F), unit * 2.6F, FontStyle.Regular, Brushes.Black, left);
                        y += unit * 3.3F;
                    }
                }
            }
        }

        /// <summary>One line, made smaller if it would not fit, but never less than half the size.</summary>
        private static void Write(Graphics graphics, string text, RectangleF where, float height, FontStyle style, Brush brush, StringFormat format)
        {
            if (text.Length == 0) return;
            float size = height;
            for (; size > height / 2; size -= height / 20)
                using (Font trial = new Font(Ui.Normal.FontFamily, size, style, GraphicsUnit.World))
                    if (graphics.MeasureString(text, trial, int.MaxValue, format).Width <= where.Width) break;
            using (Font font = new Font(Ui.Normal.FontFamily, size, style, GraphicsUnit.World))
                graphics.DrawString(text, font, brush, where, format);
        }
    }
}
