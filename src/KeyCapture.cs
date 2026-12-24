using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Click
{
    /// <summary>
    /// A box that catches key presses while it has the focus, and only then. It sees what
    /// Windows sends to this window; it does not watch the keyboard anywhere else.
    /// </summary>
    public sealed class KeyCapture : Control
    {
        private const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;

        /// <summary>Kind (EventKind.Key or EventKind.Modifier), number, and whether it went down.</summary>
        public event Action<byte, int, bool> KeyMoved;

        /// <summary>Keys that are down now, to tell a press from its repeats.</summary>
        private readonly HashSet<int> pressed = new HashSet<int>();

        public string Prompt = "";
        public string FocusedPrompt = "";

        public KeyCapture()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = true;
            Cursor = Cursors.IBeam;
        }

        protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { pressed.Clear(); Invalidate(); base.OnLostFocus(e); }

        /// <summary>Drawn like a text box, with a text box's highlighted edge while it listens.</summary>
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(SystemColors.Window);
            Color edge = Focused ? SystemColors.Highlight : Ui.EdgeColour;
            using (Pen pen = new Pen(edge)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            Rectangle area = Rectangle.Inflate(ClientRectangle, -Ui.S(6), -Ui.S(4));
            TextRenderer.DrawText(e.Graphics, Focused ? FocusedPrompt : Prompt, Font, area,
                Focused ? SystemColors.WindowText : SystemColors.GrayText, TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }

        // Without this, Tab, Enter, Esc and the arrows would move around the window instead.
        public override bool PreProcessMessage(ref Message message)
        {
            return IsKeyMessage(message.Msg) ? false : base.PreProcessMessage(ref message);
        }

        private static bool IsKeyMessage(int number)
        {
            return number == WM_KEYDOWN || number == WM_KEYUP || number == WM_SYSKEYDOWN || number == WM_SYSKEYUP;
        }

        protected override void WndProc(ref Message message)
        {
            if (!IsKeyMessage(message.Msg))
            {
                base.WndProc(ref message);
                return;
            }
            int key = (int)message.WParam.ToInt64();
            int detail = (int)(message.LParam.ToInt64() & 0xFFFFFFFF);
            bool down = message.Msg == WM_KEYDOWN || message.Msg == WM_SYSKEYDOWN;
            int which = key << 1 | (Added(detail) ? 1 : 0);
            bool repeat = down ? !pressed.Add(which) : !pressed.Remove(which) && key != (int)Keys.PrintScreen;
            message.Result = IntPtr.Zero;
            if (repeat || KeyMoved == null) return;

            Modifiers modifier = Modifier(key, detail);
            if (modifier != Modifiers.None)
            {
                KeyMoved(EventKind.Modifier, (int)modifier, down);
                return;
            }
            int usage = Usage(key, detail);
            if (usage == 0) return;
            if (!down && key == (int)Keys.PrintScreen) KeyMoved(EventKind.Key, usage, true); // Windows only sends its release
            KeyMoved(EventKind.Key, usage, down);
        }

        // The second argument of a key message holds the key's position (bits 16 to 23) and
        // whether it is one of the keys added to the original keyboard (bit 24).
        private static int Position(int detail) { return detail >> 16 & 0xFF; }
        private static bool Added(int detail) { return (detail & 1 << 24) != 0; }

        public static Modifiers Modifier(int key, int detail)
        {
            switch ((Keys)key)
            {
                case Keys.ShiftKey: return Position(detail) == 0x36 ? Modifiers.RightShift : Modifiers.Shift;
                case Keys.ControlKey: return Added(detail) ? Modifiers.RightCtrl : Modifiers.Ctrl;
                case Keys.Menu: return Added(detail) ? Modifiers.RightAlt : Modifiers.Alt;
                case Keys.LWin: return Modifiers.Win;
                case Keys.RWin: return Modifiers.RightWin;
                default: return Modifiers.None;
            }
        }

        /// <summary>The USB number of a key, or 0 for one the mouse can't be given from here.</summary>
        public static int Usage(int key, int detail)
        {
            if (key == (int)Keys.Enter && Added(detail)) return 0x58;

            // With Num Lock off the number pad sends the same keys as the arrow block.
            if (!Added(detail) && Position(detail) >= 0x47 && Position(detail) <= 0x53)
            {
                switch ((Keys)key)
                {
                    case Keys.End: return 0x59;
                    case Keys.Down: return 0x5A;
                    case Keys.PageDown: return 0x5B;
                    case Keys.Left: return 0x5C;
                    case Keys.Clear: return 0x5D;
                    case Keys.Right: return 0x5E;
                    case Keys.Home: return 0x5F;
                    case Keys.Up: return 0x60;
                    case Keys.PageUp: return 0x61;
                    case Keys.Insert: return 0x62;
                    case Keys.Delete: return 0x63;
                }
            }
            KeyInfo info = KeyTable.ByWindows((Keys)key);
            return info != null ? info.Usage : 0;
        }
    }
}
