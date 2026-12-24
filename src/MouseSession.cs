using System;
using System.Collections.Generic;

namespace Click
{
    /// <summary>
    /// The steps the app is made of: read the settings, back everything up, write the changes.
    /// The rules that protect the mouse live here and not in the windows:
    ///
    ///   nothing is written unless the memory looks like the mouse this was written for;
    ///   nothing is written before a full backup of the active profile is on disk;
    ///   nothing is written if the settings changed on the mouse since they were read;
    ///   only the stretches listed in MouseImage.Regions are ever written;
    ///   every write is read back.
    /// </summary>
    public sealed class MouseSession : IDisposable
    {
        public readonly MouseLink Link;

        /// <summary>What the mouse holds, as far as it has been read.</summary>
        public MouseImage Current { get; private set; }

        /// <summary>The backup made in this session, or null.</summary>
        public string BackupPath { get; private set; }
        private int backupProfile;

        private readonly string deviceName;

        public MouseSession(ITransport transport)
        {
            Link = new MouseLink(transport);
            deviceName = transport.Description;
        }

        public void Dispose() { Link.Dispose(); }

        /// <summary>Reads every setting the app shows. Only reads.</summary>
        public MouseImage ReadSettings(Action<int> percent)
        {
            if (!Link.IsOnline()) throw new MouseAsleepException();
            MouseImage image = new MouseImage();
            int total = MouseImage.MainSize + MouseImage.ButtonCount * MouseImage.SlotSize + MouseImage.MacroCount * 0x20;
            int done = 0;

            ReadInto(image, 0, MouseImage.MainSize, percent, ref done, total);
            ReadInto(image, MouseImage.SlotsAt, MouseImage.ButtonCount * MouseImage.SlotSize, percent, ref done, total);
            for (int i = 0; i < MouseImage.MacroCount; i++)
            {
                int at = MouseImage.MacrosAt + i * Macro.Size;
                ReadInto(image, at, 0x20, percent, ref done, total);
                int used = Macro.UsedLength(image.Get(at, Macro.Size));
                if (used > 0x20) image.Put(at + 0x20, Link.Read(at + 0x20, used - 0x20));
            }
            Current = image;
            return image;
        }

        private void ReadInto(MouseImage image, int address, int count, Action<int> percent, ref int done, int total)
        {
            for (int at = 0; at < count; at += Wire.MaxData)
            {
                int part = Math.Min(Wire.MaxData, count - at);
                image.Put(address + at, Link.Read(address + at, part));
                done += part;
                if (percent != null) percent(Math.Min(100, done * 100 / total));
            }
        }

        /// <summary>Reads the whole settings memory and saves it. Only reads from the mouse.</summary>
        public string Backup(string path, Action<int> percent)
        {
            if (!Link.IsOnline()) throw new MouseAsleepException();
            MouseImage image = new MouseImage();
            int done = 0;
            ReadInto(image, 0, MouseImage.Size, percent, ref done, MouseImage.Size);

            // The settings page is read once more, in case the profile switch was moved meanwhile.
            RequireSame(Link.Read(0, MouseImage.MainSize), image);
            if (Current != null) RequireSame(image.Get(0, MouseImage.MainSize), Current);

            DateTime now = DateTime.Now;
            string target = path ?? BackupFile.NewPath(image, now);
            BackupFile.Save(target, image, deviceName, now);
            Current = image; // the same settings, but now every byte is known
            BackupPath = target;
            backupProfile = image.Data[MouseImage.ProfileAt];
            return target;
        }

        /// <summary>True when this session already has a backup of the profile now in use.</summary>
        public bool HasBackup
        {
            get { return BackupPath != null && Current != null && backupProfile == Current.Data[MouseImage.ProfileAt]; }
        }

        /// <summary>What would be written to turn one image into another.</summary>
        public static List<Region> Differences(MouseImage from, MouseImage to, bool exact)
        {
            List<Region> changed = new List<Region>();
            foreach (Region region in MouseImage.Regions)
                if (!from.SameAs(to, region.Address, LengthToWrite(to, region, exact))) changed.Add(region);
            return changed;
        }

        /// <summary>
        /// Key slots and macros are usually only partly filled; the rest of the space is left
        /// alone. A restore asks for the exact bytes instead.
        /// </summary>
        private static int LengthToWrite(MouseImage image, Region region, bool exact)
        {
            if (exact || region.Length <= 4) return region.Length;
            byte[] data = image.Get(region.Address, region.Length);
            if (region.Length == Macro.Size)
            {
                int used = Macro.UsedLength(data);
                return used > 0 ? used : 0x20; // the first bytes are what marks a place as empty
            }
            int length = 2 + data[0] * 3;
            return data[0] > 0 && length <= region.Length ? length : region.Length;
        }

        /// <summary>Why a set of settings must not be written, or null if it may.</summary>
        public string Refusal(MouseImage target)
        {
            if (Current == null) return "The mouse's settings have not been read yet.";
            List<string> problems = Current.LayoutProblems();
            if (problems.Count > 0)
                return "This mouse's memory doesn't look the way it should (" + string.Join(", ", problems.ToArray()) +
                    "), so nothing will be written to it. Reading still works.";
            if (!target.HasLeftClick())
                return "No button would do a left click. Give one of them \"Left click\" first.";
            foreach (ButtonInfo button in MouseImage.Buttons)
            {
                ButtonAction action = target.GetButton(button.Slot);
                if (action.Kind == ActionKind.Macro && target.GetMacro(action.MacroIndex) == null)
                    return button.Name + " plays a macro that is empty.";
            }
            return null;
        }

        /// <summary>
        /// Writes what differs, one setting at a time, reading each one back. Current always
        /// matches what the mouse was last seen to hold, also when this stops halfway.
        /// </summary>
        public int Write(MouseImage target, bool exact, Action<int, string> progress)
        {
            string refusal = Refusal(target);
            if (refusal != null) throw new MouseException(refusal);
            if (!HasBackup) throw new MouseException("There is no backup of this profile yet, so nothing was written.");
            if (!Link.IsOnline()) throw new MouseAsleepException();

            RequireSame(Link.Read(0, MouseImage.MainSize), Current);

            List<Region> changes = Differences(Current, target, exact);
            for (int i = 0; i < changes.Count; i++)
            {
                Region region = changes[i];
                if (progress != null) progress(i * 100 / changes.Count, region.Name);
                byte[] data = target.Get(region.Address, LengthToWrite(target, region, exact));
                Link.WriteVerified(region.Address, data);
                Current.Put(region.Address, data);
            }
            if (progress != null) progress(100, "");
            return changes.Count;
        }

        /// <summary>
        /// Writes the light's colour and mode and nothing else, for the changes that the app makes
        /// by itself. It takes an earlier full backup of this profile, so that it doesn't have to
        /// read the whole memory in the middle of a game.
        /// </summary>
        public void WriteLight(LightPlan plan, string backupPath)
        {
            string refusal = Refusal(Current ?? new MouseImage());
            if (refusal != null) throw new MouseException(refusal);
            if (backupPath == null || BackupFile.Load(backupPath).Profile != Current.Profile)
                throw new MouseException("There is no backup of this profile yet, so nothing was written.");
            if (!Link.IsOnline()) throw new MouseAsleepException();
            RequireSame(Link.Read(0, MouseImage.MainSize), Current);

            MouseImage target = Current.Clone();
            target.LightColour = plan.Colour;
            target.Light = plan.Mode;
            foreach (Region region in Differences(Current, target, false))
            {
                if (region.Address != MouseImage.ColourAt && region.Address != MouseImage.ModeAt) continue;
                byte[] data = target.Get(region.Address, region.Length);
                Link.WriteVerified(region.Address, data);
                Current.Put(region.Address, data);
            }
        }

        /// <summary>Stops everything when the settings page is not what it was.</summary>
        private static void RequireSame(byte[] now, MouseImage before)
        {
            if (now[MouseImage.ProfileAt] != before.Data[MouseImage.ProfileAt])
                throw new MouseException("The mouse was switched to its other profile. Press \"Read again\" first. Nothing was written.");
            for (int i = 0; i < now.Length; i++)
            {
                // The DPI buttons on the mouse may move this one at any time.
                if (i == MouseImage.DpiByteAt || i == MouseImage.DpiByteAt + 1) continue;
                if (now[i] != before.Data[i])
                    throw new MouseException("The settings on the mouse have changed since they were read. Press \"Read again\" first. Nothing was written.");
            }
        }
    }
}
