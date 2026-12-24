using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Click
{
    /// <summary>Backups, and a report to check what the app sees.</summary>
    public sealed class BackupsPage : Page
    {
        private readonly ListView list;
        private readonly Button restore;
        private readonly List<string> files = new List<string>();

        public event Action BackupWanted;
        public event Action<string> RestoreWanted;
        public event Action ReportWanted;

        public BackupsPage(IEditor editor) : base(editor, "Backups")
        {
            GroupBox saved = Ui.Group(this, "Backups", 10, 8, 522, 446);
            Ui.Label(saved, "One is made by itself before the first change each time you use the app.", 14, 24, 490, 18);
            list = Ui.List(saved, 14, 50, 494, 342, "Made:300", "Profile:160");
            list.AccessibleName = "Backups";
            list.SelectedIndexChanged += delegate { restore.Enabled = Ui.Chosen(list) >= 0; };
            Ui.Button(saved, "Back up now", 14, 404, 110, 28, delegate { if (BackupWanted != null) BackupWanted(); });
            restore = Ui.Button(saved, "Restore...", 132, 404, 110, 28, delegate
            {
                int chosen = Ui.Chosen(list);
                if (RestoreWanted != null && chosen >= 0) RestoreWanted(files[chosen]);
            });
            Ui.Button(saved, "Open folder", 250, 404, 110, 28, OpenFolder);

            GroupBox check = Ui.Group(this, "Check the mouse", 542, 8, 280, 156);
            Ui.Label(check, "The report lists what the app sees and reads. Making it changes nothing on the mouse, and it holds nothing about your PC.",
                14, 24, 254, 80);
            Ui.Button(check, "Copy report", 14, 114, 110, 28, delegate { if (ReportWanted != null) ReportWanted(); });

            GroupBox does = Ui.Group(this, "What this app does on your PC", 542, 172, 280, 282);
            Ui.Label(does, "It opens the mouse, and saves backups, your button map and the battery history in Documents\\Click.", 14, 24, 254, 40);
            Ui.Label(does, "It has no network code, doesn't start with Windows, and closing the window ends it completely.", 14, 72, 254, 58);
            Ui.Label(does, "README.txt says how to check that yourself.", 14, 138, 254, 40);
        }

        protected override void Fill() { ListFiles(); }

        public void ListFiles()
        {
            files.Clear();
            list.BeginUpdate();
            list.Items.Clear();
            if (Directory.Exists(BackupFile.Folder))
            {
                files.AddRange(Directory.GetFiles(BackupFile.Folder, "*.txt"));
                files.Sort(delegate(string a, string b) { return File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)); });
                foreach (string file in files)
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    bool ours = name.StartsWith("profile-") && name.Length > 9;
                    list.Items.Add(new ListViewItem(new[]
                    {
                        ours ? File.GetLastWriteTime(file).ToString("F") : name,
                        ours ? name.Substring(8, 1) : ""
                    }));
                }
            }
            list.EndUpdate();
            restore.Enabled = false;
        }

        private static void OpenFolder()
        {
            Directory.CreateDirectory(BackupFile.Folder);
            Process.Start("explorer.exe", "\"" + BackupFile.Folder + "\"");
        }
    }
}
