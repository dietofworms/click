using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Click
{
    /// <summary>
    /// The Windows calls behind the switching. It asks Windows for twelve key combinations and
    /// sends keys, and it asks which program is in front. It doesn't watch the keyboard, and it
    /// never opens, reads or changes another program.
    /// </summary>
    public sealed class WindowsDesktop : NativeWindow, IDesktop
    {
        private const int WM_HOTKEY = 0x0312;
        private const uint EVENT_SYSTEM_FOREGROUND = 3;
        private static readonly IntPtr MessagesOnly = new IntPtr(-3);

        private readonly FrontCallback callback; // kept here, or it would be cleaned up while Windows still uses it
        private readonly IntPtr watch;
        private uint lastProcess;
        private string lastName;

        public event Action<int> Caught;
        public event Action FrontChanged;

        public WindowsDesktop()
        {
            CreateHandle(new CreateParams { Parent = MessagesOnly });
            callback = delegate { if (FrontChanged != null) FrontChanged(); };
            watch = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, callback, 0, 0, 0);
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == WM_HOTKEY)
            {
                if (Caught != null) Caught((int)message.WParam.ToInt64());
                return;
            }
            base.WndProc(ref message);
        }

        public string ProgramInFront()
        {
            uint process = 0;
            IntPtr window = GetForegroundWindow();
            if (window != IntPtr.Zero) GetWindowThreadProcessId(window, out process);
            if (process == 0) return null;
            if (process != lastProcess)
            {
                lastName = NameOf((int)process);
                lastProcess = lastName != null ? process : 0;
            }
            return lastName;
        }

        /// <summary>Looks the name up in Windows' list of what is running, without opening the program.</summary>
        private static string NameOf(int process)
        {
            string name = null;
            foreach (Process one in Process.GetProcesses())
                using (one)
                    if (one.Id == process) name = one.ProcessName;
            return name;
        }

        public bool Catch(int number, Modifiers modifiers, int key)
        {
            const uint noRepeat = 0x4000;
            uint with = noRepeat;
            if ((modifiers & Modifiers.Alt) != 0) with |= 1;
            if ((modifiers & Modifiers.Ctrl) != 0) with |= 2;
            if ((modifiers & Modifiers.Shift) != 0) with |= 4;
            return RegisterHotKey(Handle, number, with, (uint)key);
        }

        public void LetGo(int number) { UnregisterHotKey(Handle, number); }

        public Modifiers HeldNow()
        {
            Modifiers held = Modifiers.None;
            int[] keys = { 0xA2, 0xA0, 0xA4, 0x5B, 0xA3, 0xA1, 0xA5, 0x5C }; // as in KeyTable.AllModifiers
            for (int i = 0; i < keys.Length; i++) if (GetAsyncKeyState(keys[i]) < 0) held |= KeyTable.AllModifiers[i];
            return held;
        }

        public void Send(List<Stroke> strokes)
        {
            Input[] inputs = new Input[strokes.Count];
            for (int i = 0; i < inputs.Length; i++) inputs[i] = Convert(strokes[i]);
            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input)));
        }

        private static Input Convert(Stroke stroke)
        {
            Input input = new Input();
            if (stroke.Mouse)
            {
                input.Type = 0;
                switch ((ClickKind)stroke.Code)
                {
                    case ClickKind.Left: input.Data.Mouse.Flags = stroke.Down ? 0x02u : 0x04u; break;
                    case ClickKind.Right: input.Data.Mouse.Flags = stroke.Down ? 0x08u : 0x10u; break;
                    case ClickKind.Middle: input.Data.Mouse.Flags = stroke.Down ? 0x20u : 0x40u; break;
                    default:
                        input.Data.Mouse.Flags = stroke.Down ? 0x80u : 0x100u;
                        input.Data.Mouse.Data = (ClickKind)stroke.Code == ClickKind.Back ? 1u : 2u;
                        break;
                }
                return input;
            }
            input.Type = 1;
            input.Data.Key.Code = (ushort)stroke.Code;
            input.Data.Key.Position = (ushort)MapVirtualKey((uint)stroke.Code, 0);
            input.Data.Key.Flags = (stroke.Extended ? 1u : 0u) | (stroke.Down ? 0u : 2u);
            return input;
        }

        public void Dispose()
        {
            if (watch != IntPtr.Zero) UnhookWinEvent(watch);
            DestroyHandle();
        }

        // ---- Windows ----

        [StructLayout(LayoutKind.Sequential)]
        internal struct Input
        {
            public uint Type;
            public InputData Data;
        }

        [StructLayout(LayoutKind.Explicit)]
        internal struct InputData
        {
            [FieldOffset(0)] public MouseData Mouse;
            [FieldOffset(0)] public KeyData Key;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct MouseData
        {
            public int X, Y;
            public uint Data, Flags, Time;
            public IntPtr Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct KeyData
        {
            public ushort Code, Position;
            public uint Flags, Time;
            public IntPtr Extra;
        }

        private delegate void FrontCallback(IntPtr hook, uint what, IntPtr window, int item, int child, uint thread, uint time);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr window, int number, uint modifiers, uint key);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr window, int number);
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint code, uint kind);
        [DllImport("user32.dll")]
        private static extern uint SendInput(uint count, Input[] inputs, int size);
        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, FrontCallback callback, uint process, uint thread, uint flags);
        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hook);
    }
}
