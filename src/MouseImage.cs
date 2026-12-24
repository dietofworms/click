using System;
using System.Collections.Generic;

namespace Click
{
    public enum LightMode { Off = 0, Steady = 1, Breathing = 2, Neon = 3 }

    /// <summary>One stretch of the mouse's memory that is always written as a whole.</summary>
    public sealed class Region
    {
        public readonly string Name;
        public readonly int Address;
        public readonly int Length;

        public Region(string name, int address, int length)
        {
            Name = name;
            Address = address;
            Length = length;
        }
    }

    /// <summary>One of the 16 buttons: its place in memory and its name.</summary>
    public sealed class ButtonInfo
    {
        public readonly int Slot;
        public readonly string Name;
        public ButtonInfo(int slot, string name) { Slot = slot; Name = name; }
    }

    /// <summary>
    /// A copy of the mouse's settings memory, with the settings read out of it and written into it.
    ///
    ///   0000        polling rate, checksum
    ///   0002        DPI level byte, checksum (the published notes disagree on what it means,
    ///               so it is shown and backed up, never changed)
    ///   0004        which of the two profiles is active
    ///   000c        5 DPI levels: step, step, 0, checksum
    ///   0054        light colour: red, green, blue, checksum
    ///   0058 5a 5c  light mode, brightness, speed: value, checksum
    ///   0060        16 buttons: type, two values, checksum
    ///   0100        16 key slots of 32 bytes, one per button: count, 3 bytes per event, checksum
    ///   0300        15 macros of 384 bytes (see Macro)
    /// </summary>
    public sealed class MouseImage
    {
        public const int Size = 0x300 + MacroCount * Macro.Size;
        public const int MainSize = 0xA0;
        public const int ButtonCount = 16;
        public const int DpiLevels = 5;
        public const int MacroCount = 15;
        public const int SlotSize = 0x20;

        public const int PollingAt = 0x00;
        public const int DpiByteAt = 0x02;
        public const int ProfileAt = 0x04;
        public const int DpiAt = 0x0C;
        public const int ColourAt = 0x54;
        public const int ModeAt = 0x58;
        public const int BrightnessAt = 0x5A;
        public const int SpeedAt = 0x5C;
        public const int ButtonsAt = 0x60;
        public const int SlotsAt = 0x100;
        public const int MacrosAt = 0x300;

        public static readonly int[] PollingRates = { 125, 250, 500, 1000 };

        /// <summary>In the order people think of them; Slot is the order the mouse stores them in.</summary>
        public static readonly ButtonInfo[] Buttons =
        {
            new ButtonInfo(7, "Left click"), new ButtonInfo(6, "Right click"),
            new ButtonInfo(10, "Wheel click"), new ButtonInfo(11, "Fire button"),
            new ButtonInfo(0, "Side 1"), new ButtonInfo(1, "Side 2"), new ButtonInfo(2, "Side 3"),
            new ButtonInfo(3, "Side 4"), new ButtonInfo(4, "Side 5"), new ButtonInfo(5, "Side 6"),
            new ButtonInfo(8, "Side 7"), new ButtonInfo(9, "Side 8"), new ButtonInfo(12, "Side 9"),
            new ButtonInfo(13, "Side 10"), new ButtonInfo(14, "Side 11"), new ButtonInfo(15, "Side 12"),
        };

        public readonly byte[] Data;

        /// <summary>Which bytes really came from the mouse (or from an edit).</summary>
        public readonly bool[] Known;

        public MouseImage()
        {
            Data = new byte[Size];
            Known = new bool[Size];
        }

        public MouseImage Clone()
        {
            MouseImage copy = new MouseImage();
            Array.Copy(Data, copy.Data, Size);
            Array.Copy(Known, copy.Known, Size);
            return copy;
        }

        public void Put(int address, byte[] bytes)
        {
            Array.Copy(bytes, 0, Data, address, bytes.Length);
            for (int i = 0; i < bytes.Length; i++) Known[address + i] = true;
        }

        public byte[] Get(int address, int count)
        {
            byte[] part = new byte[count];
            Array.Copy(Data, address, part, 0, count);
            return part;
        }

        public bool IsKnown(int address, int count)
        {
            for (int i = 0; i < count; i++) if (!Known[address + i]) return false;
            return true;
        }

        public bool SameAs(MouseImage other, int address, int count)
        {
            for (int i = address; i < address + count; i++)
                if (Data[i] != other.Data[i] || Known[i] != other.Known[i]) return false;
            return true;
        }

        // ---- the parts that may be written ----

        /// <summary>
        /// Everything this program may ever write, in writing order: macros and keys go first so
        /// that a button never points at something that is not there yet.
        /// </summary>
        public static readonly List<Region> Regions = BuildRegions();

        private static List<Region> BuildRegions()
        {
            List<Region> list = new List<Region>();
            for (int i = 0; i < MacroCount; i++)
                list.Add(new Region("Macro " + (i + 1), MacrosAt + i * Macro.Size, Macro.Size));
            foreach (ButtonInfo button in Buttons)
                list.Add(new Region(button.Name + " keys", SlotsAt + button.Slot * SlotSize, SlotSize));
            foreach (ButtonInfo button in Buttons)
                list.Add(new Region(button.Name, ButtonsAt + button.Slot * 4, 4));
            for (int i = 0; i < DpiLevels; i++)
                list.Add(new Region("DPI level " + (i + 1), DpiAt + i * 4, 4));
            list.Add(new Region("Polling rate", PollingAt, 2));
            list.Add(new Region("Light colour", ColourAt, 4));
            list.Add(new Region("Light brightness", BrightnessAt, 2));
            list.Add(new Region("Light speed", SpeedAt, 2));
            list.Add(new Region("Light mode", ModeAt, 2));
            return list;
        }

        /// <summary>
        /// Does this memory look like the mouse this program was written for? Lists the settings
        /// whose checksums are wrong; an empty list means everything is where it should be.
        /// </summary>
        public List<string> LayoutProblems()
        {
            List<string> problems = new List<string>();
            CheckSum(problems, "polling rate", PollingAt, 2);
            CheckSum(problems, "DPI level byte", DpiByteAt, 2);
            for (int i = 0; i < DpiLevels; i++) CheckSum(problems, "DPI level " + (i + 1), DpiAt + i * 4, 4);
            CheckSum(problems, "light colour", ColourAt, 4);
            CheckSum(problems, "light mode", ModeAt, 2);
            CheckSum(problems, "light brightness", BrightnessAt, 2);
            CheckSum(problems, "light speed", SpeedAt, 2);
            foreach (ButtonInfo button in Buttons)
                CheckSum(problems, button.Name.ToLowerInvariant(), ButtonsAt + button.Slot * 4, 4);
            if (PollingRate == 0) problems.Add("polling rate value");
            return problems;
        }

        private void CheckSum(List<string> problems, string name, int address, int length)
        {
            if (!IsKnown(address, length) || Data[address + length - 1] != Wire.Checksum(Data, address, length - 1))
                problems.Add(name);
        }

        private void PutClosed(int address, params byte[] values)
        {
            byte[] record = new byte[values.Length + 1];
            Array.Copy(values, record, values.Length);
            record[values.Length] = Wire.Checksum(values, 0, values.Length);
            Put(address, record);
        }

        // ---- settings ----

        /// <summary>1 or 2; 0 if the byte makes no sense.</summary>
        public int Profile { get { return Data[ProfileAt] <= 1 ? Data[ProfileAt] + 1 : 0; } }

        /// <summary>In Hz; 0 if the byte makes no sense.</summary>
        public int PollingRate
        {
            get
            {
                byte code = Data[PollingAt];
                return code == 1 || code == 2 || code == 4 || code == 8 ? 1000 / code : 0;
            }
            set
            {
                if (Array.IndexOf(PollingRates, value) < 0) throw new ArgumentOutOfRangeException("value");
                PutClosed(PollingAt, (byte)(1000 / value));
            }
        }

        public int GetDpi(int level) { return Dpi.FromCode(Data[DpiAt + level * 4]); }

        public void SetDpi(int level, int dpi)
        {
            if (GetDpi(level) == dpi) return; // leaves an in-between step number as it was
            byte code = Dpi.ToCode(dpi);
            PutClosed(DpiAt + level * 4, code, code, 0);
        }

        public LightMode Light
        {
            get { return (LightMode)Math.Min((int)Data[ModeAt], 3); }
            set { PutClosed(ModeAt, (byte)value); }
        }

        public System.Drawing.Color LightColour
        {
            get { return System.Drawing.Color.FromArgb(Data[ColourAt], Data[ColourAt + 1], Data[ColourAt + 2]); }
            set { PutClosed(ColourAt, value.R, value.G, value.B); }
        }

        /// <summary>1 to 255.</summary>
        public int Brightness
        {
            get { return Data[BrightnessAt]; }
            set { PutClosed(BrightnessAt, (byte)Math.Max(1, Math.Min(255, value))); }
        }

        /// <summary>1 to 5.</summary>
        public int LightSpeed
        {
            get { return Data[SpeedAt]; }
            set { PutClosed(SpeedAt, (byte)Math.Max(1, Math.Min(5, value))); }
        }

        public ButtonAction GetButton(int slot)
        {
            return ButtonAction.Decode(Get(ButtonsAt + slot * 4, 4), Get(SlotsAt + slot * SlotSize, SlotSize));
        }

        public void SetButton(int slot, ButtonAction action)
        {
            byte[] keys = action.EncodeKeys();
            if (keys != null) Put(SlotsAt + slot * SlotSize, keys);
            PutClosed(ButtonsAt + slot * 4, action.EncodeRecord());
        }

        /// <summary>Copies one button's setting back from another image.</summary>
        public void CopyButton(int slot, MouseImage from)
        {
            CopyRange(ButtonsAt + slot * 4, 4, from);
            CopyRange(SlotsAt + slot * SlotSize, SlotSize, from);
        }

        public void CopyRange(int address, int count, MouseImage from)
        {
            Array.Copy(from.Data, address, Data, address, count);
            Array.Copy(from.Known, address, Known, address, count);
        }

        /// <summary>The macro in a place, or null if the place is empty.</summary>
        public Macro GetMacro(int index)
        {
            return Macro.Decode(Get(MacrosAt + index * Macro.Size, Macro.Size));
        }

        public void SetMacro(int index, Macro macro)
        {
            Put(MacrosAt + index * Macro.Size, macro.Encode());
        }

        public void ClearMacro(int index)
        {
            byte[] blank = new byte[Macro.Size];
            for (int i = 0; i < blank.Length; i++) blank[i] = 0xFF;
            Put(MacrosAt + index * Macro.Size, blank);
        }

        public string MacroName(int index)
        {
            Macro macro = index < MacroCount ? GetMacro(index) : null;
            return macro != null ? macro.Name : "Macro " + (index + 1) + " (empty)";
        }

        public List<string> ButtonsUsingMacro(int index)
        {
            List<string> names = new List<string>();
            foreach (ButtonInfo button in Buttons)
            {
                ButtonAction action = GetButton(button.Slot);
                if (action.Kind == ActionKind.Macro && action.MacroIndex == index) names.Add(button.Name);
            }
            return names;
        }

        /// <summary>True when some button still does an ordinary left click.</summary>
        public bool HasLeftClick()
        {
            foreach (ButtonInfo button in Buttons)
            {
                ButtonAction action = GetButton(button.Slot);
                if (action.Kind == ActionKind.Click && action.Click == ClickKind.Left) return true;
            }
            return false;
        }
    }
}
