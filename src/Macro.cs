using System;
using System.Collections.Generic;
using System.Text;

namespace Click
{
    /// <summary>One press or release in a macro, and the pause after it.</summary>
    public sealed class MacroStep
    {
        /// <summary>One of the press kinds in EventKind.</summary>
        public byte Kind;
        public int Usage;
        public bool Press;
        public int PauseMs;

        public MacroStep(byte kind, int usage, bool press, int pauseMs)
        {
            Kind = kind;
            Usage = usage;
            Press = press;
            PauseMs = pauseMs;
        }

        public string InputName
        {
            get
            {
                switch (Kind)
                {
                    case EventKind.Modifier: return KeyTable.ModifierName((Modifiers)Usage);
                    case EventKind.Media: return KeyTable.MediaName(Usage);
                    case EventKind.Mouse:
                        return Enum.IsDefined(typeof(ClickKind), Usage)
                            ? "Mouse " + ((ClickKind)Usage).ToString().ToLowerInvariant()
                            : "Mouse button " + Usage.ToString("x2");
                    default: return KeyTable.KeyName(Usage);
                }
            }
        }

        public MacroStep Clone() { return new MacroStep(Kind, Usage, Press, PauseMs); }
    }

    /// <summary>
    /// A named list of presses, releases and pauses. In the mouse it takes 384 bytes:
    ///
    ///   00        length of the name in bytes
    ///   01 to 1d  the name, two bytes a letter
    ///   1e, 1f    number of steps, high byte first
    ///   20 on     5 bytes a step: kind, key (low byte first), pause in ms (high byte first)
    ///   last      checksum of everything from 1e on
    /// </summary>
    public sealed class Macro
    {
        public const int Size = 0x180;
        public const int MaxName = 14;
        public const int MaxSteps = 70;
        public const int MaxPause = 65535;

        /// <summary>The pause stored after a step when none is asked for.</summary>
        public const int DefaultPause = 3;

        private const int StepsAt = 0x1E;

        public string Name;
        public readonly List<MacroStep> Steps = new List<MacroStep>();

        public Macro(string name) { Name = name; }

        public Macro Clone()
        {
            Macro copy = new Macro(Name);
            foreach (MacroStep step in Steps) copy.Steps.Add(step.Clone());
            return copy;
        }

        /// <summary>Why this macro cannot be stored, or null if it can.</summary>
        public string Problem()
        {
            if (string.IsNullOrEmpty(Name) || Name.Trim().Length == 0) return "Give the macro a name.";
            if (Name.Length > MaxName) return "The name can have " + MaxName + " letters at most.";
            if (Steps.Count == 0) return "Add at least one step.";
            if (Steps.Count > MaxSteps) return "A macro can have " + MaxSteps + " steps at most.";

            // A key that never comes up would stay held down in Windows.
            List<string> held = new List<string>();
            foreach (MacroStep step in Steps)
            {
                if (step.PauseMs < 0 || step.PauseMs > MaxPause) return "A pause can be " + MaxPause + " ms at most.";
                string input = step.InputName;
                if (step.Press && !held.Contains(input)) held.Add(input);
                if (!step.Press) held.Remove(input);
            }
            if (held.Count > 0) return held[0] + " is pressed but never released.";
            return null;
        }

        public byte[] Encode()
        {
            string problem = Problem();
            if (problem != null) throw new ArgumentException(problem);

            byte[] data = new byte[Size];
            byte[] name = Encoding.Unicode.GetBytes(Name);
            data[0] = (byte)name.Length;
            Array.Copy(name, 0, data, 1, name.Length);

            int at = StepsAt;
            data[at++] = (byte)(Steps.Count >> 8);
            data[at++] = (byte)Steps.Count;
            foreach (MacroStep step in Steps)
            {
                data[at++] = step.Press ? step.Kind : EventKind.Release(step.Kind);
                data[at++] = (byte)step.Usage;
                data[at++] = (byte)(step.Usage >> 8);
                data[at++] = (byte)(step.PauseMs >> 8);
                data[at++] = (byte)step.PauseMs;
            }
            data[at] = Wire.Checksum(data, StepsAt, at - StepsAt);
            return data;
        }

        /// <summary>How many of the 384 bytes a stored macro uses, or 0 if there is no macro.</summary>
        public static int UsedLength(byte[] data)
        {
            int nameLength = data[0];
            if (nameLength == 0 || nameLength % 2 != 0 || nameLength > MaxName * 2) return 0;
            int count = data[StepsAt] << 8 | data[StepsAt + 1];
            if (count == 0 || count > MaxSteps) return 0;
            return StepsAt + 2 + count * 5 + 1;
        }

        public static Macro Decode(byte[] data)
        {
            int used = UsedLength(data);
            if (used == 0 || data[used - 1] != Wire.Checksum(data, StepsAt, used - 1 - StepsAt)) return null;
            Macro macro = new Macro(Encoding.Unicode.GetString(data, 1, data[0]));
            for (int at = StepsAt + 2; at < used - 1; at += 5)
            {
                byte kind = data[at];
                macro.Steps.Add(new MacroStep(EventKind.Press(kind), data[at + 1] | data[at + 2] << 8,
                    EventKind.IsPress(kind), data[at + 3] << 8 | data[at + 4]));
            }
            return macro;
        }
    }
}
