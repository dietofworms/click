using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace Click
{
    /// <summary>The 15 macros: record one, or build it step by step.</summary>
    public sealed class MacrosPage : Page
    {
        private readonly ListView places, steps;
        private int place;
        private readonly TextBox name;
        private readonly NumericUpDown pause;
        private readonly CheckBox keepTiming;
        private readonly KeyCapture recorder;
        private readonly ComboBox input;
        private readonly Button remove, up, down, clear;
        private readonly GroupBox editGroup;
        private readonly Label status;

        // What is being worked on. It moves into the settings as soon as it makes a whole macro.
        private readonly Macro[] drafts = new Macro[MouseImage.MacroCount];
        private readonly Stopwatch clock = new Stopwatch();
        private readonly List<string> heldWhileRecording = new List<string>();

        private sealed class Input
        {
            public byte Kind;
            public int Usage;
            public string Name;
            public override string ToString() { return Name; }
        }

        public MacrosPage(IEditor editor) : base(editor, "Macros")
        {
            GroupBox all = Ui.Group(this, "Macros", 10, 8, 230, 446);
            places = Ui.List(all, 12, 24, 206, 410, "No.:34", "Name:116", "Steps:50");
            places.AccessibleName = "Macros";
            places.SelectedIndexChanged += delegate
            {
                int chosen = Ui.Chosen(places);
                if (Filling || chosen < 0 || chosen == place) return;
                place = chosen;
                ShowEdit();
            };

            editGroup = Ui.Group(this, "", 250, 8, 572, 446);
            Ui.Label(editGroup, "Name:", 14, 27, 50, 18);
            name = Ui.Text(editGroup, 66, 24, 130, Macro.MaxName);
            name.AccessibleName = "Macro name";
            name.TextChanged += delegate { if (!Filling) { Draft.Name = name.Text; Store(); } };
            clear = Ui.Button(editGroup, "Clear macro", 206, 22, 100, 28, ClearMacro);

            steps = Ui.List(editGroup, 14, 60, 292, 338, "Step:66", "Key:128", "Pause after:78");
            steps.AccessibleName = "Steps";
            steps.SelectedIndexChanged += delegate { if (!Filling) StepChosen(); };
            up = Ui.Button(editGroup, "Move up", 14, 406, 84, 28, delegate { MoveStep(-1); });
            down = Ui.Button(editGroup, "Move down", 106, 406, 92, 28, delegate { MoveStep(1); });
            remove = Ui.Button(editGroup, "Remove", 206, 406, 84, 28, RemoveStep);

            Ui.Label(editGroup, "Record:", 324, 27, 230, 18);
            recorder = new KeyCapture();
            recorder.Bounds = Ui.R(324, 48, 234, 60);
            recorder.AccessibleName = "Record keys";
            recorder.Prompt = "Click here and type to add steps";
            recorder.FocusedPrompt = "Recording. Click anywhere else to stop.";
            recorder.KeyMoved += Recorded;
            recorder.LostFocus += delegate { StopRecording(); };
            editGroup.Controls.Add(recorder);
            keepTiming = Ui.Check(editGroup, "Keep my timing", 324, 114, 234);
            keepTiming.Checked = true;

            Ui.Label(editGroup, "Or add one press and release:", 324, 156, 234, 18);
            input = Ui.Combo(editGroup, 324, 176, 160);
            input.AccessibleName = "Key to add";
            FillInputs();
            Ui.Button(editGroup, "Add", 490, 174, 68, 28, AddInput);

            Ui.Label(editGroup, "Pause after the chosen step, in ms:", 324, 222, 234, 18);
            pause = Ui.Number(editGroup, 324, 242, 100, 0, Macro.MaxPause, 10);
            pause.AccessibleName = "Pause after the step in milliseconds";
            pause.ValueChanged += delegate { if (!Filling) PauseChanged(); };

            status = Ui.Label(editGroup, "", 324, 290, 234, 108);
        }

        private void FillInputs()
        {
            foreach (KeyInfo key in KeyTable.Keys)
                input.Items.Add(new Input { Kind = EventKind.Key, Usage = key.Usage, Name = key.Name });
            foreach (ClickKind click in Enum.GetValues(typeof(ClickKind)))
                input.Items.Add(new Input { Kind = EventKind.Mouse, Usage = (int)click, Name = "Mouse " + click.ToString().ToLowerInvariant() });
            foreach (Modifiers one in KeyTable.AllModifiers)
                input.Items.Add(new Input { Kind = EventKind.Modifier, Usage = (int)one, Name = KeyTable.ModifierName(one) });
            input.SelectedIndex = 0;
        }

        private Macro Draft
        {
            get
            {
                if (drafts[place] == null) drafts[place] = new Macro("");
                return drafts[place];
            }
        }

        /// <summary>Forgets work in progress; the settings now come from the mouse again.</summary>
        public void DropDrafts() { Array.Clear(drafts, 0, drafts.Length); }

        /// <summary>Names of macros that were started but are not whole yet.</summary>
        public List<string> Unfinished()
        {
            List<string> list = new List<string>();
            for (int i = 0; i < drafts.Length; i++)
                if (IsStarted(drafts[i]) && drafts[i].Problem() != null) list.Add("Macro " + (i + 1));
            return list;
        }

        private static bool IsStarted(Macro macro)
        {
            return macro != null && (macro.Steps.Count > 0 || !string.IsNullOrEmpty(macro.Name));
        }

        protected override void Fill()
        {
            int chosen = place;
            if (drafts[chosen] == null)
            {
                Macro stored = Editor.Edit.GetMacro(chosen);
                if (stored != null) drafts[chosen] = stored;
            }

            while (places.Items.Count < MouseImage.MacroCount)
                places.Items.Add(new ListViewItem(new[] { (places.Items.Count + 1).ToString(), "", "" }));
            for (int i = 0; i < MouseImage.MacroCount; i++)
            {
                Macro macro = drafts[i] ?? Editor.Edit.GetMacro(i);
                bool started = IsStarted(macro);
                SetCell(places, i, 1, !started ? "(empty)" : macro.Name.Length > 0 ? macro.Name : "(no name)");
                SetCell(places, i, 2, started ? macro.Steps.Count.ToString() : "");
            }
            Ui.Choose(places, place);
            editGroup.Text = "Macro " + (place + 1);

            if (name.Text != Draft.Name) name.Text = Draft.Name;
            FillSteps(Ui.Chosen(steps));
        }

        private static void SetCell(ListView list, int row, int column, string text)
        {
            if (list.Items[row].SubItems[column].Text != text) list.Items[row].SubItems[column].Text = text;
        }

        private static string Steps(int count) { return count + (count == 1 ? " step" : " steps"); }

        private void FillSteps(int chosen)
        {
            bool before = Filling;
            Filling = true;
            steps.BeginUpdate();
            steps.Items.Clear();
            foreach (MacroStep step in Draft.Steps)
                steps.Items.Add(new ListViewItem(new[] { step.Press ? "Press" : "Release", step.InputName, step.PauseMs + " ms" }));
            Ui.Choose(steps, Math.Min(chosen, steps.Items.Count - 1));
            steps.EndUpdate();
            Filling = before;
            StepChosen();

            string problem = Draft.Problem();
            bool started = IsStarted(Draft);
            status.Text = !started ? "Give it a name and record some keys. Then put it on a button on the Buttons page."
                : problem ?? Steps(Draft.Steps.Count) + " of " + Macro.MaxSteps + ". Put it on a button on the Buttons page.";
            clear.Enabled = started;
        }

        private void StepChosen()
        {
            int index = Ui.Chosen(steps);
            remove.Enabled = index >= 0;
            up.Enabled = index > 0;
            down.Enabled = index >= 0 && index < Draft.Steps.Count - 1;
            pause.Enabled = index >= 0;
            bool before = Filling;
            Filling = true;
            pause.Value = index >= 0 ? Draft.Steps[index].PauseMs : 0;
            Filling = before;
        }

        /// <summary>Puts the draft into the settings if it is whole, and shows the result.</summary>
        private void Store()
        {
            if (Draft.Problem() == null) Editor.Edit.SetMacro(place, Draft);
            Editor.EditChanged();
        }

        private void AddStep(byte kind, int usage, bool press, int pauseMs)
        {
            if (Draft.Steps.Count >= Macro.MaxSteps) return;
            Draft.Steps.Add(new MacroStep(kind, usage, press, pauseMs));
            Store();
            Ui.Choose(steps, steps.Items.Count - 1);
        }

        private void AddInput()
        {
            Input chosen = (Input)input.SelectedItem;
            if (Draft.Steps.Count + 2 > Macro.MaxSteps) return;
            Draft.Steps.Add(new MacroStep(chosen.Kind, chosen.Usage, true, 20));
            AddStep(chosen.Kind, chosen.Usage, false, 20);
        }

        private void Recorded(byte kind, int usage, bool press)
        {
            string key = kind + ":" + usage;
            // A key that was already down when recording began has no press to go with its release.
            if (!press && !heldWhileRecording.Contains(key)) return;
            if (press) heldWhileRecording.Add(key);
            else heldWhileRecording.Remove(key);

            // How long the last step lasted is only known now.
            if (clock.IsRunning && Draft.Steps.Count > 0)
                Draft.Steps[Draft.Steps.Count - 1].PauseMs = keepTiming.Checked
                    ? (int)Math.Max(Macro.DefaultPause, Math.Min(Macro.MaxPause, clock.ElapsedMilliseconds))
                    : 20;
            clock.Reset();
            clock.Start();
            AddStep(kind, usage, press, 20);
        }

        private void StopRecording()
        {
            clock.Reset();
            // Keys still down when the box is left will never be seen coming up.
            for (int i = heldWhileRecording.Count - 1; i >= 0; i--)
            {
                string[] parts = heldWhileRecording[i].Split(':');
                AddStep(byte.Parse(parts[0]), int.Parse(parts[1]), false, 20);
            }
            heldWhileRecording.Clear();
        }

        private void PauseChanged()
        {
            int index = Ui.Chosen(steps);
            if (index < 0) return;
            Draft.Steps[index].PauseMs = (int)pause.Value;
            Store();
        }

        private void MoveStep(int by)
        {
            int index = Ui.Chosen(steps);
            MacroStep step = Draft.Steps[index];
            Draft.Steps.RemoveAt(index);
            Draft.Steps.Insert(index + by, step);
            Store();
            Ui.Choose(steps, index + by);
        }

        private void RemoveStep()
        {
            Draft.Steps.RemoveAt(Ui.Chosen(steps));
            Store();
        }

        private void ClearMacro()
        {
            List<string> users = Editor.Edit.ButtonsUsingMacro(place);
            if (users.Count > 0)
            {
                status.Text = "This macro is still on: " + string.Join(", ", users.ToArray()) + ". Give those something else first.";
                return;
            }
            drafts[place] = null;
            if (Editor.Edit.GetMacro(place) != null) Editor.Edit.ClearMacro(place);
            Editor.EditChanged();
        }
    }
}
