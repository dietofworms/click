using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Windows.Forms;

namespace Click
{
    /// <summary>Names for the thumb buttons, and a cheat sheet of them to print. Nothing here goes to the mouse.</summary>
    public sealed class ButtonMapPage : Page
    {
        private readonly string path; // null keeps it in memory only, for the demo
        private readonly ButtonMap map;
        private readonly bool locked;
        private readonly TextBox title;
        private readonly ComboBox heldList;
        private readonly Label[] captions = new Label[ButtonMap.ButtonCount];
        private readonly TextBox[] names = new TextBox[ButtonMap.ButtonCount];
        private readonly Label note;
        private readonly Timer soon = new Timer();

        private int Held { get { return heldList.SelectedIndex; } }

        public ButtonMapPage(IEditor editor, string path) : base(editor, "Button map")
        {
            this.path = path;
            string problem = null;
            try { map = path != null ? ButtonMap.Load(path) : Example(); }
            catch (Exception trouble)
            {
                if (!(trouble is IOException || trouble is UnauthorizedAccessException || trouble is InvalidDataException)) throw;
                map = new ButtonMap();
                locked = true; // the file stays as it is
                problem = "The saved map can't be read, so changes here won't be kept: " + trouble.Message;
            }

            Ui.Label(this, "Name:", 12, 16, 50, 18);
            title = Ui.Text(this, 64, 13, 250, ButtonMap.MaxLength);
            title.AccessibleName = "Name of the map";
            title.Text = map.Title;
            title.TextChanged += delegate { map.Title = title.Text; Changed(); };

            Ui.Label(this, "While holding:", 346, 16, 92, 18);
            heldList = Ui.Combo(this, 440, 13, 150);
            heldList.AccessibleName = "Key held on the keyboard";
            heldList.Items.Add("nothing");
            for (int i = 1; i < ButtonMap.Held.Length; i++) heldList.Items.Add(ButtonMap.Held[i]);
            heldList.SelectedIndex = 0;
            heldList.SelectedIndexChanged += delegate { ShowEdit(); };

            GroupBox grid = Ui.Group(this, "What each thumb button is for", 10, 46, 812, 358);
            for (int i = 0; i < ButtonMap.ButtonCount; i++)
            {
                int button = i, x = 16 + i % 3 * 264, y = 34 + i / 3 * 80;
                captions[i] = Ui.Label(grid, "", x, y, 248, 18);
                captions[i].AutoEllipsis = true;
                names[i] = Ui.Text(grid, x, y + 20, 248, ButtonMap.MaxLength);
                names[i].AccessibleName = "Side " + (i + 1);
                names[i].TextChanged += delegate
                {
                    if (Filling) return;
                    map[Held, button] = names[button].Text;
                    Changed();
                };
            }

            note = Ui.Label(this, problem ?? (path != null
                ? "Only notes for you: the mouse doesn't change. Saved as you type in Documents\\Click."
                : "Only notes for you: the mouse doesn't change. The demo doesn't save them."), 12, 414, 560, 36);
            Ui.Button(this, "Preview...", 584, 414, 112, 28, delegate { Print(true); });
            Ui.Button(this, "Print...", 706, 414, 112, 28, delegate { Print(false); });

            soon.Interval = 800;
            soon.Tick += delegate { SaveNow(); };
        }

        private static ButtonMap Example()
        {
            ButtonMap map = new ButtonMap();
            string[] alone = { "Stormstrike", "Lava Lash", "Flame Shock", "Earth Shock", "Lightning Bolt", "Chain Lightning",
                "Healing Wave", "Ghost Wolf", "Windfury Totem", "Searing Totem", "Trinket", "Mount" };
            for (int i = 0; i < alone.Length; i++) map[0, i] = alone[i];
            map[1, 6] = "Lesser Healing Wave";
            map[1, 8] = "Strength of Earth";
            map[2, 7] = "Far Sight";
            return map;
        }

        protected override void Fill()
        {
            string prefix = Held > 0 ? ButtonMap.Held[Held] + " + " : "";
            string[] keys = Keys();
            for (int i = 0; i < names.Length; i++)
            {
                captions[i].Text = prefix + "Side " + (i + 1) + "  (sends " + keys[i] + ")";
                if (names[i].Text != map[Held, i] && !names[i].Focused || Held != shownHeld) names[i].Text = map[Held, i];
            }
            shownHeld = Held;
        }

        private int shownHeld = -1;

        /// <summary>What the mouse holds now, not changes that still wait.</summary>
        private string[] Keys()
        {
            string[] keys = new string[ButtonMap.ButtonCount];
            for (int i = 0; i < keys.Length; i++)
                keys[i] = Editor.Mouse.GetButton(ButtonMap.Slots[i]).Describe(Editor.Mouse);
            return keys;
        }

        private void Changed()
        {
            soon.Stop();
            soon.Start();
        }

        /// <summary>Saves what was typed in the last moment. Safe to call at any time.</summary>
        public void SaveNow()
        {
            if (!soon.Enabled) return;
            soon.Stop();
            if (path == null || locked) return;
            try { map.Save(path); }
            catch (Exception trouble)
            {
                if (!(trouble is IOException || trouble is UnauthorizedAccessException)) throw;
                note.Text = "The map could not be saved: " + trouble.Message;
            }
        }

        private void Print(bool preview)
        {
            string[] keys = Keys();
            try
            {
                using (PrintDocument paper = new PrintDocument())
                {
                    paper.DocumentName = map.Title.Length > 0 ? map.Title : "Button map";
                    paper.DefaultPageSettings.Landscape = true;
                    paper.DefaultPageSettings.Margins = new Margins(50, 50, 50, 50); // half an inch
                    paper.PrintPage += delegate(object sender, PrintPageEventArgs e)
                    {
                        CheatSheet.Draw(e.Graphics, e.MarginBounds, map, keys);
                        e.HasMorePages = false;
                    };
                    if (preview)
                        using (PrintPreviewDialog window = new PrintPreviewDialog())
                        {
                            window.Document = paper;
                            window.ClientSize = new Size(Ui.S(820), Ui.S(620));
                            window.ShowIcon = false;
                            window.UseAntiAlias = true;
                            window.ShowDialog(this);
                        }
                    else
                        using (PrintDialog window = new PrintDialog())
                        {
                            window.Document = paper;
                            window.UseEXDialog = true;
                            if (window.ShowDialog(this) == DialogResult.OK) paper.Print();
                        }
                }
            }
            catch (InvalidPrinterException)
            {
                MessageBox.Show(this, "Windows has no printer to use. \"Microsoft Print to PDF\" also counts as one; you can add it in Windows' printer settings.", "Click");
            }
            catch (Win32Exception trouble)
            {
                MessageBox.Show(this, "Printing didn't work: " + trouble.Message, "Click");
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) soon.Dispose();
            base.Dispose(disposing);
        }
    }
}
