using System;
using System.Windows.Forms;

namespace Click
{
    /// <summary>Picks a key or a shortcut, by pressing it or by putting it together.</summary>
    public sealed class KeyPicker : Panel
    {
        private static readonly Modifiers[] Offered = { Modifiers.Ctrl, Modifiers.Shift, Modifiers.Alt, Modifiers.Win };

        private readonly KeyCapture capture;
        private readonly CheckBox[] checks = new CheckBox[Offered.Length];
        private readonly ComboBox keyList;
        private bool filling, usedWithKey;
        private Modifiers held;

        /// <summary>Raised when the person picked something, which may not be a combination the mouse can hold.</summary>
        public event Action<Modifiers, int> Picked;

        public KeyPicker()
        {
            Size = Ui.R(0, 0, 256, 164).Size;
            Ui.Label(this, "Press the key or shortcut:", 0, 0, 256, 18);
            capture = new KeyCapture();
            capture.Bounds = Ui.R(0, 20, 256, 48);
            capture.AccessibleName = "Press a key or shortcut";
            capture.Prompt = "Click here first";
            capture.FocusedPrompt = "Press it now";
            capture.KeyMoved += Captured;
            capture.LostFocus += delegate { held = Modifiers.None; };
            Controls.Add(capture);
            Ui.Label(this, "Or put it together:", 0, 82, 256, 18);
            for (int i = 0; i < Offered.Length; i++)
            {
                checks[i] = Ui.Check(this, Offered[i].ToString(), i * 64, 102, 62);
                checks[i].CheckedChanged += delegate { Chosen(); };
            }
            keyList = Ui.Combo(this, 0, 132, 256);
            keyList.AccessibleName = "Key";
            keyList.Items.Add("(no other key)");
            foreach (KeyInfo key in KeyTable.Keys) keyList.Items.Add(key);
            keyList.SelectedIndexChanged += delegate { Chosen(); };
        }

        public void Put(Modifiers modifiers, int usage)
        {
            filling = true;
            for (int i = 0; i < Offered.Length; i++) checks[i].Checked = (modifiers & Offered[i]) != 0;
            KeyInfo key = KeyTable.ByUsage(usage);
            if (key != null) keyList.SelectedItem = key;
            else keyList.SelectedIndex = usage == 0 ? 0 : -1;
            filling = false;
        }

        private void Chosen()
        {
            if (filling) return;
            Modifiers modifiers = Modifiers.None;
            for (int i = 0; i < Offered.Length; i++) if (checks[i].Checked) modifiers |= Offered[i];
            KeyInfo key = keyList.SelectedItem as KeyInfo;
            Raise(modifiers, key != null ? key.Usage : 0);
        }

        private void Raise(Modifiers modifiers, int usage)
        {
            if (Picked != null) Picked(modifiers, usage);
        }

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
                        Raise(held, 0); // a modifier by itself, such as Shift
                    }
                    held &= ~one;
                }
            }
            else if (down)
            {
                usedWithKey = true;
                Raise(held, usage);
            }
        }
    }
}
