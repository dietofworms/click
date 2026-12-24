using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Click
{
    /// <summary>What the thumb buttons do while one program is in front.</summary>
    public sealed class AppProfile
    {
        public const string Everywhere = "everywhere else";

        /// <summary>The program's file name without .exe, or null for every program without a profile of its own.</summary>
        public readonly string Program;

        /// <summary>The program gets the buttons' own keys, and the app does nothing at all.</summary>
        public bool LeaveAlone;

        public readonly ButtonAction[] Actions = new ButtonAction[ButtonMap.ButtonCount];

        public AppProfile(string program)
        {
            Program = program;
            for (int i = 0; i < Actions.Length; i++) Actions[i] = ButtonAction.Nothing();
        }

        public string Name { get { return Program ?? "Everywhere else"; } }
        public override string ToString() { return Name; }
    }

    /// <summary>
    /// The thumb buttons by program. Each button sends a key combination that nothing else uses,
    /// written to the mouse once. In a game those are the keys to bind. In other programs the app
    /// catches them and does what is chosen here, so the mouse itself is never rewritten.
    /// </summary>
    public sealed class AppSettings
    {
        private const string FirstLine = "Click apps 1";

        /// <summary>
        /// F1 to F12, but Insert in the place of F4: together with Alt that one closes windows,
        /// and no thumb button should ever come near doing that to a game.
        /// </summary>
        private static readonly int[] SignalKeys = { 0x3A, 0x3B, 0x3C, 0x49, 0x3E, 0x3F, 0x40, 0x41, 0x42, 0x43, 0x44, 0x45 };

        /// <summary>The held keys that can go on working together with a thumb button in a game.</summary>
        public static readonly Modifiers[] FreeKeys = { Modifiers.Shift, Modifiers.Ctrl, Modifiers.Alt };

        public bool On;
        public Modifiers FreeKey = Modifiers.Shift;

        /// <summary>The first one is for everywhere else and is always there.</summary>
        public readonly List<AppProfile> Profiles = new List<AppProfile>();

        public AppSettings()
        {
            Profiles.Add(new AppProfile(null));
            Profiles.Add(new AppProfile("Wow") { LeaveAlone = true });
        }

        public AppProfile Default { get { return Profiles[0]; } }

        // ---- the keys that the buttons send ----

        /// <summary>Two of Ctrl, Alt and Shift: the two that aren't the free one.</summary>
        public static Modifiers SignalModifiers(Modifiers free)
        {
            return (Modifiers.Ctrl | Modifiers.Alt | Modifiers.Shift) & ~free;
        }

        public ButtonAction Signal(int button) { return ButtonAction.ForKey(SignalModifiers(FreeKey), SignalKeys[button]); }

        /// <summary>True for a combination that some choice of free key puts on a thumb button.</summary>
        public static bool IsSignal(ButtonAction action)
        {
            if (action.Kind != ActionKind.Key || Array.IndexOf(SignalKeys, action.KeyUsage) < 0) return false;
            foreach (Modifiers free in FreeKeys) if (action.Modifiers == SignalModifiers(free)) return true;
            return false;
        }

        /// <summary>How many of the twelve buttons already send their combination.</summary>
        public int SignalsIn(MouseImage image)
        {
            int count = 0;
            for (int i = 0; i < ButtonMap.ButtonCount; i++)
                if (Same(image.GetButton(ButtonMap.Slots[i]), Signal(i))) count++;
            return count;
        }

        private static bool Same(ButtonAction a, ButtonAction b)
        {
            return a.Kind == b.Kind && a.Modifiers == b.Modifiers && a.KeyUsage == b.KeyUsage;
        }

        /// <summary>
        /// Puts the combinations on the thumb buttons. What a button did before becomes what it
        /// does everywhere else, unless something was already chosen for that.
        /// </summary>
        public void PutSignals(MouseImage edit)
        {
            for (int i = 0; i < ButtonMap.ButtonCount; i++)
            {
                ButtonAction before = edit.GetButton(ButtonMap.Slots[i]);
                if (Default.Actions[i].Kind == ActionKind.Nothing && Problem(before) == null) Default.Actions[i] = before;
                edit.SetButton(ButtonMap.Slots[i], Signal(i));
            }
        }

        /// <summary>Puts what the buttons do everywhere else back into the mouse.</summary>
        public void TakeSignals(MouseImage edit)
        {
            for (int i = 0; i < ButtonMap.ButtonCount; i++) edit.SetButton(ButtonMap.Slots[i], Default.Actions[i]);
        }

        /// <summary>Why the app can't do this in the mouse's place, or null if it can.</summary>
        public static string Problem(ButtonAction action)
        {
            if (IsSignal(action)) return "The thumb buttons use that one themselves. Pick another.";
            switch (action.Kind)
            {
                case ActionKind.Nothing:
                case ActionKind.Key:
                case ActionKind.Media:
                case ActionKind.Click: return null;
                default: return "Only keys, media keys and mouse buttons can be used here.";
            }
        }

        // ---- finding a profile ----

        public static string Tidy(string program)
        {
            program = (program ?? "").Trim().Trim('"');
            int slash = program.LastIndexOfAny(new[] { '\\', '/' });
            if (slash >= 0) program = program.Substring(slash + 1);
            if (program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) program = program.Substring(0, program.Length - 4);
            return program.Replace("[", "").Replace("]", "").Trim();
        }

        public AppProfile Find(string program)
        {
            foreach (AppProfile profile in Profiles)
                if (profile.Program != null && string.Equals(profile.Program, program, StringComparison.OrdinalIgnoreCase)) return profile;
            return null;
        }

        public AppProfile For(string program) { return Find(program) ?? Default; }

        // ---- the file ----

        public static string FilePath { get { return Path.Combine(BackupFile.DataFolder, "Apps.txt"); } }

        public string ToText()
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine(FirstLine);
            text.AppendLine("on = " + (On ? "yes" : "no"));
            text.AppendLine("free key = " + FreeKey);
            foreach (AppProfile profile in Profiles)
            {
                text.AppendLine();
                text.AppendLine("[" + (profile.Program ?? AppProfile.Everywhere) + "]");
                if (profile.LeaveAlone) text.AppendLine("leave alone = yes");
                for (int i = 0; i < profile.Actions.Length; i++)
                    if (profile.Actions[i].Kind != ActionKind.Nothing) text.AppendLine("side " + (i + 1) + " = " + Write(profile.Actions[i]));
            }
            return text.ToString();
        }

        private static string Write(ButtonAction action)
        {
            switch (action.Kind)
            {
                case ActionKind.Key: return "key " + KeyTable.Combo(action.Modifiers, action.KeyUsage);
                case ActionKind.Media: return "media " + KeyTable.MediaName(action.MediaUsage);
                default: return "mouse " + action.Click;
            }
        }

        /// <summary>The action in a line of the file, or null if it makes no sense.</summary>
        private static ButtonAction Read(string text)
        {
            int space = text.IndexOf(' ');
            if (space < 0) return null;
            string kind = text.Substring(0, space).ToLowerInvariant(), rest = text.Substring(space + 1).Trim();
            if (kind == "media")
            {
                foreach (MediaInfo media in KeyTable.Media)
                    if (string.Equals(media.Name, rest, StringComparison.OrdinalIgnoreCase)) return ButtonAction.ForMedia(media.Usage);
                return null;
            }
            if (kind == "mouse")
            {
                ClickKind click;
                return Enum.TryParse(rest, true, out click) && Enum.IsDefined(typeof(ClickKind), click) ? ButtonAction.ForClick(click) : null;
            }
            if (kind != "key") return null;
            Modifiers modifiers = Modifiers.None;
            int usage = 0;
            foreach (string part in rest.Split(new[] { " + " }, StringSplitOptions.None))
            {
                Modifiers found = Modifiers.None;
                foreach (Modifiers one in KeyTable.AllModifiers)
                    if (string.Equals(KeyTable.ModifierName(one), part.Trim(), StringComparison.OrdinalIgnoreCase)) found = one;
                KeyInfo key = found == Modifiers.None ? KeyTable.ByName(part.Trim()) : null;
                if (found == Modifiers.None && (key == null || usage != 0)) return null;
                modifiers |= found;
                if (key != null) usage = key.Usage;
            }
            return ButtonAction.KeyProblem(modifiers, usage) == null ? ButtonAction.ForKey(modifiers, usage) : null;
        }

        /// <summary>Lines that make no sense are passed over; a file of another kind is refused.</summary>
        public static AppSettings FromText(string text)
        {
            string[] lines = text.Split('\n');
            if (lines[0].Trim() != FirstLine) throw new InvalidDataException("That file is not a Click apps file.");
            AppSettings settings = new AppSettings();
            settings.Profiles.RemoveRange(1, settings.Profiles.Count - 1);
            AppProfile profile = null;
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    string name = line.Substring(1, line.Length - 2).Trim();
                    if (string.Equals(name, AppProfile.Everywhere, StringComparison.OrdinalIgnoreCase)) profile = settings.Default;
                    else
                    {
                        profile = settings.Find(Tidy(name));
                        if (profile == null) settings.Profiles.Add(profile = new AppProfile(Tidy(name)));
                    }
                    continue;
                }
                int equals = line.IndexOf(" = ", StringComparison.Ordinal);
                if (equals < 0) continue;
                string key = line.Substring(0, equals).Trim().ToLowerInvariant(), value = line.Substring(equals + 3).Trim();
                bool yes = string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase);
                int button;
                if (profile == null)
                {
                    if (key == "on") settings.On = yes;
                    if (key == "free key")
                        foreach (Modifiers free in FreeKeys)
                            if (string.Equals(free.ToString(), value, StringComparison.OrdinalIgnoreCase)) settings.FreeKey = free;
                }
                else if (key == "leave alone") profile.LeaveAlone = yes && profile != settings.Default;
                else if (key.StartsWith("side ") && int.TryParse(key.Substring(5), out button) && button >= 1 && button <= ButtonMap.ButtonCount)
                {
                    ButtonAction action = Read(value);
                    if (action != null && Problem(action) == null) profile.Actions[button - 1] = action;
                }
            }
            return settings;
        }

        public static AppSettings Load(string path)
        {
            return File.Exists(path) ? FromText(File.ReadAllText(path, Encoding.UTF8)) : new AppSettings();
        }

        public void Save(string path) { BackupFile.Replace(path, ToText()); }
    }
}
