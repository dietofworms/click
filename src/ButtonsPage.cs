using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Click
{
    /// <summary>What a page can see and do: the settings being edited and what the mouse holds.</summary>
    public interface IEditor
    {
        MouseImage Edit { get; }
        MouseImage Mouse { get; }
        void EditChanged();
    }

    /// <summary>A page shows the edited settings again whenever they changed elsewhere.</summary>
    public abstract class Page : TabPage
    {
        protected readonly IEditor Editor;

        /// <summary>True while the page fills its own controls, so that this isn't taken for an edit.</summary>
        protected bool Filling;

        protected Page(IEditor editor, string title) : base(title)
        {
            Editor = editor;
            BackColor = SystemColors.Window;
        }

        public void ShowEdit()
        {
            if (Editor.Edit == null) return;
            Filling = true;
            try { Fill(); }
            finally { Filling = false; }
        }

        protected abstract void Fill();
    }

    /// <summary>All 16 buttons at a glance, and an editor for the chosen one.</summary>
    public sealed class ButtonsPage : Page
    {
        private static readonly ActionKind[] KindOrder =
        {
            ActionKind.Key, ActionKind.Click, ActionKind.Media, ActionKind.Macro, ActionKind.Dpi,
            ActionKind.RapidClicks, ActionKind.PollingCycle, ActionKind.LightToggle, ActionKind.Nothing
        };

        private static readonly string[] KindNames =
        {
            "Key or shortcut", "Mouse button", "Media key", "Macro", "DPI",
            "Rapid clicks", "Next polling rate", "Light on / off", "Nothing"
        };

        // The full name, because every Windows control already has an event called ClickKind.
        private static readonly ClickKind[] ClickOrder =
        {
            ClickKind.Left, ClickKind.Right, ClickKind.Middle,
            ClickKind.Back, ClickKind.Forward
        };

        private readonly Dictionary<int, Tile> tiles = new Dictionary<int, Tile>();
        private int slot;

        private readonly GroupBox editGroup;
        private readonly Label now, problem;
        private readonly ComboBox kind;
        private readonly Button undo;
        private readonly Panel keyPanel, listPanel, macroPanel, rapidPanel, notePanel;

        private readonly KeyCapture capture;
        private readonly CheckBox[] modifierChecks;
        private readonly ComboBox keyList;
        private readonly ComboBox choices;
        private readonly Label choicesLabel;
        private readonly ComboBox macroList, repeatList;
        private readonly NumericUpDown repeatCount;
        private readonly NumericUpDown rapidCount, rapidGap;
        private readonly Label note;

        private static readonly Modifiers[] OfferedModifiers = { Modifiers.Ctrl, Modifiers.Shift, Modifiers.Alt, Modifiers.Win };

        public ButtonsPage(IEditor editor) : base(editor, "Buttons")
        {
            GroupBox main = Ui.Group(this, "Main buttons", 10, 8, 212, 446);
            AddTile(main, 7, "Left", 12, 24, 92, 92);
            AddTile(main, 6, "Right", 108, 24, 92, 92);
            AddTile(main, 11, "Fire", 12, 122, 92, 70);
            AddTile(main, 10, "Wheel", 108, 122, 92, 70);
            Ui.Label(main, "The two DPI buttons behind the wheel always change the DPI.", 12, 206, 188, 54);
            Ui.Label(main, "An asterisk (*) marks a change that the mouse doesn't have yet.", 12, 262, 188, 54);

            GroupBox thumb = Ui.Group(this, "Thumb buttons", 232, 8, 300, 446);
            int[] side = { 0, 1, 2, 3, 4, 5, 8, 9, 12, 13, 14, 15 };
            for (int i = 0; i < side.Length; i++)
                AddTile(thumb, side[i], "Side " + (i + 1), 12 + i % 3 * 93, 24 + i / 3 * 103, 89, 99);

            editGroup = Ui.Group(this, "", 542, 8, 280, 446);
            now = Ui.Label(editGroup, "", 12, 24, 256, 36);
            Ui.Label(editGroup, "What it does:", 12, 66, 256, 18);
            kind = Ui.Combo(editGroup, 12, 86, 256);
            kind.AccessibleName = "What the button does";
            kind.Items.AddRange(KindNames);
            kind.SelectedIndexChanged += delegate { if (!Filling) KindPicked(); };

            // Key or shortcut
            keyPanel = AddPanel();
            Ui.Label(keyPanel, "Press the key or shortcut:", 0, 0, 256, 18);
            capture = new KeyCapture();
            capture.Bounds = Ui.R(0, 20, 256, 48);
            capture.AccessibleName = "Press a key or shortcut";
            capture.Prompt = "Click here first";
            capture.FocusedPrompt = "Press it now";
            capture.KeyMoved += Captured;
            capture.LostFocus += delegate { held = Modifiers.None; };
            keyPanel.Controls.Add(capture);
            Ui.Label(keyPanel, "Or put it together:", 0, 82, 256, 18);
            modifierChecks = new CheckBox[OfferedModifiers.Length];
            for (int i = 0; i < OfferedModifiers.Length; i++)
            {
                modifierChecks[i] = Ui.Check(keyPanel, OfferedModifiers[i].ToString(), i * 64, 102, 62);
                modifierChecks[i].CheckedChanged += delegate { if (!Filling) KeyPicked(); };
            }
            keyList = Ui.Combo(keyPanel, 0, 132, 256);
            keyList.AccessibleName = "Key";
            keyList.Items.Add("(no other key)");
            foreach (KeyInfo key in KeyTable.Keys) keyList.Items.Add(key);
            keyList.SelectedIndexChanged += delegate { if (!Filling) KeyPicked(); };

            // Mouse button, media key and DPI are each one choice from a list.
            listPanel = AddPanel();
            choicesLabel = Ui.Label(listPanel, "", 0, 0, 256, 18);
            choices = Ui.Combo(listPanel, 0, 20, 256);
            choices.SelectedIndexChanged += delegate { if (!Filling) ChoicePicked(); };

            // Macro
            macroPanel = AddPanel();
            Ui.Label(macroPanel, "Macro:", 0, 0, 256, 18);
            macroList = Ui.Combo(macroPanel, 0, 20, 256);
            macroList.AccessibleName = "Macro";
            macroList.SelectedIndexChanged += delegate { if (!Filling) MacroPicked(); };
            Ui.Label(macroPanel, "Play it:", 0, 56, 256, 18);
            repeatList = Ui.Combo(macroPanel, 0, 76, 176);
            repeatList.AccessibleName = "How often it plays";
            repeatList.Items.AddRange(new object[] { "A number of times", "While the button is held", "Until a key is pressed" });
            repeatList.SelectedIndexChanged += delegate { if (!Filling) MacroPicked(); };
            repeatCount = Ui.Number(macroPanel, 184, 76, 72, 1, ButtonAction.MaxRepeat, 1);
            repeatCount.AccessibleName = "Number of times";
            repeatCount.ValueChanged += delegate { if (!Filling) MacroPicked(); };

            // Rapid clicks
            rapidPanel = AddPanel();
            Ui.Label(rapidPanel, "Left clicks per press:", 0, 2, 150, 18);
            rapidCount = Ui.Number(rapidPanel, 176, 0, 80, 1, 3, 1);
            rapidCount.AccessibleName = "Left clicks per press";
            rapidCount.ValueChanged += delegate { if (!Filling) RapidPicked(); };
            Ui.Label(rapidPanel, "Gap (lower is faster):", 0, 36, 150, 18);
            rapidGap = Ui.Number(rapidPanel, 176, 34, 80, 3, 255, 1);
            rapidGap.AccessibleName = "Gap between clicks";
            rapidGap.ValueChanged += delegate { if (!Filling) RapidPicked(); };

            notePanel = AddPanel();
            note = Ui.Label(notePanel, "", 0, 0, 256, 80);

            problem = Ui.Label(editGroup, "", 12, 338, 256, 54);
            undo = Ui.Button(editGroup, "Undo this button", 12, 404, 130, 28, UndoButton);
            slot = 0;
        }

        private Panel AddPanel()
        {
            Panel panel = new Panel();
            panel.Bounds = Ui.R(12, 124, 256, 206);
            editGroup.Controls.Add(panel);
            return panel;
        }

        private void AddTile(Control parent, int buttonSlot, string caption, int x, int y, int width, int height)
        {
            Tile tile = new Tile();
            tile.Tag = caption;
            tile.Bounds = Ui.R(x, y, width, height);
            tile.Click += delegate { Select(buttonSlot); };
            parent.Controls.Add(tile);
            tiles.Add(buttonSlot, tile);
        }

        private void Select(int buttonSlot)
        {
            slot = buttonSlot;
            ShowEdit();
        }

        private static string NameOf(int buttonSlot)
        {
            foreach (ButtonInfo button in MouseImage.Buttons) if (button.Slot == buttonSlot) return button.Name;
            return "";
        }

        protected override void Fill()
        {
            MouseImage edit = Editor.Edit, mouse = Editor.Mouse;
            bool chosenChanged = false;
            foreach (KeyValuePair<int, Tile> pair in tiles)
            {
                string words = edit.GetButton(pair.Key).Describe(edit);
                bool changed = words != mouse.GetButton(pair.Key).Describe(mouse) || !SameButton(edit, mouse, pair.Key);
                Tile tile = pair.Value;
                tile.Text = tile.Tag + (changed ? " *" : "") + "\n" + words;
                tile.Checked = pair.Key == slot;
                tile.AccessibleName = NameOf(pair.Key) + ": " + words + (changed ? ", changed" : "");
                if (tile.Checked) chosenChanged = changed;
            }

            ButtonAction action = edit.GetButton(slot);
            editGroup.Text = NameOf(slot);
            now.Text = chosenChanged
                ? "On the mouse now: " + mouse.GetButton(slot).Describe(mouse)
                : "This is what the mouse has now.";
            undo.Enabled = chosenChanged;
            problem.Text = "";
            kind.SelectedIndex = Array.IndexOf(KindOrder, action.Kind); // -1 for something unknown
            ShowPanel(action.Kind);
            FillPanel(action);
        }

        private static bool SameButton(MouseImage a, MouseImage b, int buttonSlot)
        {
            ButtonAction first = a.GetButton(buttonSlot), second = b.GetButton(buttonSlot);
            byte[] one = first.EncodeRecord(), two = second.EncodeRecord();
            return first.Kind == second.Kind && one[0] == two[0] && one[1] == two[1] && one[2] == two[2];
        }

        private void ShowPanel(ActionKind which)
        {
            keyPanel.Visible = which == ActionKind.Key;
            listPanel.Visible = which == ActionKind.Click || which == ActionKind.Media || which == ActionKind.Dpi;
            macroPanel.Visible = which == ActionKind.Macro;
            rapidPanel.Visible = which == ActionKind.RapidClicks;
            notePanel.Visible = !keyPanel.Visible && !listPanel.Visible && !macroPanel.Visible && !rapidPanel.Visible;
        }

        private void FillPanel(ButtonAction action)
        {
            switch (action.Kind)
            {
                case ActionKind.Key:
                    for (int i = 0; i < OfferedModifiers.Length; i++)
                        modifierChecks[i].Checked = (action.Modifiers & OfferedModifiers[i]) != 0;
                    KeyInfo key = KeyTable.ByUsage(action.KeyUsage);
                    if (key != null) keyList.SelectedItem = key;
                    else keyList.SelectedIndex = action.KeyUsage == 0 ? 0 : -1;
                    break;
                case ActionKind.Click:
                    FillChoices("Mouse button:", Array.ConvertAll(ClickOrder,
                        new Converter<ClickKind, object>(ButtonAction.ClickName)),
                        ButtonAction.ClickName(action.Click));
                    break;
                case ActionKind.Media:
                    FillChoices("Media key:", KeyTable.Media, KeyTable.MediaName(action.MediaUsage));
                    break;
                case ActionKind.Dpi:
                    FillChoices("Change it to:", new object[] { "DPI up", "DPI down", "Next DPI level" }, ButtonAction.DpiName(action.Dpi));
                    break;
                case ActionKind.Macro:
                    FillMacros(action.MacroIndex);
                    repeatList.SelectedIndex = action.Repeat == ButtonAction.RepeatWhileHeld ? 1
                        : action.Repeat == ButtonAction.RepeatUntilKey ? 2 : 0;
                    repeatCount.Enabled = repeatList.SelectedIndex == 0;
                    if (repeatCount.Enabled) repeatCount.Value = action.Repeat;
                    break;
                case ActionKind.RapidClicks:
                    rapidCount.Value = Math.Max(rapidCount.Minimum, Math.Min(rapidCount.Maximum, action.Count));
                    rapidGap.Value = Math.Max(rapidGap.Minimum, Math.Min(rapidGap.Maximum, action.Gap));
                    break;
                case ActionKind.Other:
                    note.Text = "This button is set to " + action.Note + ". It stays as it is unless you choose something above.";
                    break;
                case ActionKind.Nothing:
                    note.Text = "Pressing this button does nothing.";
                    break;
                case ActionKind.PollingCycle:
                    note.Text = "Each press moves to the next polling rate.";
                    break;
                case ActionKind.LightToggle:
                    note.Text = "Each press turns the logo light on or off.";
                    break;
            }
        }

        private void FillChoices(string label, object[] items, string chosen)
        {
            choicesLabel.Text = label;
            choices.AccessibleName = label;
            choices.Items.Clear();
            choices.Items.AddRange(items);
            for (int i = 0; i < choices.Items.Count; i++)
                if (choices.Items[i].ToString() == chosen) choices.SelectedIndex = i;
        }

        private void FillMacros(int chosen)
        {
            macroList.Items.Clear();
            for (int i = 0; i < MouseImage.MacroCount; i++)
            {
                Macro macro = Editor.Edit.GetMacro(i);
                macroList.Items.Add((i + 1) + "  " + (macro != null ? macro.Name : "(empty)"));
            }
            macroList.SelectedIndex = chosen;
        }

        // ---- edits ----

        private void Set(ButtonAction action)
        {
            Editor.Edit.SetButton(slot, action);
            Editor.EditChanged();
        }

        private void KindPicked()
        {
            if (kind.SelectedIndex < 0) return;
            ButtonAction before = Editor.Mouse.GetButton(slot);
            if (before.Kind == KindOrder[kind.SelectedIndex] && before.Kind != ActionKind.Macro)
            {
                UndoButton(); // back to the kind it had, so back to what it was
                return;
            }
            switch (KindOrder[kind.SelectedIndex])
            {
                case ActionKind.Key: Set(ButtonAction.ForKey(Modifiers.None, KeyTable.ByName("F13").Usage)); break;
                case ActionKind.Click: Set(ButtonAction.ForClick(ClickOrder[0])); break;
                case ActionKind.Media: Set(ButtonAction.ForMedia(KeyTable.Media[0].Usage)); break;
                case ActionKind.Dpi: Set(ButtonAction.ForDpi(DpiMove.Up)); break;
                case ActionKind.RapidClicks: Set(ButtonAction.ForRapidClicks(3, 50)); break;
                case ActionKind.PollingCycle: Set(ButtonAction.ForPollingCycle()); break;
                case ActionKind.LightToggle: Set(ButtonAction.ForLightToggle()); break;
                case ActionKind.Nothing: Set(ButtonAction.Nothing()); break;
                case ActionKind.Macro: PickFirstMacro(); break;
            }
        }

        private void PickFirstMacro()
        {
            for (int i = 0; i < MouseImage.MacroCount; i++)
                if (Editor.Edit.GetMacro(i) != null)
                {
                    Set(ButtonAction.ForMacro(i, 1));
                    return;
                }
            ShowEdit();
            problem.Text = "There are no macros yet. Make one on the Macros page first.";
        }

        private void KeyPicked()
        {
            Modifiers modifiers = Modifiers.None;
            for (int i = 0; i < OfferedModifiers.Length; i++) if (modifierChecks[i].Checked) modifiers |= OfferedModifiers[i];
            KeyInfo key = keyList.SelectedItem as KeyInfo;
            TryKey(modifiers, key != null ? key.Usage : 0);
        }

        private void TryKey(Modifiers modifiers, int usage)
        {
            string wrong = ButtonAction.KeyProblem(modifiers, usage);
            if (wrong == null) Set(ButtonAction.ForKey(modifiers, usage));
            else
            {
                ShowEdit();
                problem.Text = wrong;
            }
        }

        private Modifiers held;
        private bool usedWithKey;

        private void Captured(byte kindOfKey, int usage, bool down)
        {
            if (kindOfKey == EventKind.Modifier)
            {
                // The left and right ones count as the same here.
                Modifiers one = (Modifiers)(usage > 0x0F ? usage >> 4 : usage);
                if (down)
                {
                    if (held == Modifiers.None) usedWithKey = false;
                    held |= one;
                }
                else
                {
                    if (!usedWithKey && held != Modifiers.None)
                    {
                        usedWithKey = true;
                        TryKey(held, 0); // a modifier by itself, such as Shift
                    }
                    held &= ~one;
                }
            }
            else if (down)
            {
                usedWithKey = true;
                TryKey(held, usage);
            }
        }

        private void ChoicePicked()
        {
            if (choices.SelectedIndex < 0) return;
            switch (Editor.Edit.GetButton(slot).Kind)
            {
                case ActionKind.Click:
                    Set(ButtonAction.ForClick(ClickOrder[choices.SelectedIndex]));
                    break;
                case ActionKind.Media:
                    Set(ButtonAction.ForMedia(((MediaInfo)choices.SelectedItem).Usage));
                    break;
                case ActionKind.Dpi:
                    Set(ButtonAction.ForDpi(new[] { DpiMove.Up, DpiMove.Down, DpiMove.Cycle }[choices.SelectedIndex]));
                    break;
            }
        }

        private void MacroPicked()
        {
            if (macroList.SelectedIndex < 0 || repeatList.SelectedIndex < 0) return;
            if (Editor.Edit.GetMacro(macroList.SelectedIndex) == null)
            {
                ShowEdit();
                problem.Text = "That macro is empty.";
                return;
            }
            int repeat = repeatList.SelectedIndex == 1 ? ButtonAction.RepeatWhileHeld
                : repeatList.SelectedIndex == 2 ? ButtonAction.RepeatUntilKey : (int)repeatCount.Value;
            Set(ButtonAction.ForMacro(macroList.SelectedIndex, repeat));
        }

        private void RapidPicked()
        {
            Set(ButtonAction.ForRapidClicks((int)rapidCount.Value, (int)rapidGap.Value));
        }

        private void UndoButton()
        {
            Editor.Edit.CopyButton(slot, Editor.Mouse);
            Editor.EditChanged();
        }
    }
}
