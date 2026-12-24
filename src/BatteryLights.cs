using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace Click
{
    /// <summary>One change to the lights that the battery level asks for.</summary>
    public sealed class LightPlan
    {
        public int Stage;
        public Color Colour;
        public LightMode Mode;
    }

    /// <summary>
    /// Turns the lights orange and then red as the battery drops, and gives them back their own
    /// colour once it is charged. Every change is written into the mouse's memory, so there are
    /// few of them: one per stage, a wide gap before the colour comes back, and a daily limit.
    /// The own colour is on disk before the first change, so that a crash can't lose it.
    /// </summary>
    public sealed class BatteryLights
    {
        public const int OrangeAt = 30, RedAt = 20, BackAt = 50;
        public const int MostPerDay = 6;
        private const string FirstLine = "Click battery colours 1";

        private static readonly Color[] Colours = { Color.Empty, Color.FromArgb(255, 90, 0), Color.FromArgb(255, 0, 0) };

        private sealed class ProfileState
        {
            public int Stage;       // 0 the own colour, 1 orange, 2 red
            public bool HasOwn;     // the two below hold what to put back
            public Color OwnColour;
            public LightMode OwnMode;
            public string Backup;   // a full backup of this profile
        }

        private readonly string path; // null keeps it in memory only, for the demo
        private readonly bool locked;
        private readonly ProfileState[] profiles = { new ProfileState(), new ProfileState() };
        private string day = "";
        private int changes;

        public bool On { get; private set; }

        /// <summary>What went wrong with the file, or null.</summary>
        public string Problem { get; private set; }

        public static string FilePath { get { return Path.Combine(BackupFile.DataFolder, "Battery colours.txt"); } }

        public BatteryLights(string path)
        {
            this.path = path;
            if (path == null || !File.Exists(path)) return;
            try { Read(File.ReadAllLines(path, Encoding.UTF8)); }
            catch (Exception trouble)
            {
                if (!(trouble is IOException || trouble is UnauthorizedAccessException || trouble is InvalidDataException)) throw;
                On = false;
                locked = true; // the file stays as it is, and without it nothing is changed
                Problem = "The battery colours can't be used: " + trouble.Message;
            }
        }

        public bool Usable { get { return !locked; } }

        public void Switch(bool on)
        {
            if (locked) return;
            On = on;
            Save();
        }

        private ProfileState For(MouseImage mouse) { return mouse.Profile > 0 ? profiles[mouse.Profile - 1] : null; }

        public bool Showing(MouseImage mouse) { return mouse != null && For(mouse) != null && For(mouse).HasOwn && ShowsStage(mouse); }

        private static bool ShowsStage(MouseImage mouse)
        {
            return mouse.Light == LightMode.Steady && (Same(mouse.LightColour, Colours[1]) || Same(mouse.LightColour, Colours[2]));
        }

        private static bool Same(Color a, Color b) { return a.R == b.R && a.G == b.G && a.B == b.B; }

        /// <summary>The stage for a level. In between, and while it rises a little, it stays as it was.</summary>
        private int StageFor(int percent, int now)
        {
            if (!On || percent >= BackAt) return 0;
            return Math.Max(now, percent <= RedAt ? 2 : percent <= OrangeAt ? 1 : 0);
        }

        /// <summary>What to change now, or null. Nothing is noted as done until Done is called.</summary>
        public LightPlan Next(MouseImage mouse, int percent, DateTime now)
        {
            ProfileState state = For(mouse);
            if (locked || state == null || percent < 0) return null;
            int stage = StageFor(percent, state.Stage);
            if (stage == state.Stage && (stage > 0 || !Showing(mouse))) return null;
            if (Today(now) == day && changes >= MostPerDay) return null;

            if (stage > 0)
            {
                if (mouse.Light != LightMode.Off) return new LightPlan { Stage = stage, Colour = Colours[stage], Mode = LightMode.Steady };
                state.HasOwn = false; // lights that were switched off stay off
            }
            else if (Showing(mouse)) return new LightPlan { Stage = 0, Colour = state.OwnColour, Mode = state.OwnMode };
            else state.HasOwn = false; // the person picked another colour meanwhile, so that one stays
            state.Stage = stage;
            Save();
            return null;
        }

        /// <summary>Puts the own colour on disk. Throws if that fails, and then nothing may be written.</summary>
        public void Begin(LightPlan plan, MouseImage mouse, DateTime now)
        {
            ProfileState state = For(mouse);
            if (plan.Stage > 0 && !Showing(mouse))
            {
                state.HasOwn = true;
                state.OwnColour = mouse.LightColour;
                state.OwnMode = mouse.Light;
            }
            if (Today(now) != day) changes = 0;
            day = Today(now);
            changes++;
            Save();
            if (Problem != null) throw new MouseException(Problem);
        }

        public void Done(LightPlan plan, MouseImage mouse)
        {
            ProfileState state = For(mouse);
            state.Stage = plan.Stage;
            if (plan.Stage == 0) state.HasOwn = false;
            Save();
        }

        private static string Today(DateTime now) { return now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        // ---- the full backup that has to exist first ----

        public string BackupOf(MouseImage mouse) { return For(mouse) != null ? For(mouse).Backup : null; }

        public void NoteBackup(MouseImage mouse, string file)
        {
            if (For(mouse) == null) return;
            For(mouse).Backup = file;
            Save();
        }

        // ---- the file ----

        public string ToText()
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine(FirstLine);
            text.AppendLine("on = " + (On ? "yes" : "no"));
            text.AppendLine("day = " + day);
            text.AppendLine("changes = " + changes);
            for (int i = 0; i < profiles.Length; i++)
            {
                string profile = "profile " + (i + 1) + " ";
                ProfileState state = profiles[i];
                text.AppendLine(profile + "stage = " + state.Stage);
                if (state.HasOwn)
                    text.AppendLine(profile + "own = " + (state.OwnColour.ToArgb() & 0xFFFFFF).ToString("X6") + " " + state.OwnMode);
                if (state.Backup != null) text.AppendLine(profile + "backup = " + state.Backup);
            }
            return text.ToString();
        }

        private void Read(string[] lines)
        {
            if (lines.Length == 0 || lines[0].Trim() != FirstLine) throw new InvalidDataException("That file is not a Click battery colours file.");
            Dictionary<string, string> values = new Dictionary<string, string>();
            foreach (string line in lines)
            {
                int equals = line.IndexOf(" = ", StringComparison.Ordinal);
                if (equals > 0) values[line.Substring(0, equals).Trim()] = line.Substring(equals + 3).Trim();
            }
            string value;
            On = values.TryGetValue("on", out value) && value == "yes";
            if (values.TryGetValue("day", out value)) day = value;
            if (values.TryGetValue("changes", out value)) int.TryParse(value, out changes);
            for (int i = 0; i < profiles.Length; i++)
            {
                string profile = "profile " + (i + 1) + " ";
                if (values.TryGetValue(profile + "stage", out value) && int.TryParse(value, out profiles[i].Stage) &&
                    (profiles[i].Stage < 0 || profiles[i].Stage > 2)) throw new InvalidDataException("The saved battery colours are damaged.");
                values.TryGetValue(profile + "backup", out profiles[i].Backup);
                if (!values.TryGetValue(profile + "own", out value)) continue;
                string[] parts = value.Split(' ');
                int colour;
                LightMode mode;
                if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out colour) ||
                    colour < 0 || colour > 0xFFFFFF || !Enum.TryParse(parts[1], out mode) || !Enum.IsDefined(typeof(LightMode), mode))
                    throw new InvalidDataException("The saved battery colours are damaged.");
                profiles[i].HasOwn = true;
                profiles[i].OwnColour = Color.FromArgb(colour >> 16, colour >> 8 & 0xFF, colour & 0xFF);
                profiles[i].OwnMode = mode;
            }
        }

        private void Save()
        {
            if (path == null || locked) return;
            try
            {
                BackupFile.Replace(path, ToText());
                Problem = null;
            }
            catch (IOException trouble) { Problem = "The battery colours can't be saved: " + trouble.Message; }
            catch (UnauthorizedAccessException trouble) { Problem = "The battery colours can't be saved: " + trouble.Message; }
        }
    }
}
