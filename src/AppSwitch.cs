using System;
using System.Collections.Generic;

namespace Click
{
    /// <summary>One thing to send to Windows: a key going down or up, or a mouse button.</summary>
    public struct Stroke
    {
        public bool Mouse;
        public int Code;       // a Windows key number, or the mouse button as a ClickKind
        public bool Extended;  // one of the keys added to the original keyboard, such as the arrows
        public bool Down;

        public override string ToString() { return (Mouse ? "m" : "") + Code.ToString("x2") + (Down ? " down" : " up"); }
    }

    /// <summary>The parts of Windows that the switching needs, so that the tests can stand in for them.</summary>
    public interface IDesktop : IDisposable
    {
        /// <summary>The program in front, without .exe, or null when there is none to name.</summary>
        string ProgramInFront();

        /// <summary>Asks Windows to pass a combination to this app instead of the program in front.</summary>
        bool Catch(int number, Modifiers modifiers, int key);
        void LetGo(int number);

        Modifiers HeldNow();
        void Send(List<Stroke> strokes);

        /// <summary>A caught combination was pressed.</summary>
        event Action<int> Caught;
        event Action FrontChanged;
    }

    /// <summary>
    /// Catches the thumb buttons' combinations and does what the profile of the program in front
    /// says. While a program that is to be left alone is in front, nothing is caught and nothing
    /// is sent: Windows hands it the mouse's keys as if this app weren't there.
    /// </summary>
    public sealed class AppSwitch : IDisposable
    {
        private const int WaitMs = 200;

        private struct Waiting
        {
            public ButtonAction Action;
            public DateTime Until;
        }

        private readonly IDesktop desktop;
        private readonly System.Windows.Forms.Timer soon = new System.Windows.Forms.Timer();
        private readonly Queue<Waiting> queue = new Queue<Waiting>();
        private readonly List<int> caught = new List<int>();
        private AppSettings settings;
        private Modifiers caughtWith;

        public string Front { get; private set; }
        public AppProfile Now { get; private set; }
        public bool Catching { get { return caught.Count > 0; } }

        /// <summary>Buttons whose combination another program already took.</summary>
        public readonly List<int> Taken = new List<int>();

        public event Action Changed;

        public AppSwitch(IDesktop desktop)
        {
            this.desktop = desktop;
            desktop.Caught += Pressed;
            desktop.FrontChanged += Look;
            soon.Interval = 10;
            soon.Tick += delegate { Step(DateTime.UtcNow); };
        }

        /// <summary>Takes the settings as they are now. Call it again after every change.</summary>
        public void Use(AppSettings next)
        {
            settings = next;
            StopCatching();
            Look();
        }

        /// <summary>Sees which program is in front and catches or lets go accordingly.</summary>
        public void Look()
        {
            if (settings == null) return;
            Front = desktop.ProgramInFront();
            Now = settings.For(Front);
            // Without a name it might be a game, so then nothing is caught either.
            bool want = settings.On && Front != null && !Now.LeaveAlone;
            if (!want)
            {
                StopCatching();
                queue.Clear();
            }
            else if (!Catching) StartCatching();
            if (Changed != null) Changed();
        }

        private void StartCatching()
        {
            Taken.Clear();
            caughtWith = AppSettings.SignalModifiers(settings.FreeKey);
            for (int i = 0; i < ButtonMap.ButtonCount; i++)
            {
                int key = (int)KeyTable.ByUsage(settings.Signal(i).KeyUsage).Windows;
                if (desktop.Catch(i, caughtWith, key)) caught.Add(i);
                else Taken.Add(i);
            }
        }

        private void StopCatching()
        {
            foreach (int number in caught) desktop.LetGo(number);
            caught.Clear();
            Taken.Clear();
        }

        private void Pressed(int button)
        {
            Look(); // the program in front may have changed a moment ago
            if (!caught.Contains(button)) return;

            // Otherwise a program could take the Alt that is about to be let go for a wish to open its menu.
            desktop.Send(Strokes.Tap(Strokes.Unused));
            ButtonAction action = Now.Actions[button];
            if (action.Kind == ActionKind.Nothing) return;
            queue.Enqueue(new Waiting { Action = action, Until = DateTime.UtcNow.AddMilliseconds(WaitMs) });
            soon.Start();
        }

        /// <summary>
        /// Sends what is waiting once the mouse has let go of its own Ctrl, Alt or Shift, because
        /// those would mix with it. If that takes too long they are let go here.
        /// </summary>
        public void Step(DateTime now)
        {
            while (queue.Count > 0)
            {
                Modifiers held = desktop.HeldNow();
                if (held != Modifiers.None && now < queue.Peek().Until) return;
                Look();
                if (queue.Count == 0) break; // a game came to the front meanwhile
                desktop.Send(Strokes.For(queue.Dequeue().Action, held));
            }
            soon.Stop();
        }

        public void Dispose()
        {
            soon.Dispose();
            StopCatching();
            desktop.Dispose();
        }
    }

    /// <summary>Turns an action into what Windows has to be sent for it.</summary>
    public static class Strokes
    {
        /// <summary>A key number that Windows gives no meaning.</summary>
        public const int Unused = 0xE8;

        private static readonly int[] ModifierKeys = { 0xA2, 0xA0, 0xA4, 0x5B, 0xA3, 0xA1, 0xA5, 0x5C }; // as in KeyTable.AllModifiers

        public static List<Stroke> Tap(int key)
        {
            List<Stroke> list = new List<Stroke>();
            list.Add(Key(key, true));
            list.Add(Key(key, false));
            return list;
        }

        public static List<Stroke> For(ButtonAction action, Modifiers letGo)
        {
            List<Stroke> list = new List<Stroke>();
            AddModifiers(list, letGo, false);
            switch (action.Kind)
            {
                case ActionKind.Key:
                    AddModifiers(list, action.Modifiers, true);
                    if (action.KeyUsage != 0)
                    {
                        list.Add(KeyOf(action.KeyUsage, true));
                        list.Add(KeyOf(action.KeyUsage, false));
                    }
                    AddModifiers(list, action.Modifiers, false);
                    break;
                case ActionKind.Media:
                    list.Add(new Stroke { Code = MediaKey(action.MediaUsage), Extended = true, Down = true });
                    list.Add(new Stroke { Code = MediaKey(action.MediaUsage), Extended = true, Down = false });
                    break;
                case ActionKind.Click:
                    list.Add(new Stroke { Mouse = true, Code = (int)action.Click, Down = true });
                    list.Add(new Stroke { Mouse = true, Code = (int)action.Click, Down = false });
                    break;
            }
            return list;
        }

        private static void AddModifiers(List<Stroke> list, Modifiers modifiers, bool down)
        {
            for (int i = 0; i < ModifierKeys.Length; i++)
                if ((modifiers & KeyTable.AllModifiers[i]) != 0) list.Add(Key(ModifierKeys[i], down));
        }

        private static Stroke KeyOf(int usage, bool down)
        {
            if (usage == 0x58) return new Stroke { Code = 0x0D, Extended = true, Down = down }; // the number pad's Enter
            return Key((int)KeyTable.ByUsage(usage).Windows, down);
        }

        private static Stroke Key(int code, bool down) { return new Stroke { Code = code, Extended = IsExtended(code), Down = down }; }

        private static bool IsExtended(int code)
        {
            return code >= 0x21 && code <= 0x28 || code == 0x2C || code == 0x2D || code == 0x2E || // paging, arrows, Print Screen, Insert, Delete
                code >= 0x5B && code <= 0x5D || code == 0x6F || code == 0x90 || code == 0xA3 || code == 0xA5; // Win, Menu, Num /, Num Lock, right Ctrl and Alt
        }

        /// <summary>Windows' own number for a media key.</summary>
        public static int MediaKey(int usage)
        {
            switch (usage)
            {
                case 0x00CD: return 0xB3;
                case 0x00B5: return 0xB0;
                case 0x00B6: return 0xB1;
                case 0x00B7: return 0xB2;
                case 0x00E2: return 0xAD;
                case 0x00E9: return 0xAF;
                case 0x00EA: return 0xAE;
                case 0x0183: return 0xB5;
                case 0x018A: return 0xB4;
                case 0x0192: return 0xB7;
                case 0x0194: return 0xB6;
                case 0x0223: return 0xAC;
                case 0x0221: return 0xAA;
                case 0x0224: return 0xA6;
                case 0x0225: return 0xA7;
                case 0x0226: return 0xA9;
                case 0x0227: return 0xA8;
                case 0x022A: return 0xAB;
                default: return Unused;
            }
        }
    }
}
