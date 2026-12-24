using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Click
{
    /// <summary>What the thumb buttons do in which program. The PC does this; the mouse isn't rewritten.</summary>
    public sealed class AppsPage : Page
    {
        private static readonly ActionKind[] KindOrder = { ActionKind.Nothing, ActionKind.Key, ActionKind.Media, ActionKind.Click };
        private static readonly string[] KindNames = { "Nothing", "Key or shortcut", "Media key", "Mouse button" };
        private static readonly ClickKind[] ClickOrder = { ClickKind.Left, ClickKind.Right, ClickKind.Middle, ClickKind.Back, ClickKind.Forward };

        private readonly string path; // null keeps it in memory only, for the demo
        private readonly bool locked;
        private string trouble;
        private AppSwitch switcher;

        private readonly CheckBox on, leave;
        private readonly Label state;
        private readonly Button remove;
        private readonly ListBox programs;
        private readonly GroupBox buttonGroup, editGroup;
        private readonly Tile[] tiles = new Tile[ButtonMap.ButtonCount];
        private readonly ComboBox kind, choices;
        private readonly KeyPicker keys;
        private readonly Label note, problem;
        private int chosen;

        public readonly AppSettings Settings;

        private AppProfile Shown { get { return Settings.Profiles[Math.Max(0, programs.SelectedIndex)]; } }

        public AppsPage(IEditor editor, string path) : base(editor, "Apps")
        {
            this.path = path;
            try { Settings = path != null ? AppSettings.Load(path) : Example(); }
            catch (Exception problemWithFile)
            {
                if (!IsFileTrouble(problemWithFile)) throw;
                Settings = new AppSettings();
                locked = true; // the file stays as it is
                trouble = "The saved settings can't be read, so changes here won't be kept: " + problemWithFile.Message;
            }

            on = Ui.Check(this, "Let the PC decide what the thumb buttons do in each program", 14, 8, 480);
            on.CheckedChanged += delegate
            {
                if (Filling) return;
                Settings.On = on.Checked;
                Changed();
            };
            state = Ui.Label(this, "", 14, 36, 640, 36);
            Ui.Button(this, "Set up the mouse...", 672, 10, 150, 28, SetUp);

            GroupBox where = Ui.Group(this, "In front", 10, 76, 212, 378);
            programs = new ListBox();
            programs.IntegralHeight = false;
            programs.Bounds = Ui.R(12, 24, 188, 236);
            programs.AccessibleName = "Program in front";
            programs.SelectedIndexChanged += delegate { if (!Filling) ShowEdit(); };
            where.Controls.Add(programs);
            Ui.Button(where, "Add...", 12, 268, 90, 28, AddProgram);
            remove = Ui.Button(where, "Remove", 110, 268, 90, 28, RemoveProgram);
            leave = Ui.Check(where, "Game: leave it alone", 12, 304, 190);
            leave.CheckedChanged += delegate
            {
                if (Filling) return;
                Shown.LeaveAlone = leave.Checked;
                Changed();
            };
            Ui.Label(where, "Then Click does nothing at all while it is in front.", 12, 330, 190, 40);

            buttonGroup = Ui.Group(this, "Thumb buttons", 232, 76, 300, 378);
            for (int i = 0; i < tiles.Length; i++)
            {
                int button = i;
                tiles[i] = new Tile();
                tiles[i].Bounds = Ui.R(12 + i % 3 * 93, 24 + i / 3 * 86, 89, 82);
                tiles[i].Click += delegate { chosen = button; ShowEdit(); };
                buttonGroup.Controls.Add(tiles[i]);
            }

            editGroup = Ui.Group(this, "", 542, 76, 280, 378);
            Ui.Label(editGroup, "What it does:", 12, 26, 256, 18);
            kind = Ui.Combo(editGroup, 12, 46, 256);
            kind.AccessibleName = "What the thumb button does here";
            kind.Items.AddRange(KindNames);
            kind.SelectedIndexChanged += delegate { if (!Filling) KindPicked(); };
            keys = new KeyPicker();
            keys.Location = Ui.R(12, 84, 0, 0).Location;
            keys.Picked += KeyPicked;
            editGroup.Controls.Add(keys);
            choices = Ui.Combo(editGroup, 12, 84, 256);
            choices.AccessibleName = "Which one";
            choices.SelectedIndexChanged += delegate { if (!Filling) ChoicePicked(); };
            note = Ui.Label(editGroup, "", 12, 84, 256, 120);
            problem = Ui.Label(editGroup, "", 12, 270, 256, 54);
        }

        private static bool IsFileTrouble(Exception problem)
        {
            return problem is IOException || problem is UnauthorizedAccessException || problem is InvalidDataException;
        }

        private static AppSettings Example()
        {
            AppSettings settings = new AppSettings();
            AppProfile browser = new AppProfile("chrome");
            settings.Profiles.Add(browser);
            for (int i = 0; i < 2; i++)
            {
                AppProfile profile = i == 0 ? settings.Default : browser;
                profile.Actions[0] = ButtonAction.ForKey(Modifiers.Ctrl, KeyTable.ByName("C").Usage);
                profile.Actions[1] = ButtonAction.ForKey(Modifiers.Ctrl, KeyTable.ByName("V").Usage);
                profile.Actions[2] = ButtonAction.ForKey(Modifiers.Ctrl, KeyTable.ByName("Z").Usage);
                profile.Actions[9] = ButtonAction.ForMedia(0xEA);
                profile.Actions[10] = ButtonAction.ForMedia(0xCD);
                profile.Actions[11] = ButtonAction.ForMedia(0xE9);
            }
            browser.Actions[3] = ButtonAction.ForClick(ClickKind.Back);
            browser.Actions[4] = ButtonAction.ForClick(ClickKind.Forward);
            browser.Actions[5] = ButtonAction.ForKey(Modifiers.Ctrl, KeyTable.ByName("T").Usage);
            return settings;
        }

        /// <summary>Starts the switching. Without this the page can be looked at, but catches nothing.</summary>
        public void Start(AppSwitch with)
        {
            switcher = with;
            switcher.Changed += ShowState;
            switcher.Use(Settings);
        }

        // ---- showing ----

        protected override void Fill()
        {
            on.Checked = Settings.On;
            int row = Math.Max(0, programs.SelectedIndex);
            bool same = programs.Items.Count == Settings.Profiles.Count;
            for (int i = 0; same && i < programs.Items.Count; i++) same = programs.Items[i] == Settings.Profiles[i];
            if (!same)
            {
                programs.Items.Clear();
                foreach (AppProfile profile in Settings.Profiles) programs.Items.Add(profile);
            }
            programs.SelectedIndex = Math.Min(row, programs.Items.Count - 1);

            AppProfile shown = Shown;
            remove.Enabled = leave.Enabled = shown != Settings.Default;
            leave.Checked = shown.LeaveAlone;
            buttonGroup.Text = "Thumb buttons: " + shown.Name;
            for (int i = 0; i < tiles.Length; i++)
            {
                string words = shown.LeaveAlone ? Settings.Signal(i).Describe(null) : shown.Actions[i].Describe(null);
                tiles[i].Text = "Side " + (i + 1) + "\n" + words;
                tiles[i].AccessibleName = "Side " + (i + 1) + ": " + words;
                tiles[i].Checked = !shown.LeaveAlone && i == chosen;
                tiles[i].Enabled = !shown.LeaveAlone;
            }

            ButtonAction action = shown.Actions[chosen];
            editGroup.Text = "Side " + (chosen + 1);
            problem.Text = "";
            kind.Enabled = !shown.LeaveAlone;
            kind.SelectedIndex = shown.LeaveAlone ? -1 : Array.IndexOf(KindOrder, action.Kind);
            keys.Visible = !shown.LeaveAlone && action.Kind == ActionKind.Key;
            choices.Visible = !shown.LeaveAlone && (action.Kind == ActionKind.Media || action.Kind == ActionKind.Click);
            note.Visible = !keys.Visible && !choices.Visible;
            note.Text = shown.LeaveAlone
                ? shown.Name + " gets the keys that the mouse sends. Choose what each one does in the game's own key settings."
                : "Pressing this button does nothing here.";
            if (keys.Visible) keys.Put(action.Modifiers, action.KeyUsage);
            if (choices.Visible)
            {
                choices.Items.Clear();
                if (action.Kind == ActionKind.Media) choices.Items.AddRange(KeyTable.Media);
                else foreach (ClickKind click in ClickOrder) choices.Items.Add(ButtonAction.ClickName(click));
                for (int i = 0; i < choices.Items.Count; i++)
                    if (choices.Items[i].ToString() == action.Describe(null)) choices.SelectedIndex = i;
            }
            ShowState();
        }

        private void ShowState()
        {
            string words = Words(Settings, Editor.Mouse, Editor.Edit, switcher, trouble);
            if (state.Text != words) state.Text = words;
        }

        /// <summary>What the switching is doing, or the next step that it needs.</summary>
        public static string Words(AppSettings settings, MouseImage mouse, MouseImage edit, AppSwitch switcher, string trouble)
        {
            if (trouble != null) return trouble;
            int ready = mouse != null ? settings.SignalsIn(mouse) : -1;
            if (ready >= 0 && ready < ButtonMap.ButtonCount && settings.SignalsIn(edit) == ButtonMap.ButtonCount)
                return "The mouse doesn't have the new keys yet. Press \"Write to mouse\" to give it them.";
            if (ready == 0) return settings.On
                ? "On, but the mouse isn't set up for it yet, so the thumb buttons do what they always did. Press \"Set up the mouse\"."
                : "Off. The thumb buttons do what the mouse holds. To use this, set up the mouse once and then tick the box.";
            if (ready > 0 && ready < ButtonMap.ButtonCount)
                return "Only " + ready + " of the 12 thumb buttons are set up for this. Press \"Set up the mouse\" again.";
            if (!settings.On) return "Off, but the mouse is set up for it, so outside games the thumb buttons do nothing useful until you tick the box.";
            if (switcher == null) return "The demo shows the choices but doesn't catch any keys.";
            if (switcher.Taken.Count > 0)
                return "Another program already uses " + settings.Signal(switcher.Taken[0]).Describe(null) +
                    (switcher.Taken.Count > 1 ? " and " + (switcher.Taken.Count - 1) + " more" : "") + ", so not every thumb button works here.";
            if (switcher.Front == null) return "On.";
            return "On. In front now: " + switcher.Front + (switcher.Now.LeaveAlone ? ", which is left alone."
                : switcher.Now.Program == null ? ", which uses \"Everywhere else\"." : ".");
        }

        // ---- changes ----

        private void Changed()
        {
            if (path != null && !locked)
            {
                try
                {
                    Settings.Save(path);
                    trouble = null;
                }
                catch (Exception problemWithFile)
                {
                    if (!IsFileTrouble(problemWithFile)) throw;
                    trouble = "This could not be saved: " + problemWithFile.Message;
                }
            }
            if (switcher != null) switcher.Use(Settings);
            ShowEdit();
        }

        private void Set(ButtonAction action)
        {
            string wrong = AppSettings.Problem(action);
            if (wrong == null) Shown.Actions[chosen] = action;
            Changed();
            if (wrong != null) problem.Text = wrong;
        }

        private void KindPicked()
        {
            if (kind.SelectedIndex < 0 || KindOrder[kind.SelectedIndex] == Shown.Actions[chosen].Kind) return;
            switch (KindOrder[kind.SelectedIndex])
            {
                case ActionKind.Key: Set(ButtonAction.ForKey(Modifiers.Ctrl, KeyTable.ByName("C").Usage)); break;
                case ActionKind.Media: Set(ButtonAction.ForMedia(KeyTable.Media[0].Usage)); break;
                case ActionKind.Click: Set(ButtonAction.ForClick(ClickKind.Back)); break;
                default: Set(ButtonAction.Nothing()); break;
            }
        }

        private void KeyPicked(Modifiers modifiers, int usage)
        {
            string wrong = ButtonAction.KeyProblem(modifiers, usage);
            if (wrong == null) Set(ButtonAction.ForKey(modifiers, usage));
            else
            {
                ShowEdit();
                problem.Text = wrong;
            }
        }

        private void ChoicePicked()
        {
            if (choices.SelectedIndex < 0) return;
            MediaInfo media = choices.SelectedItem as MediaInfo;
            Set(media != null ? ButtonAction.ForMedia(media.Usage) : ButtonAction.ForClick(ClickOrder[choices.SelectedIndex]));
        }

        private void AddProgram()
        {
            using (AddProgramDialog dialog = new AddProgramDialog())
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                Add(dialog.Program, dialog.IsGame);
            }
        }

        /// <summary>A new program starts with what the buttons do everywhere else.</summary>
        internal void Add(string name, bool game)
        {
            string program = AppSettings.Tidy(name);
            if (program.Length == 0) return;
            AppProfile profile = Settings.Find(program);
            if (profile == null)
            {
                profile = new AppProfile(program) { LeaveAlone = game };
                Array.Copy(Settings.Default.Actions, profile.Actions, profile.Actions.Length);
                Settings.Profiles.Add(profile);
            }
            Changed();
            programs.SelectedItem = profile;
        }

        private void RemoveProgram()
        {
            if (Shown == Settings.Default) return;
            Settings.Profiles.Remove(Shown);
            Changed();
        }

        private void SetUp()
        {
            using (SetUpDialog dialog = new SetUpDialog(Settings))
            {
                DialogResult answer = dialog.ShowDialog(this);
                if (answer == DialogResult.Yes) PutOnMouse(dialog.FreeKey);
                if (answer == DialogResult.No) TakeOffMouse();
            }
        }

        /// <summary>Only an edit, like any other: it still waits for "Write to mouse".</summary>
        internal void PutOnMouse(Modifiers freeKey)
        {
            Settings.FreeKey = freeKey;
            Settings.PutSignals(Editor.Edit);
            Changed();
            Editor.EditChanged();
        }

        internal void TakeOffMouse()
        {
            Settings.TakeSignals(Editor.Edit);
            Settings.On = false;
            Changed();
            Editor.EditChanged();
        }
    }

    /// <summary>Asks for a program, from those that are open or by name.</summary>
    public sealed class AddProgramDialog : Form
    {
        private readonly ComboBox name;
        private readonly CheckBox game;

        public string Program { get { return name.Text; } }
        public bool IsGame { get { return game.Checked; } }

        public AddProgramDialog()
        {
            Dialogs.Shape(this, "Add a program", 400, 190);
            Ui.Label(this, "Pick an open program, or type its file name:", 14, 16, 372, 18);
            name = Ui.Combo(this, 14, 38, 372);
            name.DropDownStyle = ComboBoxStyle.DropDown;
            name.AccessibleName = "Program";
            foreach (string open in OpenPrograms()) name.Items.Add(open);
            game = Ui.Check(this, "It's a game: leave the thumb buttons to it", 14, 76, 372);
            Ui.Label(this, "Click then does nothing while the game is in front.", 32, 100, 354, 18);
            Panel footer = Dialogs.Footer(this, 400, 190);
            Dialogs.Answer(footer, "Add", 208, 88, DialogResult.OK);
            CancelButton = Dialogs.Answer(footer, "Cancel", 304, 88, DialogResult.Cancel);
        }

        private static List<string> OpenPrograms()
        {
            List<string> names = new List<string>();
            foreach (Process process in Process.GetProcesses())
                using (process)
                {
                    try
                    {
                        if (process.MainWindowHandle != IntPtr.Zero && !names.Contains(process.ProcessName) && process.ProcessName != "Click")
                            names.Add(process.ProcessName);
                    }
                    catch (InvalidOperationException) { } // it closed meanwhile
                }
            names.Sort(StringComparer.CurrentCultureIgnoreCase);
            return names;
        }
    }

    /// <summary>Explains the one change that the mouse needs, and asks which held key should stay free.</summary>
    public sealed class SetUpDialog : Form
    {
        private readonly ComboBox free;

        public Modifiers FreeKey { get { return AppSettings.FreeKeys[free.SelectedIndex]; } }

        public SetUpDialog(AppSettings settings)
        {
            Dialogs.Shape(this, "Set up the mouse", 460, 372);
            Label heading = Ui.Label(this, "Give the thumb buttons keys of their own", 14, 12, 432, 26);
            heading.Font = Ui.Heading;
            heading.ForeColor = Ui.HeadingColour;
            Ui.Label(this, "Each thumb button gets a key combination that nothing else uses, so that Click can tell it from your keyboard. " +
                "The mouse needs this once. After this you still press \"Write to mouse\".", 14, 46, 432, 54);
            Ui.Label(this, "Held key that still works with the thumb buttons in games:", 14, 112, 432, 18);
            free = Ui.Combo(this, 14, 134, 130);
            free.AccessibleName = "Held key that still works";
            foreach (Modifiers one in AppSettings.FreeKeys) free.Items.Add(one.ToString());
            Label sends = Ui.Label(this, "", 156, 138, 290, 18);
            free.SelectedIndexChanged += delegate
            {
                sends.Text = "They send " + KeyTable.Combo(AppSettings.SignalModifiers(FreeKey), 0) + " + F1 to F12 (Insert for F4)";
            };
            free.SelectedIndex = Array.IndexOf(AppSettings.FreeKeys, settings.FreeKey);
            Ui.Label(this, "The other two can't be held together with a thumb button in a game any more, because the thumb buttons use them.",
                14, 166, 432, 36);
            Ui.Label(this, "In each game, set these 12 keys once in its own key settings. Before you write, press one of them on your keyboard there " +
                "to see that the game takes it.", 14, 210, 432, 54);
            Ui.Label(this, "\"Take them off\" gives the buttons what they do everywhere else.", 14, 270, 432, 36);
            Panel footer = Dialogs.Footer(this, 460, 372);
            Dialogs.Answer(footer, "Put them on", 120, 110, DialogResult.Yes);
            Dialogs.Answer(footer, "Take them off", 238, 110, DialogResult.No);
            CancelButton = Dialogs.Answer(footer, "Cancel", 356, 92, DialogResult.Cancel);
        }
    }

    /// <summary>What the small windows have in common.</summary>
    internal static class Dialogs
    {
        public static void Shape(Form form, string title, int width, int height)
        {
            form.Text = title;
            form.BackColor = SystemColors.Window;
            form.Font = Ui.Normal;
            form.AutoScaleMode = AutoScaleMode.None;
            form.ClientSize = new Size(Ui.S(width), Ui.S(height));
            form.FormBorderStyle = FormBorderStyle.FixedDialog;
            form.StartPosition = FormStartPosition.CenterParent;
            form.MinimizeBox = form.MaximizeBox = form.ShowInTaskbar = false;
            form.ShowIcon = false;
        }

        public static Panel Footer(Form form, int width, int height)
        {
            Panel footer = new Panel();
            footer.BackColor = SystemColors.Control;
            footer.Bounds = Ui.R(0, height - 50, width, 50);
            form.Controls.Add(footer);
            return footer;
        }

        public static Button Answer(Panel footer, string text, int x, int width, DialogResult result)
        {
            Button button = Ui.Button(footer, text, x, 11, width, 28, null);
            button.DialogResult = result;
            return button;
        }
    }
}
