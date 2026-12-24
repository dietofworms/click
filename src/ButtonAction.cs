using System;
using System.Collections.Generic;

namespace Click
{
    public enum ActionKind { Nothing, Click, Dpi, RapidClicks, Key, Media, Macro, PollingCycle, LightToggle, Other }

    public enum ClickKind { Left = 0x01, Right = 0x02, Middle = 0x04, Back = 0x08, Forward = 0x10 }

    public enum DpiMove { Cycle = 1, Up = 2, Down = 3 }

    /// <summary>Kinds of key event. A release is the same kind with 0x40 in place of 0x80.</summary>
    public static class EventKind
    {
        public const byte Modifier = 0x80;
        public const byte Key = 0x81;
        public const byte Media = 0x82;
        public const byte Mouse = 0x84;

        public static byte Release(byte press) { return (byte)(press & 0x0F | 0x40); }
        public static bool IsPress(byte kind) { return (kind & 0x80) != 0; }
        public static byte Press(byte kind) { return (byte)(kind & 0x0F | 0x80); }
    }

    /// <summary>What one button does, and how the mouse stores that.</summary>
    public sealed class ButtonAction
    {
        // The first byte of a button's record.
        private const byte TypeNothing = 0, TypeClick = 1, TypeDpi = 2, TypeRapid = 4,
            TypeKeys = 5, TypeMacro = 6, TypePolling = 7, TypeLight = 8;

        public const int RepeatWhileHeld = 0xFE;
        public const int RepeatUntilKey = 0xFF;
        public const int MaxRepeat = 0xFD;

        /// <summary>A button can hold this many presses and releases; the mouse ignores longer lists.</summary>
        public const int MaxKeyEvents = 6;

        public ActionKind Kind { get; private set; }
        public ClickKind Click { get; private set; }
        public DpiMove Dpi { get; private set; }
        public int Gap { get; private set; }
        public int Count { get; private set; }
        public Modifiers Modifiers { get; private set; }
        public int KeyUsage { get; private set; }
        public int MediaUsage { get; private set; }
        public int MacroIndex { get; private set; }
        public int Repeat { get; private set; }

        /// <summary>For Other: what is stored, in words.</summary>
        public string Note { get; private set; }

        private byte[] raw;

        private ButtonAction(ActionKind kind) { Kind = kind; }

        public static ButtonAction Nothing() { return new ButtonAction(ActionKind.Nothing); }
        public static ButtonAction ForClick(ClickKind click) { return new ButtonAction(ActionKind.Click) { Click = click }; }
        public static ButtonAction ForDpi(DpiMove move) { return new ButtonAction(ActionKind.Dpi) { Dpi = move }; }
        public static ButtonAction ForPollingCycle() { return new ButtonAction(ActionKind.PollingCycle); }
        public static ButtonAction ForLightToggle() { return new ButtonAction(ActionKind.LightToggle); }
        public static ButtonAction ForMedia(int usage) { return new ButtonAction(ActionKind.Media) { MediaUsage = usage }; }

        public static ButtonAction ForRapidClicks(int count, int gap)
        {
            if (count < 0 || count > 255 || gap < 0 || gap > 255) throw new ArgumentOutOfRangeException();
            return new ButtonAction(ActionKind.RapidClicks) { Count = count, Gap = gap };
        }

        public static ButtonAction ForMacro(int index, int repeat)
        {
            if (index < 0 || index >= MouseImage.MacroCount) throw new ArgumentOutOfRangeException("index");
            if (repeat < 1 || repeat > 255) throw new ArgumentOutOfRangeException("repeat");
            return new ButtonAction(ActionKind.Macro) { MacroIndex = index, Repeat = repeat };
        }

        public static ButtonAction ForKey(Modifiers modifiers, int usage)
        {
            string problem = KeyProblem(modifiers, usage);
            if (problem != null) throw new ArgumentException(problem);
            return new ButtonAction(ActionKind.Key) { Modifiers = modifiers, KeyUsage = usage };
        }

        /// <summary>Why a combination cannot go on a button, or null if it can.</summary>
        public static string KeyProblem(Modifiers modifiers, int usage)
        {
            int pressed = usage != 0 ? 1 : 0;
            foreach (Modifiers one in KeyTable.AllModifiers) if ((modifiers & one) != 0) pressed++;
            if (pressed == 0) return "Pick a key.";
            if (pressed * 2 > MaxKeyEvents)
                return "The mouse only has room for three keys at once here. Use a macro for more.";
            return null;
        }

        // ---- into the mouse ----

        /// <summary>The record without its checksum.</summary>
        public byte[] EncodeRecord()
        {
            switch (Kind)
            {
                case ActionKind.Nothing: return new byte[] { TypeNothing, 0, 0 };
                case ActionKind.Click: return new byte[] { TypeClick, (byte)Click, 0 };
                case ActionKind.Dpi: return new byte[] { TypeDpi, (byte)Dpi, 0 };
                case ActionKind.RapidClicks: return new byte[] { TypeRapid, (byte)Gap, (byte)Count };
                case ActionKind.Key:
                case ActionKind.Media: return new byte[] { TypeKeys, 0, 0 };
                case ActionKind.Macro: return new byte[] { TypeMacro, (byte)MacroIndex, (byte)Repeat };
                case ActionKind.PollingCycle: return new byte[] { TypePolling, 0, 0 };
                case ActionKind.LightToggle: return new byte[] { TypeLight, 0, 0 };
                default: return new byte[] { raw[0], raw[1], raw[2] };
            }
        }

        /// <summary>The button's key slot, for the kinds that use one; otherwise null.</summary>
        public byte[] EncodeKeys()
        {
            List<byte> body = new List<byte>();
            if (Kind == ActionKind.Media)
            {
                body.Add(2);
                AddEvent(body, EventKind.Media, MediaUsage);
                AddEvent(body, EventKind.Release(EventKind.Media), MediaUsage);
            }
            else if (Kind == ActionKind.Key)
            {
                body.Add(0);
                for (int pass = 0; pass < 2; pass++)
                {
                    bool press = pass == 0;
                    foreach (Modifiers one in KeyTable.AllModifiers)
                        if ((Modifiers & one) != 0)
                            AddEvent(body, press ? EventKind.Modifier : EventKind.Release(EventKind.Modifier), (int)one);
                    if (KeyUsage != 0)
                        AddEvent(body, press ? EventKind.Key : EventKind.Release(EventKind.Key), KeyUsage);
                }
                body[0] = (byte)((body.Count - 1) / 3);
            }
            else return null;

            byte[] bytes = body.ToArray();
            body.Add(Wire.Checksum(bytes, 0, bytes.Length));
            return body.ToArray();
        }

        private static void AddEvent(List<byte> body, byte kind, int usage)
        {
            body.Add(kind);
            body.Add((byte)usage);
            body.Add((byte)(usage >> 8));
        }

        // ---- out of the mouse ----

        public static ButtonAction Decode(byte[] record, byte[] slot)
        {
            if (record[3] != Wire.Checksum(record, 0, 3)) return Unknown(record, "something unreadable");
            byte a = record[1], b = record[2];
            switch (record[0])
            {
                case TypeNothing:
                    if (a == 0 && b == 0) return Nothing();
                    break;
                case TypeClick:
                    if (b == 0 && Enum.IsDefined(typeof(ClickKind), (int)a)) return ForClick((ClickKind)a);
                    break;
                case TypeDpi:
                    if (b == 0 && a >= 1 && a <= 3) return ForDpi((DpiMove)a);
                    break;
                case TypeRapid:
                    return ForRapidClicks(b, a);
                case TypeKeys:
                    return DecodeKeys(record, slot);
                case TypeMacro:
                    if (a < MouseImage.MacroCount && b != 0) return ForMacro(a, b);
                    break;
                case TypePolling:
                    if (a == 0 && b == 0) return ForPollingCycle();
                    break;
                case TypeLight:
                    if (a == 0 && b == 0) return ForLightToggle();
                    break;
            }
            return Unknown(record, "something this app doesn't know");
        }

        private static ButtonAction DecodeKeys(byte[] record, byte[] slot)
        {
            int count = slot[0];
            int length = 1 + count * 3;
            if (count == 0 || length >= slot.Length || slot[length] != Wire.Checksum(slot, 0, length))
                return Unknown(record, "its built-in key");

            if (count == 2 && slot[1] == EventKind.Media && slot[4] == EventKind.Release(EventKind.Media)
                && slot[2] == slot[5] && slot[3] == slot[6])
                return ForMedia(slot[2] | slot[3] << 8);

            // A plain combination: everything goes down (at most one ordinary key), then
            // everything comes up again.
            Modifiers modifiers = Modifiers.None;
            int key = 0;
            int half = count / 2;
            bool plain = count % 2 == 0;
            for (int i = 0; i < count && plain; i++)
            {
                byte kind = slot[1 + i * 3];
                int usage = slot[2 + i * 3] | slot[3 + i * 3] << 8;
                if (EventKind.IsPress(kind) != i < half) plain = false;
                else if (i < half && kind == EventKind.Modifier && usage != 0 && usage <= 0xFF)
                    modifiers |= (Modifiers)usage;
                else if (i < half && kind == EventKind.Key && key == 0 && usage != 0) key = usage;
                else if (i < half) plain = false;
            }
            if (plain && KeyProblem(modifiers, key) == null)
            {
                ButtonAction action = ForKey(modifiers, key);
                if (SameEvents(action.EncodeKeys(), slot)) return action;
            }
            return Unknown(record, "a series of keys");
        }

        /// <summary>Same presses and releases, in any order within each half.</summary>
        private static bool SameEvents(byte[] mine, byte[] slot)
        {
            if (mine[0] != slot[0]) return false;
            List<int> left = new List<int>(), right = new List<int>();
            for (int i = 0; i < mine[0]; i++)
            {
                left.Add(mine[1 + i * 3] << 16 | mine[2 + i * 3] | mine[3 + i * 3] << 8);
                right.Add(slot[1 + i * 3] << 16 | slot[2 + i * 3] | slot[3 + i * 3] << 8);
            }
            left.Sort();
            right.Sort();
            for (int i = 0; i < left.Count; i++) if (left[i] != right[i]) return false;
            return true;
        }

        private static ButtonAction Unknown(byte[] record, string note)
        {
            return new ButtonAction(ActionKind.Other) { raw = (byte[])record.Clone(), Note = note };
        }

        // ---- in words ----

        public string Describe(MouseImage image)
        {
            switch (Kind)
            {
                case ActionKind.Nothing: return "Nothing";
                case ActionKind.Click: return ClickName(Click);
                case ActionKind.Dpi: return DpiName(Dpi);
                case ActionKind.RapidClicks: return Count == 1 ? "1 click" : Count + " rapid clicks";
                case ActionKind.Key: return KeyTable.Combo(Modifiers, KeyUsage);
                case ActionKind.Media: return KeyTable.MediaName(MediaUsage);
                case ActionKind.Macro: return "Macro: " + image.MacroName(MacroIndex);
                case ActionKind.PollingCycle: return "Next polling rate";
                case ActionKind.LightToggle: return "Light on / off";
                default: return char.ToUpperInvariant(Note[0]) + Note.Substring(1);
            }
        }

        public static string ClickName(ClickKind click)
        {
            switch (click)
            {
                case ClickKind.Left: return "Left click";
                case ClickKind.Right: return "Right click";
                case ClickKind.Middle: return "Middle click";
                case ClickKind.Back: return "Back";
                default: return "Forward";
            }
        }

        public static string DpiName(DpiMove move)
        {
            switch (move)
            {
                case DpiMove.Up: return "DPI up";
                case DpiMove.Down: return "DPI down";
                default: return "Next DPI level";
            }
        }

        public static string RepeatName(int repeat)
        {
            if (repeat == RepeatWhileHeld) return "while held";
            if (repeat == RepeatUntilKey) return "until a key is pressed";
            return repeat == 1 ? "once" : repeat + " times";
        }
    }
}
