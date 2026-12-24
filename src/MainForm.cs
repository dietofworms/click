using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Click
{
    /// <summary>The window: finds the mouse, shows the pages, and writes when told to.</summary>
    public sealed class MainForm : Form, IEditor, IMessageFilter
    {
        private const int TickMs = 1500;
        private const int BatteryEveryTicks = 20;       // every half minute
        private const int HiddenEveryTicks = 20;        // the same, for everything, while only the tray icon shows

        private readonly bool demo;
        private MouseSession session;
        private MouseImage edit;
        private MouseImage lastRead; // survives unplugging, so that edits can too
        private bool working;  // a job the person started; the pages don't take input meanwhile
        private bool ticking;
        private bool opening;
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1); // one conversation with the mouse at a time
        private int ticks;
        private readonly BatteryState battery = new BatteryState();
        private readonly BatteryHistory history;
        private readonly BatteryLights lights;
        private DateTime lightsAgain; // not before this, after a try
        private readonly Tray tray;
        private bool asleep;

        private readonly TabControl tabs;
        private readonly Label waiting;
        private readonly PictureBox waitingIcon;
        private readonly StatusStrip status;
        private readonly ToolStripStatusLabel state, profile, batteryText;
        private readonly ToolStripProgressBar progressBar;
        private readonly Panel cover;
        private readonly Label coverTitle, coverText;
        private readonly Page[] pages;
        private readonly ButtonsPage buttonsPage;
        private readonly LightPage lightPage;
        private readonly DpiPage dpiPage;
        private readonly BatteryPage batteryPage;
        private readonly MacrosPage macrosPage;
        private readonly ButtonMapPage mapPage;
        private readonly AppsPage appsPage;
        private readonly AppSwitch switcher; // null in the demo
        private readonly BackupsPage backupsPage;
        private readonly Button apply, undoAll, readAgain;
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

        public MouseImage Edit { get { return edit; } }
        public MouseImage Mouse { get { return session != null && session.Current != null ? session.Current : lastRead; } }

        public MainForm(bool demo)
        {
            this.demo = demo;
            Text = demo ? "Click (demo, no real mouse)" : "Click";
            Icon = Ui.MakeIcon(SystemInformation.IconSize.Width);
            Font = Ui.Normal;
            AutoScaleMode = AutoScaleMode.None; // every size already goes through Ui.S
            ClientSize = new Size(Ui.S(860), Ui.S(588));
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;

            buttonsPage = new ButtonsPage(this);
            lightPage = new LightPage(this);
            dpiPage = new DpiPage(this);
            history = demo ? DemoHistory() : new BatteryHistory(BatteryHistory.FilePath);
            lights = new BatteryLights(demo ? null : BatteryLights.FilePath);
            batteryPage = new BatteryPage(this, history, lights);
            batteryPage.ColoursWanted += SwitchColours;
            macrosPage = new MacrosPage(this);
            mapPage = new ButtonMapPage(this, demo ? null : ButtonMap.FilePath);
            appsPage = new AppsPage(this, demo ? null : AppSettings.FilePath);
            backupsPage = new BackupsPage(this);
            backupsPage.BackupWanted += BackUpNow;
            backupsPage.RestoreWanted += Restore;
            backupsPage.ReportWanted += CopyReport;
            pages = new Page[] { buttonsPage, lightPage, dpiPage, batteryPage, macrosPage, appsPage, mapPage, backupsPage };
            tabs = new TabControl();
            tabs.Bounds = Ui.R(9, 10, 842, 498);
            tabs.TabPages.AddRange(pages);
            tabs.SelectedIndexChanged += delegate { pages[tabs.SelectedIndex].ShowEdit(); };
            Controls.Add(tabs);

            cover = new Panel();
            cover.Bounds = tabs.Bounds;
            coverTitle = Ui.Label(cover, "", 0, 180, 842, 30);
            coverTitle.Font = Ui.Heading;
            coverTitle.ForeColor = Ui.HeadingColour;
            coverTitle.TextAlign = ContentAlignment.MiddleCenter;
            coverText = Ui.Label(cover, "", 171, 216, 500, 60);
            coverText.TextAlign = ContentAlignment.TopCenter;
            Controls.Add(cover);

            readAgain = Ui.Button(this, "Read again", 9, 519, 92, 28, ReadAgain);
            waitingIcon = new PictureBox();
            waitingIcon.Bounds = Ui.R(114, 525, 16, 16);
            waitingIcon.SizeMode = PictureBoxSizeMode.Zoom;
            Controls.Add(waitingIcon);
            waiting = Ui.Label(this, "", 136, 513, 476, 40);
            waiting.TextAlign = ContentAlignment.MiddleLeft;
            undoAll = Ui.Button(this, "Undo all", 624, 519, 92, 28, UndoAll);
            apply = Ui.Button(this, "Write to mouse", 724, 519, 126, 28, Apply);

            status = new StatusStrip();
            status.Font = Ui.Normal;
            status.RenderMode = ToolStripRenderMode.System;
            status.SizingGrip = false;
            status.ShowItemToolTips = true;
            state = new ToolStripStatusLabel();
            state.Spring = true;
            state.TextAlign = ContentAlignment.MiddleLeft;
            progressBar = new ToolStripProgressBar();
            progressBar.AutoSize = false;
            progressBar.Size = new Size(Ui.S(140), Ui.S(14));
            progressBar.Visible = false;
            profile = new ToolStripStatusLabel();
            profile.ToolTipText = "The switch under the mouse changes the profile";
            batteryText = new ToolStripStatusLabel();
            batteryText.ImageScaling = ToolStripItemImageScaling.None;
            foreach (ToolStripStatusLabel label in new[] { profile, batteryText })
            {
                label.BorderSides = ToolStripStatusLabelBorderSides.Left;
                label.Padding = new Padding(Ui.S(6), 0, Ui.S(6), 0);
            }
            status.Items.AddRange(new ToolStripItem[] { state, progressBar, profile, batteryText });
            Controls.Add(status);

            Cover("Looking for the mouse", "Plug in its receiver or its cable, and switch the mouse on.");
            tray = new Tray(OpenFromTray, Close);
            if (!demo) appsPage.Start(switcher = new AppSwitch(new WindowsDesktop()));
            Refill();

            Application.AddMessageFilter(this);
            timer.Interval = TickMs;
            timer.Tick += delegate { Tick(); };
        }

        /// <summary>Twelve made-up days that end at the level the pretend mouse gives.</summary>
        private static BatteryHistory DemoHistory()
        {
            BatteryHistory made = new BatteryHistory(null);
            DateTime start = DateTime.UtcNow.AddDays(-12);
            int[] hours = { 0, 9, 31, 58, 80, 104, 129, 153, 154, 155, 156, 200, 236, 270 };
            int[] levels = { 80, 70, 60, 50, 40, 30, 20, 50, 80, 90, 100, 90, 90, 80 };
            for (int i = 0; i < hours.Length; i++) made.Add(start.AddHours(hours[i]), levels[i]);
            return made;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ActiveControl = tabs;
            Tick();
            timer.Start();
        }

        /// <summary>Minimised, only the battery by the clock is left.</summary>
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized && !opening) Hide();
        }

        private void OpenFromTray()
        {
            opening = true; // it shows up minimised for a moment first
            Show();
            WindowState = FormWindowState.Normal;
            opening = false;
            Activate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (working && session != null && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true; // let the current step end, so nothing is left half written
                Warn("Still talking to the mouse. Close the window again in a moment.");
                return;
            }
            timer.Stop();
            mapPage.SaveNow();
            if (switcher != null) switcher.Dispose();
            tray.Dispose();
            gate.Wait(3000); // a quiet check may still be under way
            if (session != null) session.Dispose();
            session = null;
            base.OnFormClosing(e);
        }

        // ---- showing things ----

        private void Cover(string title, string text)
        {
            coverTitle.Text = title;
            coverText.Text = text;
            cover.Visible = true;
            tabs.Visible = false;
        }

        private void Uncover()
        {
            tabs.Visible = true;
            cover.Visible = false;
        }

        private void Say(string text) { Say(text, null); }

        private void Warn(string text) { Say(text, SystemIcons.Warning); }

        /// <summary>The line beside the buttons, with one of Windows' own icons where it helps.</summary>
        private void Say(string text, Icon icon)
        {
            waiting.Text = text;
            Image old = waitingIcon.Image;
            waitingIcon.Image = icon != null ? icon.ToBitmap() : null;
            waitingIcon.Visible = icon != null;
            if (old != null) old.Dispose();
        }

        public void EditChanged()
        {
            pages[tabs.SelectedIndex].ShowEdit();
            Refill();
        }

        private void ShowBattery()
        {
            batteryText.Visible = session != null;
            batteryText.Text = battery.Percent < 0 ? "Battery not known yet"
                : battery.Fresh ? "Battery " + battery.Percent + "%"
                : "Battery " + battery.Percent + "% at " + battery.ReadAt.ToString("t");
            Bitmap picture = new Bitmap(Ui.S(24), Ui.S(12));
            using (Graphics graphics = Graphics.FromImage(picture))
                BatteryPicture.Draw(graphics, new Rectangle(0, 0, picture.Width, picture.Height), battery.Percent, battery.Fresh, SystemColors.ControlText);
            Image old = batteryText.Image;
            batteryText.Image = picture;
            if (old != null) old.Dispose();
            batteryPage.ShowBattery(battery, session != null && session.Link.OnCable, DateTime.UtcNow);
            tray.Show(battery, session != null);
        }

        private int ChangeCount()
        {
            return edit == null || Mouse == null ? 0 : ChangeList().Count;
        }

        /// <summary>The header: which mouse, its profile, whether it is awake, its battery.</summary>
        private void ShowState()
        {
            bool connected = session != null && session.Current != null;
            state.Text = session == null ? "No mouse connected"
                : session.Link.Description + (asleep ? " is asleep. Move it to wake it." : "");
            profile.Visible = connected;
            if (connected) profile.Text = "Profile " + session.Current.Profile + " of 2";
            ShowBattery();
        }

        /// <summary>The header and the bottom bar.</summary>
        private void Refill()
        {
            ShowState();
            progressBar.Visible = working && progressBar.Tag != null;
            bool connected = session != null && session.Current != null;
            int changes = ChangeCount();
            readAgain.Enabled = connected && !working;
            undoAll.Enabled = changes > 0 && !working;
            apply.Enabled = changes > 0 && connected && !working;
            if (working) return;
            Say(changes == 0 ? "" : changes == 1 ? "1 change is waiting. The mouse doesn't have it yet."
                : changes + " changes are waiting. The mouse doesn't have them yet.", changes == 0 ? null : SystemIcons.Information);
        }

        /// <summary>The waiting changes in words, one line each.</summary>
        private List<string> ChangeList()
        {
            List<string> lines = new List<string>();
            MouseImage mouse = Mouse;
            HashSet<int> done = new HashSet<int>();
            foreach (Region region in MouseSession.Differences(mouse, edit, false))
            {
                ButtonInfo button = ButtonOf(region);
                if (button != null)
                {
                    if (!done.Add(button.Slot)) continue;
                    ButtonAction action = edit.GetButton(button.Slot);
                    lines.Add(button.Name + ": " + mouse.GetButton(button.Slot).Describe(mouse) + "  to  " + action.Describe(edit) +
                        (action.Kind == ActionKind.Macro ? ", " + ButtonAction.RepeatName(action.Repeat) : ""));
                }
                else lines.Add(Words(region, mouse));
            }
            return lines;
        }

        private static ButtonInfo ButtonOf(Region region)
        {
            int buttonSlot = -1;
            if (region.Address >= MouseImage.ButtonsAt && region.Address < MouseImage.MainSize)
                buttonSlot = (region.Address - MouseImage.ButtonsAt) / 4;
            else if (region.Address >= MouseImage.SlotsAt && region.Address < MouseImage.MacrosAt)
                buttonSlot = (region.Address - MouseImage.SlotsAt) / MouseImage.SlotSize;
            foreach (ButtonInfo button in MouseImage.Buttons) if (button.Slot == buttonSlot) return button;
            return null;
        }

        private string Words(Region region, MouseImage mouse)
        {
            switch (region.Address)
            {
                case MouseImage.PollingAt: return region.Name + ": " + mouse.PollingRate + "  to  " + edit.PollingRate + " Hz";
                case MouseImage.ModeAt: return region.Name + ": " + mouse.Light + "  to  " + edit.Light;
                case MouseImage.SpeedAt: return region.Name + ": " + mouse.LightSpeed + "  to  " + edit.LightSpeed;
                case MouseImage.BrightnessAt:
                    return region.Name + ": " + mouse.Brightness * 100 / 255 + "%  to  " + edit.Brightness * 100 / 255 + "%";
                case MouseImage.ColourAt:
                    return region.Name + ": " + Hex(mouse.LightColour) + "  to  " + Hex(edit.LightColour);
            }
            if (region.Address >= MouseImage.MacrosAt)
            {
                Macro macro = edit.GetMacro((region.Address - MouseImage.MacrosAt) / Macro.Size);
                return region.Name + ": " + (macro == null ? "cleared" : macro.Name + ", " + macro.Steps.Count + " steps");
            }
            int level = (region.Address - MouseImage.DpiAt) / 4;
            return region.Name + ": " + mouse.GetDpi(level) + "  to  " + edit.GetDpi(level);
        }

        private static string Hex(Color colour) { return "#" + colour.R.ToString("X2") + colour.G.ToString("X2") + colour.B.ToString("X2"); }

        // ---- talking to the mouse, always off the window's own thread and one thing at a time ----

        /// <summary>Runs one job. Returns null if it went well, otherwise what went wrong.</summary>
        private async Task<string> Run(string label, Action<Action<int>> job)
        {
            working = true;
            progressBar.Tag = label; // no label means a quiet job, with no bar
            progressBar.Value = 0;
            Refill();
            if (label != null) Say(label);
            int shown = -1;
            Action<int> progress = delegate(int percent)
            {
                if (label == null || percent == shown) return;
                shown = percent;
                try { BeginInvoke((Action)delegate { if (working) progressBar.Value = percent; }); }
                catch (InvalidOperationException) { } // the window is closing
            };
            string problem = null;
            try
            {
                await Alone(delegate { job(progress); });
                asleep = false;
            }
            catch (MouseGoneException gone)
            {
                problem = gone.Message;
                Disconnect();
            }
            catch (MouseAsleepException sleepy)
            {
                problem = sleepy.Message;
                asleep = true;
            }
            catch (Exception other)
            {
                problem = other.Message;
            }
            working = false;
            if (!IsDisposed) Refill();
            return problem;
        }

        private Task Alone(Action job)
        {
            return Task.Run(delegate
            {
                gate.Wait();
                try { job(); }
                finally { gate.Release(); }
            });
        }

        /// <summary>
        /// Holds back clicks and keys inside the window while a job runs. Greying everything
        /// out for a few seconds would be harder to look at. The title bar keeps working.
        /// </summary>
        bool IMessageFilter.PreFilterMessage(ref Message message)
        {
            bool input = message.Msg >= 0x100 && message.Msg <= 0x109 || message.Msg >= 0x201 && message.Msg <= 0x20E;
            return working && input;
        }

        private void Disconnect()
        {
            if (session == null) return;
            if (session.Current != null) lastRead = session.Current;
            session.Dispose();
            session = null;
            battery.Percent = -1;
            battery.Fresh = false;
            asleep = false;
            Cover("The mouse was unplugged", "Plug it back in to carry on." + (ChangeCount() > 0 ? " Your waiting changes are kept." : ""));
        }

        private async void Tick()
        {
            if (working || ticking || IsDisposed) return;
            ticks++;
            if (switcher != null) switcher.Look();
            if (!Visible && ticks % HiddenEveryTicks != 0) return;
            ticking = true;
            try { await Look(); }
            finally { ticking = false; }
        }

        private async Task Look()
        {
            if (session == null)
            {
                MouseSession found = null;
                string problem = await Run(null, delegate
                {
                    ITransport transport = demo ? (ITransport)new SimulatedMouse { DelayMs = 1 } : UsbMouse.Find();
                    if (transport != null) found = new MouseSession(transport);
                });
                if (IsDisposed) { if (found != null) found.Dispose(); return; }
                session = found;
                if (session == null)
                {
                    if (problem != null) Cover("Windows found the mouse, but it won't open", problem);
                    return;
                }
                await ReadMouse(true);
                return;
            }
            if (session.Current == null)
            {
                await ReadMouse(true);
                return;
            }

            // A quiet look at whether it is still there and awake, and now and then at the battery.
            bool awake = false;
            int level = -1;
            bool askBattery = !battery.Fresh || ticks % BatteryEveryTicks == 0;
            MouseSession current = session;
            string trouble = null;
            try
            {
                await Alone(delegate
                {
                    awake = current.Link.IsOnline();
                    if (awake && askBattery) level = current.Link.Battery();
                });
            }
            catch (MouseGoneException gone) { trouble = gone.Message; }
            catch (MouseException) { }
            if (IsDisposed || session != current) return;
            if (trouble != null)
            {
                Disconnect();
                Refill();
                return;
            }
            bool wasAsleep = asleep;
            asleep = !awake;
            if (level >= 0)
            {
                battery.Percent = level;
                battery.ReadAt = DateTime.Now;
                history.Add(DateTime.UtcNow, level);
            }
            battery.Fresh = awake && (level >= 0 || battery.Fresh);
            if (wasAsleep && awake) Refill(); // also clears a message about it
            else if (asleep != wasAsleep) ShowState();
            else ShowBattery();
            if (level >= 0) await TendLights();
        }

        // ---- the battery colours ----

        /// <summary>The backup is made when the box is ticked, so that later changes are quick.</summary>
        private async void SwitchColours(bool on)
        {
            lights.Switch(on);
            lightsAgain = DateTime.MinValue;
            if (on && !working && session != null && session.Current != null) await BackUpForLights();
            if (IsDisposed) return;
            ShowBattery();
            if (battery.Fresh) await TendLights();
        }

        private async Task<string> BackUpForLights()
        {
            string problem = await Run("Saving a backup for the battery colours. Keep the mouse moving a little.",
                delegate(Action<int> progress) { session.Backup(null, progress); });
            if (problem == null && session != null) lights.NoteBackup(session.Current, session.BackupPath);
            else if (problem != null && session != null) Warn(problem);
            return problem;
        }

        /// <summary>Changes the lights if the battery asks for it. It never gets in the way of changes that still wait.</summary>
        private async Task TendLights()
        {
            if (working || session == null || session.Current == null || ChangeCount() > 0 || DateTime.Now < lightsAgain) return;
            LightPlan plan = lights.Next(session.Current, battery.Percent, DateTime.Now);
            if (plan == null) return;
            lightsAgain = DateTime.Now.AddMinutes(5);
            string backup = lights.BackupOf(session.Current);
            if (backup == null || !File.Exists(backup))
            {
                if (await BackUpForLights() != null || session == null) return;
                backup = session.BackupPath;
            }
            MouseSession current = session;
            string problem = await Run("Changing the lights for the battery", delegate
            {
                lights.Begin(plan, current.Current, DateTime.Now);
                current.WriteLight(plan, backup);
                lights.Done(plan, current.Current);
            });
            if (session == null || IsDisposed) return;
            if (problem == null)
            {
                edit = session.Current.Clone();
                EditChanged();
                ShowBattery();
                Say(plan.Stage == 0 ? "The battery is charged, so the lights have their own colour back."
                    : "The battery is at " + battery.Percent + "%, so the lights turned " + (plan.Stage == 1 ? "orange." : "red."));
                return;
            }
            if (!asleep) await ReadMouse(true); // the settings may have changed on the mouse itself
            if (session != null) Warn(problem);
        }

        /// <summary>Reads the settings. Waiting changes are kept only if the mouse still holds what they were based on.</summary>
        private async Task<bool> ReadMouse(bool keepEdits)
        {
            MouseImage before = session.Current ?? lastRead;
            if (cover.Visible) Cover("Reading the mouse", "Keep it moving a little so it stays awake.");
            string problem = await Run("Reading the mouse", delegate(Action<int> progress) { session.ReadSettings(progress); });
            if (session == null) return false;
            if (problem != null)
            {
                if (session.Current == null)
                    Cover(asleep ? "The mouse is asleep" : "The mouse can't be read", asleep ? "Move it to wake it." : problem);
                else Warn(problem);
                return false;
            }

            lastRead = session.Current;
            bool same = before != null && before.SameAs(session.Current, MouseImage.ButtonsAt, 64) &&
                before.Data[MouseImage.ProfileAt] == session.Current.Data[MouseImage.ProfileAt];
            if (edit == null || !keepEdits || !same)
            {
                edit = session.Current.Clone();
                macrosPage.DropDrafts();
            }
            Uncover();
            EditChanged();

            List<string> odd = session.Current.LayoutProblems();
            if (odd.Count > 0)
                Warn("This mouse's memory isn't laid out as expected, so the app will only read it. Please use Copy report on the Backups page.");
            return true;
        }

        // ---- what the buttons do ----

        private async void ReadAgain()
        {
            if (working) return;
            if (ChangeCount() > 0 && !Ask.Confirm(this, "Read the mouse again?",
                "This drops the changes that are still waiting.", ChangeList(), "Drop them and read")) return;
            await ReadMouse(false);
        }

        private void UndoAll()
        {
            edit = Mouse.Clone();
            macrosPage.DropDrafts();
            EditChanged();
        }

        private async void Apply()
        {
            if (working || session == null) return;
            string refusal = session.Refusal(edit);
            if (refusal != null)
            {
                Warn(refusal);
                return;
            }
            List<string> lines = ChangeList();
            List<string> unfinished = macrosPage.Unfinished();
            foreach (string macro in unfinished) lines.Add(macro + " isn't finished, so it stays out");
            string about = "This changes profile " + session.Current.Profile + " in the mouse." +
                (session.HasBackup ? "" : " A backup is saved first.");
            if (!Ask.Confirm(this, "Write to the mouse?", about, lines, "Write")) return;

            MouseImage target = edit.Clone();
            string problem = null;
            if (!session.HasBackup)
                problem = await Run("Saving a backup first. Keep the mouse moving a little.",
                    delegate(Action<int> progress) { session.Backup(null, progress); });
            if (problem == null && session != null)
                problem = await Run("Writing to the mouse", delegate(Action<int> progress)
                {
                    session.Write(target, false, delegate(int percent, string name) { progress(percent); });
                });
            Finish(problem, lines.Count - unfinished.Count == 1 ? "Done. The mouse has the change." : "Done. The mouse has the changes.");
        }

        private void Finish(string problem, string good)
        {
            if (session == null) return;
            if (problem == null)
            {
                edit = session.Current.Clone();
                EditChanged();
                Say(good);
                return;
            }
            EditChanged();
            Warn(problem);
        }

        private async void BackUpNow()
        {
            if (working || session == null) return;
            string problem = await Run("Saving a backup. Keep the mouse moving a little.",
                delegate(Action<int> progress) { session.Backup(null, progress); });
            backupsPage.ListFiles();
            if (problem != null) Warn(problem);
            else Say("Backup saved: " + Path.GetFileName(session.BackupPath));
        }

        private async void Restore(string path)
        {
            if (working || session == null) return;
            MouseImage saved;
            try { saved = BackupFile.Load(path); }
            catch (Exception problem)
            {
                Warn(problem.Message);
                return;
            }
            string refusal = session.Refusal(saved);
            if (refusal != null)
            {
                Warn(refusal);
                return;
            }
            string about = "This puts every setting in the mouse's profile " + session.Current.Profile + " back to how it was in the backup" +
                (saved.Profile != session.Current.Profile ? ", which was made from profile " + saved.Profile : "") +
                ". The way it is now is backed up first." + (ChangeCount() > 0 ? " Changes that are still waiting are dropped." : "");
            List<string> lines = new List<string>();
            lines.Add(Path.GetFileNameWithoutExtension(path));
            if (!Ask.Confirm(this, "Restore this backup?", about, lines, "Restore")) return;

            string trouble = await Run("Backing up the way it is now. Keep the mouse moving a little.",
                delegate(Action<int> progress) { session.Backup(null, progress); });
            if (trouble == null && session != null)
                trouble = await Run("Restoring", delegate(Action<int> progress)
                {
                    session.Write(saved, true, delegate(int percent, string name) { progress(percent); });
                });
            if (trouble == null) macrosPage.DropDrafts();
            Finish(trouble, "Restored.");
        }

        private async void CopyReport()
        {
            if (working || session == null) return;
            StringBuilder text = new StringBuilder();
            string problem = await Run("Making the report", delegate
            {
                text.AppendLine("Click " + App.Version + " report (nothing was written to the mouse for it)");
                if (!demo) foreach (HidPart part in UsbMouse.List()) text.AppendLine("  " + part);
                Report.Describe(session, text);
            });
            if (problem != null)
            {
                Warn(problem);
                return;
            }
            try
            {
                Clipboard.SetText(text.ToString());
                Say("The report is copied. Paste it wherever you like.");
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                Warn("Another program is using the clipboard. Try again.");
            }
        }
    }

    /// <summary>A yes-or-no question with the list of what it is about.</summary>
    public static class Ask
    {
        public static bool Confirm(IWin32Window owner, string title, string about, List<string> lines, string yes)
        {
            using (Form form = new Form())
            {
                Dialogs.Shape(form, "Click", 440, 326);
                Label heading = Ui.Label(form, title, 14, 12, 412, 26);
                heading.Font = Ui.Heading;
                heading.ForeColor = Ui.HeadingColour;
                Ui.Label(form, about, 14, 44, 412, 52);
                TextBox list = new TextBox();
                list.Multiline = true;
                list.ReadOnly = true;
                list.ScrollBars = ScrollBars.Vertical;
                list.BackColor = SystemColors.Window;
                list.Bounds = Ui.R(14, 100, 412, 160);
                list.Lines = lines.ToArray();
                list.TabStop = false;
                form.Controls.Add(list);

                Panel footer = Dialogs.Footer(form, 440, 326);
                Dialogs.Answer(footer, yes, 200, 130, DialogResult.OK);
                Button no = Dialogs.Answer(footer, "Cancel", 338, 88, DialogResult.Cancel);
                form.CancelButton = no;
                form.ActiveControl = no;
                return form.ShowDialog(owner) == DialogResult.OK;
            }
        }
    }
}
