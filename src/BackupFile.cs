using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Click
{
    /// <summary>
    /// A backup is a text file: a few "name: value" lines, then the whole settings memory in
    /// hex, 16 bytes a line, then a SHA-256 of those bytes so a damaged file is never restored.
    /// </summary>
    public static class BackupFile
    {
        private const string FirstLine = "Click backup 1";

        /// <summary>The one place the app saves anything.</summary>
        public static string DataFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Click"); }
        }

        public static string Folder { get { return Path.Combine(DataFolder, "Backups"); } }

        /// <summary>Saves a text file by writing a new one first, so that a crash halfway can't cost the old one.</summary>
        public static void Replace(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string next = path + ".new";
            File.WriteAllText(next, text, Encoding.UTF8);
            if (File.Exists(path)) File.Replace(next, path, null);
            else File.Move(next, path);
        }

        public static string NewPath(MouseImage image, DateTime now)
        {
            string name = "profile-" + image.Profile + " " +
                now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture);
            string path = Path.Combine(Folder, name + ".txt");
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(Folder, name + " (" + i + ").txt");
            return path;
        }

        public static void Save(string path, MouseImage image, string device, DateTime now)
        {
            if (!image.IsKnown(0, MouseImage.Size)) throw new MouseException("The backup is not complete, so it was not saved.");
            StringBuilder text = new StringBuilder();
            text.AppendLine(FirstLine);
            text.AppendLine("made: " + now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            text.AppendLine("mouse: " + device);
            text.AppendLine("profile: " + image.Profile);
            for (int at = 0; at < MouseImage.Size; at += 16)
                text.AppendLine(at.ToString("x4") + ": " + Wire.Hex(image.Data, at, 16));
            text.AppendLine("sha256: " + Hash(image.Data));

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllText(path, text.ToString(), Encoding.UTF8);

            // A backup only counts once it has been read back from the disk.
            MouseImage check = Load(path);
            if (!check.SameAs(image, 0, MouseImage.Size)) throw new MouseException("The backup file could not be read back.");
        }

        public static MouseImage Load(string path)
        {
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length == 0 || lines[0].Trim() != FirstLine)
                throw new MouseException("That file is not a Click backup.");

            MouseImage image = new MouseImage();
            string hash = null;
            foreach (string line in lines)
            {
                if (line.StartsWith("sha256:", StringComparison.Ordinal)) hash = line.Substring(7).Trim();
                int address;
                if (line.Length < 6 || line[4] != ':' ||
                    !int.TryParse(line.Substring(0, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out address))
                    continue;
                string[] parts = line.Substring(5).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                byte[] bytes = new byte[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                    if (!byte.TryParse(parts[i], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out bytes[i]))
                        throw Damaged();
                if (address + bytes.Length > MouseImage.Size) throw Damaged();
                image.Put(address, bytes);
            }
            if (!image.IsKnown(0, MouseImage.Size) || hash != Hash(image.Data)) throw Damaged();
            return image;
        }

        private static MouseException Damaged()
        {
            return new MouseException("That backup is damaged or incomplete, so it can't be used.");
        }

        private static string Hash(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                return Wire.Hex(hash, 0, hash.Length).Replace(" ", "");
            }
        }
    }
}
