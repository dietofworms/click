using System;
using System.Collections.Generic;
using WinKeys = System.Windows.Forms.Keys;

namespace Click
{
    [Flags]
    public enum Modifiers
    {
        None = 0, Ctrl = 1, Shift = 2, Alt = 4, Win = 8,
        RightCtrl = 16, RightShift = 32, RightAlt = 64, RightWin = 128
    }

    /// <summary>One key: its USB number, its name here, and the Windows key that captures it.</summary>
    public sealed class KeyInfo
    {
        public readonly int Usage;
        public readonly string Name;
        public readonly WinKeys Windows;

        public KeyInfo(int usage, string name, WinKeys windows)
        {
            Usage = usage;
            Name = name;
            Windows = windows;
        }

        public override string ToString() { return Name; }
    }

    /// <summary>One media key: its number on USB's "consumer" page and its name here.</summary>
    public sealed class MediaInfo
    {
        public readonly int Usage;
        public readonly string Name;
        public MediaInfo(int usage, string name) { Usage = usage; Name = name; }
        public override string ToString() { return Name; }
    }

    /// <summary>
    /// Key numbers from the public USB HID usage tables (keyboard page 07, consumer page 0C).
    /// </summary>
    public static class KeyTable
    {
        public static readonly List<KeyInfo> Keys = BuildKeys();

        public static readonly MediaInfo[] Media =
        {
            new MediaInfo(0x00CD, "Play / pause"),
            new MediaInfo(0x00B5, "Next track"),
            new MediaInfo(0x00B6, "Previous track"),
            new MediaInfo(0x00B7, "Stop"),
            new MediaInfo(0x00E2, "Mute"),
            new MediaInfo(0x00E9, "Volume up"),
            new MediaInfo(0x00EA, "Volume down"),
            new MediaInfo(0x0183, "Open media player"),
            new MediaInfo(0x018A, "Open email"),
            new MediaInfo(0x0192, "Open calculator"),
            new MediaInfo(0x0194, "Open This PC"),
            new MediaInfo(0x0223, "Browser: home"),
            new MediaInfo(0x0221, "Browser: search"),
            new MediaInfo(0x0224, "Browser: back"),
            new MediaInfo(0x0225, "Browser: forward"),
            new MediaInfo(0x0226, "Browser: stop"),
            new MediaInfo(0x0227, "Browser: refresh"),
            new MediaInfo(0x022A, "Browser: favourites"),
        };

        public static readonly Modifiers[] AllModifiers =
        {
            Modifiers.Ctrl, Modifiers.Shift, Modifiers.Alt, Modifiers.Win,
            Modifiers.RightCtrl, Modifiers.RightShift, Modifiers.RightAlt, Modifiers.RightWin
        };

        private static List<KeyInfo> BuildKeys()
        {
            List<KeyInfo> list = new List<KeyInfo>();
            for (int i = 0; i < 26; i++) list.Add(new KeyInfo(0x04 + i, ((char)('A' + i)).ToString(), WinKeys.A + i));
            for (int i = 1; i <= 9; i++) list.Add(new KeyInfo(0x1E + i - 1, i.ToString(), WinKeys.D0 + i));
            list.Add(new KeyInfo(0x27, "0", WinKeys.D0));
            for (int i = 1; i <= 12; i++) list.Add(new KeyInfo(0x3A + i - 1, "F" + i, WinKeys.F1 + i - 1));
            for (int i = 13; i <= 24; i++) list.Add(new KeyInfo(0x68 + i - 13, "F" + i, WinKeys.F1 + i - 1));

            list.Add(new KeyInfo(0x28, "Enter", WinKeys.Enter));
            list.Add(new KeyInfo(0x29, "Esc", WinKeys.Escape));
            list.Add(new KeyInfo(0x2A, "Backspace", WinKeys.Back));
            list.Add(new KeyInfo(0x2B, "Tab", WinKeys.Tab));
            list.Add(new KeyInfo(0x2C, "Space", WinKeys.Space));
            list.Add(new KeyInfo(0x2D, "-", WinKeys.OemMinus));
            list.Add(new KeyInfo(0x2E, "=", WinKeys.Oemplus));
            list.Add(new KeyInfo(0x2F, "[", WinKeys.OemOpenBrackets));
            list.Add(new KeyInfo(0x30, "]", WinKeys.Oem6));
            list.Add(new KeyInfo(0x31, "\\", WinKeys.Oem5));
            list.Add(new KeyInfo(0x33, ";", WinKeys.Oem1));
            list.Add(new KeyInfo(0x34, "'", WinKeys.Oem7));
            list.Add(new KeyInfo(0x35, "`", WinKeys.Oemtilde));
            list.Add(new KeyInfo(0x36, ",", WinKeys.Oemcomma));
            list.Add(new KeyInfo(0x37, ".", WinKeys.OemPeriod));
            list.Add(new KeyInfo(0x38, "/", WinKeys.OemQuestion));
            list.Add(new KeyInfo(0x39, "Caps Lock", WinKeys.CapsLock));
            list.Add(new KeyInfo(0x46, "Print Screen", WinKeys.PrintScreen));
            list.Add(new KeyInfo(0x47, "Scroll Lock", WinKeys.Scroll));
            list.Add(new KeyInfo(0x48, "Pause", WinKeys.Pause));
            list.Add(new KeyInfo(0x49, "Insert", WinKeys.Insert));
            list.Add(new KeyInfo(0x4A, "Home", WinKeys.Home));
            list.Add(new KeyInfo(0x4B, "Page Up", WinKeys.PageUp));
            list.Add(new KeyInfo(0x4C, "Delete", WinKeys.Delete));
            list.Add(new KeyInfo(0x4D, "End", WinKeys.End));
            list.Add(new KeyInfo(0x4E, "Page Down", WinKeys.PageDown));
            list.Add(new KeyInfo(0x4F, "Right", WinKeys.Right));
            list.Add(new KeyInfo(0x50, "Left", WinKeys.Left));
            list.Add(new KeyInfo(0x51, "Down", WinKeys.Down));
            list.Add(new KeyInfo(0x52, "Up", WinKeys.Up));
            list.Add(new KeyInfo(0x65, "Menu", WinKeys.Apps));

            list.Add(new KeyInfo(0x53, "Num Lock", WinKeys.NumLock));
            list.Add(new KeyInfo(0x54, "Num /", WinKeys.Divide));
            list.Add(new KeyInfo(0x55, "Num *", WinKeys.Multiply));
            list.Add(new KeyInfo(0x56, "Num -", WinKeys.Subtract));
            list.Add(new KeyInfo(0x57, "Num +", WinKeys.Add));
            list.Add(new KeyInfo(0x58, "Num Enter", WinKeys.None));
            for (int i = 1; i <= 9; i++) list.Add(new KeyInfo(0x59 + i - 1, "Num " + i, WinKeys.NumPad0 + i));
            list.Add(new KeyInfo(0x62, "Num 0", WinKeys.NumPad0));
            list.Add(new KeyInfo(0x63, "Num .", WinKeys.Decimal));
            return list;
        }

        public static KeyInfo ByUsage(int usage)
        {
            foreach (KeyInfo key in Keys) if (key.Usage == usage) return key;
            return null;
        }

        public static KeyInfo ByWindows(WinKeys code)
        {
            if (code == WinKeys.None) return null;
            foreach (KeyInfo key in Keys) if (key.Windows == code) return key;
            return null;
        }

        public static KeyInfo ByName(string name)
        {
            foreach (KeyInfo key in Keys)
                if (string.Equals(key.Name, name, StringComparison.OrdinalIgnoreCase)) return key;
            return null;
        }

        public static string KeyName(int usage)
        {
            KeyInfo key = ByUsage(usage);
            return key != null ? key.Name : "key " + usage.ToString("x2");
        }

        public static string MediaName(int usage)
        {
            foreach (MediaInfo media in Media) if (media.Usage == usage) return media.Name;
            return "media key " + usage.ToString("x4");
        }

        public static string ModifierName(Modifiers one)
        {
            switch (one)
            {
                case Modifiers.RightCtrl: return "Right Ctrl";
                case Modifiers.RightShift: return "Right Shift";
                case Modifiers.RightAlt: return "Right Alt";
                case Modifiers.RightWin: return "Right Win";
                default: return one.ToString();
            }
        }

        public static string Combo(Modifiers modifiers, int key)
        {
            List<string> parts = new List<string>();
            foreach (Modifiers one in AllModifiers) if ((modifiers & one) != 0) parts.Add(ModifierName(one));
            if (key != 0) parts.Add(KeyName(key));
            return string.Join(" + ", parts.ToArray());
        }
    }
}
