using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Click
{
    /// <summary>Runs every test in this file and says what failed. No test framework needed.</summary>
    public static class Tests
    {
        private static int failures;
        private static string folder;

        public static int Main()
        {
            folder = Path.Combine(Path.GetTempPath(), "click-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            int count = 0;
            foreach (System.Reflection.MethodInfo test in typeof(Tests).GetMethods(
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic))
            {
                if (!test.Name.StartsWith("Test_")) continue;
                count++;
                try
                {
                    test.Invoke(null, null);
                    Console.WriteLine("ok    " + test.Name.Substring(5).Replace('_', ' '));
                }
                catch (System.Reflection.TargetInvocationException wrapped)
                {
                    failures++;
                    Console.WriteLine("FAIL  " + test.Name.Substring(5).Replace('_', ' ') + "\n      " + wrapped.InnerException);
                }
            }
            Directory.Delete(folder, true);
            Console.WriteLine();
            Console.WriteLine(count + " tests, " + failures + " failed");
            return failures == 0 ? 0 : 1;
        }

        // ---- helpers ----

        private static void Equal<T>(T expected, T actual, string what)
        {
            if (!object.Equals(expected, actual)) throw new Exception(what + ": expected " + expected + ", got " + actual);
        }

        private static void True(bool condition, string what)
        {
            if (!condition) throw new Exception(what);
        }

        private static T Throws<T>(Action action, string what) where T : Exception
        {
            try { action(); }
            catch (T expected) { return expected; }
            throw new Exception(what + ": expected " + typeof(T).Name);
        }

        private static string Hex(byte[] data) { return Wire.Hex(data, 0, data.Length); }

        private static MouseSession Session(SimulatedMouse mouse)
        {
            MouseSession session = new MouseSession(mouse);
            session.Link.TimeoutMs = 5;
            return session;
        }

        /// <summary>A session that has read the mouse and backed it up, ready to write.</summary>
        private static MouseSession Ready(SimulatedMouse mouse)
        {
            MouseSession session = Session(mouse);
            session.ReadSettings(null);
            session.Backup(Path.Combine(folder, Guid.NewGuid().ToString("N") + ".txt"), null);
            return session;
        }

        // ---- the format on the wire, against traffic others recorded from real mice ----

        private static void Test_a_whole_request_matches_recorded_traffic()
        {
            // Side button 6 types "b", side button 7 types "a", side button 6 types Shift+A.
            CheckFrame("08 07 00 01 a0 08 02 81 05 00 41 05 00 87 00 00 48", 5, ButtonAction.ForKey(Modifiers.None, 0x05));
            CheckFrame("08 07 00 02 00 08 02 81 04 00 41 04 00 89 00 00 e7", 8, ButtonAction.ForKey(Modifiers.None, 0x04));
            CheckFrame("08 07 00 01 a0 0a 04 80 02 00 81 04 00 40 02 00 4e", 5, ButtonAction.ForKey(Modifiers.Shift, 0x04));
        }

        private static void CheckFrame(string expected, int slot, ButtonAction action)
        {
            byte[] keys = action.EncodeKeys();
            Equal(expected, Hex(Wire.Frame(Wire.CmdWrite, MouseImage.SlotsAt + slot * MouseImage.SlotSize, keys,
                Math.Min(keys.Length, Wire.MaxData))), "frame");
        }

        private static void Test_key_combination_matches_recorded_traffic()
        {
            Equal("06 80 01 00 80 02 00 81 04 00 40 01 00 40 02 00 41 04 00 ff",
                Hex(ButtonAction.ForKey(Modifiers.Ctrl | Modifiers.Shift, 0x04).EncodeKeys()), "Ctrl+Shift+A");
        }

        private static void Test_media_key_matches_recorded_traffic()
        {
            Equal("02 82 cd 00 42 cd 00 f5", Hex(ButtonAction.ForMedia(0xCD).EncodeKeys()), "play / pause");
        }

        private static void Test_macro_matches_recorded_traffic()
        {
            Macro macro = new Macro("a");
            int[] clicks = { 0x01, 0x02, 0x04, 0x10, 0x08 };
            foreach (int click in clicks)
            {
                macro.Steps.Add(new MacroStep(EventKind.Mouse, click, true, 50));
                macro.Steps.Add(new MacroStep(EventKind.Mouse, click, false, 3));
            }
            macro.Steps.Add(new MacroStep(EventKind.Key, 0x05, true, 3));
            macro.Steps.Add(new MacroStep(EventKind.Modifier, 0x02, true, 1234));
            macro.Steps.Add(new MacroStep(EventKind.Key, 0x05, false, 3));
            macro.Steps.Add(new MacroStep(EventKind.Modifier, 0x02, false, 3));
            string expected = "00 0e 84 01 00 00 32 44 01 00 00 03 84 02 00 00 32 44 02 00 00 03 84 04 00 00 32 " +
                "44 04 00 00 03 84 10 00 00 32 44 10 00 00 03 84 08 00 00 32 44 08 00 00 03 81 05 00 00 03 " +
                "80 02 00 04 d2 41 05 00 00 03 40 02 00 00 03 a9";
            byte[] data = macro.Encode();
            Equal("02 61 00", Wire.Hex(data, 0, 3), "name");
            Equal(expected, Wire.Hex(data, 0x1E, (expected.Length + 1) / 3), "steps");
            Equal(0x1E + (expected.Length + 1) / 3, Macro.UsedLength(data), "length");
        }

        // ---- settings ----

        private static void Test_dpi_steps()
        {
            Equal((byte)0x00, Dpi.ToCode(100), "100");
            Equal((byte)0x0B, Dpi.ToCode(1000), "1000");
            Equal((byte)0x12, Dpi.ToCode(1600), "1600");
            Equal((byte)0x3B, Dpi.ToCode(5000), "5000");
            Equal((byte)0x77, Dpi.ToCode(10000), "10000");
            Equal((byte)0xBD, Dpi.ToCode(16000), "16000");
            for (int dpi = 100; dpi <= 16000; dpi += 100) Equal(dpi, Dpi.FromCode(Dpi.ToCode(dpi)), "there and back");
            for (int code = 1; code < 256; code++) True(Dpi.FromCode((byte)code) >= Dpi.FromCode((byte)(code - 1)), "rising");
        }

        private static void Test_every_button_action_survives_the_trip()
        {
            List<ButtonAction> actions = new List<ButtonAction>();
            actions.Add(ButtonAction.Nothing());
            actions.Add(ButtonAction.ForPollingCycle());
            actions.Add(ButtonAction.ForLightToggle());
            foreach (ClickKind click in Enum.GetValues(typeof(ClickKind))) actions.Add(ButtonAction.ForClick(click));
            foreach (DpiMove move in Enum.GetValues(typeof(DpiMove))) actions.Add(ButtonAction.ForDpi(move));
            foreach (MediaInfo media in KeyTable.Media) actions.Add(ButtonAction.ForMedia(media.Usage));
            foreach (KeyInfo key in KeyTable.Keys)
            {
                actions.Add(ButtonAction.ForKey(Modifiers.None, key.Usage));
                actions.Add(ButtonAction.ForKey(Modifiers.Ctrl | Modifiers.RightAlt, key.Usage));
            }
            foreach (Modifiers one in KeyTable.AllModifiers) actions.Add(ButtonAction.ForKey(one, 0));
            actions.Add(ButtonAction.ForRapidClicks(3, 58));
            actions.Add(ButtonAction.ForMacro(14, ButtonAction.RepeatWhileHeld));

            MouseImage image = new MouseImage();
            foreach (ButtonAction action in actions)
            {
                image.SetButton(9, action);
                ButtonAction back = image.GetButton(9);
                Equal(action.Kind, back.Kind, action.Describe(image));
                Equal(action.Describe(image), back.Describe(image), "words");
                Equal(Hex(action.EncodeRecord()), Hex(back.EncodeRecord()), "record");
                Equal(action.Repeat, back.Repeat, "repeat");
            }
        }

        private static void Test_unknown_button_records_are_kept_as_they_are()
        {
            MouseImage image = new MouseImage();
            image.Put(MouseImage.ButtonsAt, new byte[] { 0x08, 0x01, 0x00, 0x4C });
            ButtonAction action = image.GetButton(0);
            Equal(ActionKind.Other, action.Kind, "kind");
            image.SetButton(0, action);
            Equal("08 01 00 4c", Hex(image.Get(MouseImage.ButtonsAt, 4)), "bytes");
        }

        private static void Test_too_many_keys_for_a_button()
        {
            True(ButtonAction.KeyProblem(Modifiers.Ctrl | Modifiers.Shift, 4) == null, "two modifiers fit");
            True(ButtonAction.KeyProblem(Modifiers.Ctrl | Modifiers.Shift | Modifiers.Alt, 4) != null, "three don't");
            True(ButtonAction.KeyProblem(Modifiers.None, 0) != null, "no key at all");
        }

        private static void Test_macro_rules()
        {
            Macro macro = new Macro("run");
            True(macro.Problem() != null, "empty");
            macro.Steps.Add(new MacroStep(EventKind.Key, 4, true, 0));
            True(macro.Problem().Contains("never released"), "a stuck key is refused");
            macro.Steps.Add(new MacroStep(EventKind.Key, 4, false, 65535));
            Equal((string)null, macro.Problem(), "complete");
            macro.Name = "fifteen letters";
            True(macro.Problem() != null, "long name");
            macro.Name = "fourteen chars";
            for (int i = 0; i < 34; i++)
            {
                macro.Steps.Add(new MacroStep(EventKind.Key, 5, true, 1));
                macro.Steps.Add(new MacroStep(EventKind.Key, 5, false, 1));
            }
            Equal(70, macro.Steps.Count, "steps");
            Macro back = Macro.Decode(macro.Encode());
            Equal("fourteen chars", back.Name, "name");
            Equal(70, back.Steps.Count, "steps back");
            Equal(65535, back.Steps[1].PauseMs, "pause");
            macro.Steps.Add(new MacroStep(EventKind.Key, 5, false, 1));
            True(macro.Problem() != null, "71 steps");
        }

        private static void Test_no_two_keys_share_a_number_or_a_name()
        {
            HashSet<int> usages = new HashSet<int>();
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<System.Windows.Forms.Keys> windows = new HashSet<System.Windows.Forms.Keys>();
            foreach (KeyInfo key in KeyTable.Keys)
            {
                True(usages.Add(key.Usage), "number of " + key.Name);
                True(names.Add(key.Name), "name " + key.Name);
                if (key.Windows != System.Windows.Forms.Keys.None) True(windows.Add(key.Windows), "Windows key of " + key.Name);
            }
        }

        private static void Test_regions_do_not_overlap_and_stay_off_the_dpi_byte()
        {
            bool[] used = new bool[MouseImage.Size];
            foreach (Region region in MouseImage.Regions)
                for (int i = 0; i < region.Length; i++)
                {
                    True(!used[region.Address + i], region.Name + " overlaps");
                    used[region.Address + i] = true;
                }
            True(!used[MouseImage.DpiByteAt] && !used[MouseImage.DpiByteAt + 1], "DPI level byte");
            True(!used[MouseImage.ProfileAt], "profile byte");
        }

        // ---- talking to the (simulated) mouse ----

        private static void Test_reading_never_writes()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            HashSet<byte> commands = new HashSet<byte>();
            mouse.OnRequest = delegate(byte[] frame) { commands.Add(frame[1]); };
            MouseSession session = Ready(mouse);
            session.Link.Battery();
            StringBuilder text = new StringBuilder();
            Report.Describe(session, text);
            Equal(0, mouse.Writes.Count, "writes");
            foreach (byte command in commands)
                True(command == Wire.CmdRead || command == Wire.CmdOnline || command == Wire.CmdBattery, "command " + command);
            True(text.ToString().Contains("as expected"), text.ToString());
        }

        private static void Test_lost_answers_and_stray_reports_are_survived()
        {
            SimulatedMouse mouse = new SimulatedMouse { LoseAnswers = 0.05 };
            mouse.OnRequest = delegate { mouse.Inject(new byte[] { 0x01, 0, 0, 0, 0, 0, 0, 0 }); };
            MouseSession session = Session(mouse);
            MouseImage image = session.ReadSettings(null);
            True(session.Link.Retries > 0, "some answers were lost");
            for (int i = 0; i < MouseImage.MainSize; i++) Equal(mouse.Memory[i], image.Data[i], "byte " + i);
        }

        private static void Test_sleeping_mouse()
        {
            SimulatedMouse mouse = new SimulatedMouse { Asleep = true };
            MouseSession session = Session(mouse);
            Throws<MouseAsleepException>(delegate { session.ReadSettings(null); }, "reading");
            mouse.Asleep = false;
            int requests = 0;
            mouse.OnRequest = delegate { if (++requests == 20) mouse.Asleep = true; };
            Throws<MouseAsleepException>(delegate { session.ReadSettings(null); }, "falling asleep halfway");
        }

        private static void Test_changes_are_written_and_read_back()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            MouseSession session = Ready(mouse);
            MouseImage target = session.Current.Clone();
            target.SetButton(4, ButtonAction.ForKey(Modifiers.Shift, 0x1E));
            target.PollingRate = 500;
            target.SetDpi(1, 1600);
            target.Light = LightMode.Steady;
            target.LightColour = System.Drawing.Color.FromArgb(1, 2, 3);
            // The button already played keys, so only its key slot changes, not its record.
            Equal(5, session.Write(target, false, null), "settings written");
            Equal("0180: 04 80 02 00 81 1e 00 40 02 00", mouse.Writes[0], "keys first");
            Equal("018a: 41 1e 00 8f", mouse.Writes[1], "rest of the keys");

            MouseImage again = Session(mouse).ReadSettings(null);
            Equal("Shift + 1", again.GetButton(4).Describe(again), "button");
            Equal(500, again.PollingRate, "polling");
            Equal(1600, again.GetDpi(1), "dpi");
            Equal(LightMode.Steady, again.Light, "light");
            Equal(0, again.LayoutProblems().Count, "checksums");
            Equal(0, MouseSession.Differences(session.Current, target, false).Count, "nothing left to write");
        }

        private static void Test_only_the_changed_setting_is_written()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            MouseSession session = Ready(mouse);
            MouseImage target = session.Current.Clone();
            target.SetButton(0, ButtonAction.ForClick(ClickKind.Back));
            session.Write(target, false, null);
            Equal(1, mouse.Writes.Count, "writes");
            Equal("0060: 01 08 00 4c", mouse.Writes[0], "the write");
        }

        private static void Test_no_write_without_a_backup()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            MouseSession session = Session(mouse);
            MouseImage target = session.ReadSettings(null).Clone();
            target.PollingRate = 125;
            Throws<MouseException>(delegate { session.Write(target, false, null); }, "no backup");
            Equal(0, mouse.Writes.Count, "writes");
        }

        private static void Test_no_write_to_a_mouse_with_another_layout()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            mouse.Memory[MouseImage.ButtonsAt + 3] ^= 0x10;
            MouseSession session = Ready(mouse);
            MouseImage target = session.Current.Clone();
            target.PollingRate = 125;
            Throws<MouseException>(delegate { session.Write(target, false, null); }, "bad layout");
            Equal(0, mouse.Writes.Count, "writes");
        }

        private static void Test_no_write_after_the_profile_switch_was_moved()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            MouseSession session = Ready(mouse);
            MouseImage target = session.Current.Clone();
            target.PollingRate = 125;
            mouse.Memory[MouseImage.ProfileAt] = 1;
            True(Throws<MouseException>(delegate { session.Write(target, false, null); }, "profile").Message.Contains("other profile"), "says why");
            Equal(0, mouse.Writes.Count, "writes");
            session.ReadSettings(null);
            True(!session.HasBackup, "the other profile needs its own backup");
        }

        private static void Test_no_write_that_removes_the_last_left_click()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            MouseSession session = Ready(mouse);
            MouseImage target = session.Current.Clone();
            target.SetButton(7, ButtonAction.Nothing());
            Throws<MouseException>(delegate { session.Write(target, false, null); }, "no left click");
            target.SetButton(6, ButtonAction.ForClick(ClickKind.Left));
            Equal(2, session.Write(target, false, null), "swapped buttons are fine");
        }

        private static void Test_a_write_the_mouse_ignores_is_noticed()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            MouseSession session = Ready(mouse);
            byte[] tooLong = new byte[23];
            tooLong[0] = 7;
            Throws<MouseException>(delegate { session.Link.WriteVerified(MouseImage.SlotsAt, tooLong); }, "ignored write");
        }

        private static void Test_stopping_halfway_keeps_track()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            MouseSession session = Ready(mouse);
            MouseImage target = session.Current.Clone();
            for (int i = 0; i < 6; i++) target.SetButton(i, ButtonAction.ForClick(ClickKind.Back));
            mouse.OnRequest = delegate { if (mouse.Writes.Count == 3) mouse.Asleep = true; };
            Throws<MouseException>(delegate { session.Write(target, false, null); }, "asleep halfway");
            mouse.OnRequest = null;
            mouse.Asleep = false;

            session.ReadSettings(null);
            session.Write(target, false, null);
            for (int i = 0; i < 6; i++) Equal((byte)0x08, mouse.Memory[MouseImage.ButtonsAt + i * 4 + 1], "button " + i);
        }

        private static void Test_backup_and_restore_bring_back_every_byte()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            MouseSession session = Ready(mouse);
            string backup = session.BackupPath;
            byte[] before = (byte[])mouse.Memory.Clone();

            MouseImage target = session.Current.Clone();
            Macro macro = new Macro("hello");
            macro.Steps.Add(new MacroStep(EventKind.Key, 0x0B, true, 20));
            macro.Steps.Add(new MacroStep(EventKind.Key, 0x0B, false, 3));
            target.SetMacro(3, macro);
            target.SetButton(12, ButtonAction.ForMacro(3, 2));
            target.SetButton(13, ButtonAction.ForKey(Modifiers.Ctrl | Modifiers.Alt, 0x3A));
            target.SetDpi(4, 700);
            session.Write(target, false, null);
            True(Hex(before) != Hex(mouse.Memory), "something changed");

            session.Backup(Path.Combine(folder, "second.txt"), null);
            mouse.Writes.Clear();
            MouseImage saved = BackupFile.Load(backup);
            session.Write(saved, true, null);
            Equal(Hex(before), Hex(mouse.Memory), "memory");
            True(mouse.Writes.Count < 60, "only what differs is written, not all of the memory: " + mouse.Writes.Count);
        }

        private static void Test_no_backup_is_kept_when_the_profile_switch_was_moved()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            MouseSession session = Session(mouse);
            session.ReadSettings(null);
            mouse.Memory[MouseImage.ProfileAt] = 1;
            string path = Path.Combine(folder, "other profile.txt");
            Throws<MouseException>(delegate { session.Backup(path, null); }, "profile moved");
            True(!File.Exists(path) && !session.HasBackup, "nothing saved");
        }

        // ---- the keyboard ----

        private static void Test_captured_keys()
        {
            Equal("A", KeyCapture.Usage(0x41, 0x001E0001).ToString2(), "A");
            Equal("Enter", KeyCapture.Usage(0x0D, 0x001C0001).ToString2(), "Enter");
            Equal("Num Enter", KeyCapture.Usage(0x0D, 0x011C0001).ToString2(), "Num Enter");
            Equal("Up", KeyCapture.Usage(0x26, 0x01480001).ToString2(), "arrow");
            Equal("Num 8", KeyCapture.Usage(0x26, 0x00480001).ToString2(), "number pad without Num Lock");
            Equal("Num 8", KeyCapture.Usage(0x68, 0x00480001).ToString2(), "number pad");
            Equal(Modifiers.RightCtrl, KeyCapture.Modifier(0x11, 0x011D0001), "right Ctrl");
            Equal(Modifiers.Ctrl, KeyCapture.Modifier(0x11, 0x001D0001), "left Ctrl");
            Equal(Modifiers.RightShift, KeyCapture.Modifier(0x10, 0x00360001), "right Shift");
            Equal(Modifiers.None, KeyCapture.Modifier(0x41, 0x001E0001), "not a modifier");
        }

        private static void Test_the_icon_by_the_clock_shows_its_number()
        {
            for (int percent = 0; percent <= 100; percent += 10)
                foreach (bool fresh in new[] { true, false })
                {
                    BatteryState battery = new BatteryState { Percent = percent, Fresh = fresh };
                    using (System.Drawing.Bitmap picture = Tray.Draw(percent.ToString(), battery).ToBitmap())
                    {
                        System.Drawing.Color back = picture.GetPixel(0, 0);
                        int light = 0, edge = 0;
                        for (int x = 0; x < picture.Width; x++)
                            for (int y = 0; y < picture.Height; y++)
                            {
                                bool digit = picture.GetPixel(x, y).GetBrightness() > back.GetBrightness() + 0.3F;
                                if (digit) light++;
                                if (digit && (x == 0 || x == picture.Width - 1)) edge++;
                            }
                        True(light >= picture.Width, percent + "% shows only " + light + " light dots");
                        True(edge == 0, percent + "% runs off the icon");
                    }
                }
        }

        private static string ToString2(this int usage) { return KeyTable.KeyName(usage); }

        private static void Test_a_macro_with_no_steps_behind_it_is_refused()
        {
            MouseSession session = Ready(new SimulatedMouse());
            MouseImage target = session.Current.Clone();
            target.SetButton(12, ButtonAction.ForMacro(3, 1));
            Throws<MouseException>(delegate { session.Write(target, false, null); }, "empty macro");
        }

        private static void Test_clearing_a_macro()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            MouseSession session = Ready(mouse);
            MouseImage target = session.Current.Clone();
            Macro macro = new Macro("x");
            macro.Steps.Add(new MacroStep(EventKind.Key, 0x0B, true, 3));
            macro.Steps.Add(new MacroStep(EventKind.Key, 0x0B, false, 3));
            target.SetMacro(0, macro);
            session.Write(target, false, null);
            target = session.Current.Clone();
            target.ClearMacro(0);
            session.Write(target, false, null);
            True(Session(mouse).ReadSettings(null).GetMacro(0) == null, "gone");
        }

        private static void Test_damaged_backups_are_refused()
        {
            MouseSession session = Ready(new SimulatedMouse());
            string text = File.ReadAllText(session.BackupPath);
            string path = Path.Combine(folder, "damaged.txt");

            File.WriteAllText(path, text.Replace("0060: 05", "0060: 06"));
            Throws<MouseException>(delegate { BackupFile.Load(path); }, "changed byte");
            File.WriteAllText(path, text.Substring(0, text.Length / 2));
            Throws<MouseException>(delegate { BackupFile.Load(path); }, "cut short");
            File.WriteAllText(path, "shopping list");
            Throws<MouseException>(delegate { BackupFile.Load(path); }, "another file");
        }

        private static void Test_a_button_map_survives_saving()
        {
            string path = Path.Combine(folder, "maps", "map.txt");
            True(ButtonMap.Load(path).IsEmpty, "no file yet");
            ButtonMap map = new ButtonMap();
            map.Title = " Sha\u00e1man = main\r\n";
            map[0, 0] = "Stormstrike";
            map[1, 0] = "Earth = Shock\nx";
            map[3, 11] = new string('y', 60);
            map.Save(path);
            map[0, 5] = "Second save";
            map.Save(path);
            ButtonMap back = ButtonMap.Load(path);
            Equal("Sha\u00e1man = main", back.Title, "title");
            Equal("Stormstrike", back[0, 0], "alone");
            Equal("Earth = Shock x", back[1, 0], "with Shift");
            Equal(ButtonMap.MaxLength, back[3, 11].Length, "a long name is cut");
            Equal("Second save", back[0, 5], "second save");
            Equal("", back[2, 3], "an empty one");
            True(back.Uses(3) && !back.Uses(2), "which held keys are used");
            Equal(1, Directory.GetFiles(Path.GetDirectoryName(path)).Length, "files left behind");
            Throws<InvalidDataException>(delegate { ButtonMap.FromText("shopping list"); }, "another file");
        }

        private static void Test_the_map_follows_the_order_of_the_side_buttons()
        {
            for (int i = 0; i < ButtonMap.ButtonCount; i++)
                foreach (ButtonInfo button in MouseImage.Buttons)
                    if (button.Slot == ButtonMap.Slots[i]) Equal("Side " + (i + 1), button.Name, "slot " + button.Slot);
        }

        private static void Test_the_cheat_sheet_stays_inside_its_page()
        {
            ButtonMap map = new ButtonMap();
            string[] keys = new string[ButtonMap.ButtonCount];
            for (int button = 0; button < ButtonMap.ButtonCount; button++)
            {
                keys[button] = "Ctrl + Shift + Page Down";
                for (int held = 0; held < ButtonMap.Held.Length; held++) map[held, button] = new string('W', ButtonMap.MaxLength);
            }
            using (System.Drawing.Bitmap page = new System.Drawing.Bitmap(1100, 850))
            using (System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(page))
            {
                graphics.Clear(System.Drawing.Color.White);
                CheatSheet.Draw(graphics, new System.Drawing.RectangleF(50, 50, 1000, 750), map, keys);
                int inside = 0;
                for (int x = 0; x < page.Width; x++)
                    for (int y = 0; y < page.Height; y++)
                    {
                        if (page.GetPixel(x, y).GetBrightness() > 0.9F) continue;
                        True(x >= 48 && x <= 1052 && y >= 48 && y <= 802, "ink outside the page at " + x + ", " + y);
                        inside++;
                    }
                True(inside > 10000, "the page is nearly empty");
            }
        }

        private static BatteryHistory History(params int[] hoursAndLevels)
        {
            BatteryHistory history = new BatteryHistory(null);
            for (int i = 0; i < hoursAndLevels.Length; i += 2) history.Add(Start.AddHours(hoursAndLevels[i]), hoursAndLevels[i + 1]);
            return history;
        }

        private static readonly DateTime Start = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        private static void Test_battery_history_notes_changes_and_one_line_an_hour()
        {
            string path = Path.Combine(folder, "battery", "history.csv");
            BatteryHistory history = new BatteryHistory(path);
            True(history.Add(Start, 80), "first");
            True(!history.Add(Start.AddMinutes(30), 80), "same level, too soon");
            True(history.Add(Start.AddMinutes(31), 70), "changed");
            True(history.Add(Start.AddMinutes(95), 70), "same level, an hour later");
            True(!history.Add(Start.AddMinutes(90), 60), "the clock went back");
            File.AppendAllText(path, "rubbish\r\n2026-12-01 09:00:00Z,140\r\n");
            BatteryHistory back = new BatteryHistory(path);
            Equal(3, back.Readings.Count, "lines read back");
            Equal(Start.AddMinutes(31), back.Readings[1].At, "time");
            Equal(DateTimeKind.Utc, back.Readings[1].At.Kind, "kind of time");
            Equal(70, back.Readings[1].Percent, "level");
            True(back.Problem == null, "no problem");
        }

        private static void Test_the_guess_at_when_to_charge()
        {
            True(History().Guess(20) == null, "nothing known");
            True(History(0, 90, 5, 80).Guess(20) == null, "one drop");
            // 80 to 60 in 48 hours is 10% a day, so 60 to 20 takes 4 days.
            BatteryGuess guess = History(0, 90, 5, 80, 29, 70, 53, 60, 54, 60).Guess(20);
            Equal(10.0, Math.Round(guess.PercentPerDay, 6), "speed");
            Equal(Start.AddHours(53 + 96), guess.LowAt, "day");
            True(!guess.FromEarlierCharge, "this charge");
            // A single step up is noise, not a charge.
            Equal(guess.LowAt, History(0, 90, 5, 80, 29, 70, 40, 80, 41, 70, 53, 60).Guess(20).LowAt, "a wobble");
            // After a charge the earlier speed still counts, from the new level.
            BatteryGuess after = History(0, 90, 5, 80, 29, 70, 53, 60, 60, 80, 61, 100, 70, 90).Guess(20);
            True(after.FromEarlierCharge, "earlier charge");
            Equal(Start.AddHours(70 + 7 * 24), after.LowAt, "after charging");
            True(History(0, 90, 1, 80, 2, 70).Guess(20) == null, "drops too close together to say");
        }

        private static void Test_the_guess_in_words()
        {
            DateTime now = Start.AddHours(1);
            BatteryState battery = new BatteryState { Percent = 60, Fresh = true };
            BatteryGuess guess = new BatteryGuess { LowAt = now.AddDays(5), PercentPerDay = 8.2 };
            string line, more;
            BatteryPage.Words(battery, false, guess, now, out line, out more);
            True(line.StartsWith("Around ") && more.Contains("20%") && more.Contains("8% a day"), line + " / " + more);
            BatteryPage.Words(battery, true, guess, now, out line, out more);
            Equal("On the cable now", line, "cable");
            BatteryPage.Words(battery, false, null, now, out line, out more);
            Equal("Not known yet", line, "too little");
            guess.LowAt = now.AddDays(-1);
            BatteryPage.Words(battery, false, guess, now, out line, out more);
            Equal("Soon", line, "overdue");
            battery.Percent = 20;
            BatteryPage.Words(battery, false, guess, now, out line, out more);
            Equal("Now, when it suits you", line, "low");
        }

        private sealed class FakeEditor : IEditor
        {
            private readonly MouseImage image = Ready(new SimulatedMouse()).Current;
            public MouseImage Edit { get { return image; } }
            public MouseImage Mouse { get { return image; } }
            public void EditChanged() { }
        }

        private static void Test_names_typed_on_the_map_page_are_kept_per_held_key()
        {
            string path = Path.Combine(folder, "typed", "map.txt");
            using (ButtonMapPage page = new ButtonMapPage(new FakeEditor(), path))
            {
                page.ShowEdit();
                page.SaveNow();
                True(!File.Exists(path), "nothing typed, nothing saved");
                System.Windows.Forms.TextBox first = Find<System.Windows.Forms.TextBox>(page, "Side 1");
                System.Windows.Forms.ComboBox held = Find<System.Windows.Forms.ComboBox>(page, "Key held on the keyboard");
                first.Text = "Stormstrike";
                held.SelectedIndex = 1;
                Equal("", first.Text, "nothing yet with Shift");
                first.Text = "Earth Shock";
                held.SelectedIndex = 0;
                Equal("Stormstrike", first.Text, "back to no key");
                page.SaveNow();
            }
            ButtonMap map = ButtonMap.Load(path);
            Equal("Stormstrike", map[0, 0], "alone");
            Equal("Earth Shock", map[1, 0], "with Shift");

            File.WriteAllText(path, "shopping list");
            using (ButtonMapPage page = new ButtonMapPage(new FakeEditor(), path))
            {
                page.ShowEdit();
                Find<System.Windows.Forms.TextBox>(page, "Side 1").Text = "x";
                page.SaveNow();
            }
            Equal("shopping list", File.ReadAllText(path), "a file that can't be read stays as it is");
        }

        private static T Find<T>(System.Windows.Forms.Control parent, string name) where T : System.Windows.Forms.Control
        {
            foreach (System.Windows.Forms.Control child in parent.Controls)
            {
                if (child is T && child.AccessibleName == name) return (T)child;
                T below = Find<T>(child, name);
                if (below != null) return below;
            }
            return null;
        }

        // ---- app profiles ----

        /// <summary>Stands in for Windows: notes what is caught and sent.</summary>
        private sealed class FakeDesktop : IDesktop
        {
            public string Front = "notepad";
            public Modifiers Held;
            public int Refuse = -1;
            public readonly Dictionary<int, string> Catches = new Dictionary<int, string>();
            public readonly List<string> Sent = new List<string>();
            public event Action<int> Caught;
            public event Action FrontChanged;

            public string ProgramInFront() { return Front; }
            public Modifiers HeldNow() { return Held; }
            public void LetGo(int number) { Catches.Remove(number); }
            public void Dispose() { }

            public bool Catch(int number, Modifiers modifiers, int key)
            {
                if (number == Refuse) return false;
                Catches.Add(number, modifiers + " " + key.ToString("x2"));
                return true;
            }

            public void Send(List<Stroke> strokes)
            {
                Sent.Add(string.Join(", ", strokes.ConvertAll<string>(delegate(Stroke one) { return one.ToString(); }).ToArray()));
            }

            public void Bring(string program) { Front = program; FrontChanged(); }
            public void Press(int button) { Caught(button); }
        }

        private static AppSettings Switching()
        {
            AppSettings settings = new AppSettings();
            settings.On = true;
            settings.Default.Actions[0] = ButtonAction.ForKey(Modifiers.Ctrl, KeyTable.ByName("C").Usage);
            settings.Default.Actions[1] = ButtonAction.ForMedia(0xE9);
            settings.Default.Actions[2] = ButtonAction.ForClick(ClickKind.Back);
            return settings;
        }

        private static readonly DateTime Later = DateTime.UtcNow.AddYears(1);

        private static void Test_a_game_in_front_gets_everything_and_nothing_is_sent()
        {
            FakeDesktop desktop = new FakeDesktop();
            using (AppSwitch switcher = new AppSwitch(desktop))
            {
                switcher.Use(Switching());
                Equal(12, desktop.Catches.Count, "caught outside a game");
                Equal("Ctrl, Alt 70", desktop.Catches[0], "first combination");
                Equal("Ctrl, Alt 2d", desktop.Catches[3], "Insert instead of F4");
                desktop.Bring("WOW");
                Equal(0, desktop.Catches.Count, "caught in a game");
                desktop.Press(0); // one that was already on its way
                switcher.Step(Later);
                Equal(0, desktop.Sent.Count, "sent in a game");
                desktop.Bring("notepad");
                Equal(12, desktop.Catches.Count, "caught again afterwards");
            }
            Equal(0, desktop.Catches.Count, "caught after closing");
        }

        private static void Test_a_press_just_before_the_game_comes_to_the_front_is_dropped()
        {
            FakeDesktop desktop = new FakeDesktop();
            using (AppSwitch switcher = new AppSwitch(desktop))
            {
                switcher.Use(Switching());
                desktop.Held = Modifiers.Ctrl | Modifiers.Alt;
                desktop.Press(0);
                int before = desktop.Sent.Count;
                desktop.Front = "Wow"; // and Windows hasn't said so yet
                switcher.Step(Later);
                Equal(before, desktop.Sent.Count, "sent");
                Equal(0, desktop.Catches.Count, "caught");
                desktop.Front = null;
                switcher.Look();
                Equal(0, desktop.Catches.Count, "caught without knowing the program");
            }
        }

        private static void Test_an_action_waits_for_the_mouse_to_let_go()
        {
            FakeDesktop desktop = new FakeDesktop();
            using (AppSwitch switcher = new AppSwitch(desktop))
            {
                switcher.Use(Switching());
                desktop.Held = Modifiers.Ctrl | Modifiers.Alt;
                desktop.Press(0);
                Equal("e8 down, e8 up", string.Join(" | ", desktop.Sent.ToArray()), "only the empty key at first");
                switcher.Step(DateTime.UtcNow);
                Equal(1, desktop.Sent.Count, "still held");
                desktop.Held = Modifiers.None;
                switcher.Step(DateTime.UtcNow);
                Equal("a2 down, 43 down, 43 up, a2 up", desktop.Sent[1], "Ctrl + C");
                switcher.Step(Later);
                Equal(2, desktop.Sent.Count, "sent once");

                desktop.Held = Modifiers.Alt;
                desktop.Press(1);
                switcher.Step(Later);
                Equal("a4 up, af down, af up", desktop.Sent[3], "held too long, so let go here");
                desktop.Held = Modifiers.None;
                desktop.Press(2);
                switcher.Step(Later);
                Equal("m08 down, m08 up", desktop.Sent[5], "mouse button");
                desktop.Press(11);
                switcher.Step(Later);
                Equal(7, desktop.Sent.Count, "a button with nothing on it");
            }
        }

        private static void Test_switching_off_and_a_combination_that_is_taken()
        {
            FakeDesktop desktop = new FakeDesktop();
            desktop.Refuse = 4;
            using (AppSwitch switcher = new AppSwitch(desktop))
            {
                AppSettings settings = Switching();
                switcher.Use(settings);
                Equal(11, desktop.Catches.Count, "the rest is caught");
                Equal(4, switcher.Taken[0], "the one that is taken");
                MouseImage mouse = Ready(new SimulatedMouse()).Current.Clone();
                settings.PutSignals(mouse);
                string words = AppsPage.Words(settings, mouse, mouse, switcher, null);
                True(words.Contains("Ctrl + Alt + F5"), words);
                settings.On = false;
                switcher.Use(settings);
                Equal(0, desktop.Catches.Count, "off");
            }
        }

        private static void Test_setting_up_the_mouse_for_app_profiles_and_back()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            MouseSession session = Ready(mouse);
            byte[] before = (byte[])mouse.Memory.Clone();
            AppSettings settings = new AppSettings();
            MouseImage edit = session.Current.Clone();
            Equal(0, settings.SignalsIn(edit), "at first");
            settings.PutSignals(edit);
            Equal(12, settings.SignalsIn(edit), "set up");
            Equal("Ctrl + Alt + Insert", edit.GetButton(ButtonMap.Slots[3]).Describe(edit), "side 4");
            Equal("4", settings.Default.Actions[3].Describe(null), "what it did before is kept");
            True(AppsPage.Words(settings, session.Current, edit, null, null).Contains("Write to mouse"), "the next step");
            session.Write(edit, false, null);
            Equal(12, settings.SignalsIn(Session(mouse).ReadSettings(null)), "read back from the mouse");
            settings.FreeKey = Modifiers.Alt;
            Equal(0, settings.SignalsIn(edit), "another free key needs another write");
            settings.PutSignals(edit);
            Equal("4", settings.Default.Actions[3].Describe(null), "setting up twice doesn't lose it");
            settings.TakeSignals(edit);
            session.Write(edit, false, null);
            for (int i = 0; i < MouseImage.MainSize; i++) Equal(before[i], mouse.Memory[i], "byte " + i.ToString("x4"));
        }

        private static void Test_app_settings_survive_saving()
        {
            string path = Path.Combine(folder, "apps", "apps.txt");
            AppSettings settings = AppSettings.Load(path);
            True(!settings.On, "off until switched on");
            True(settings.For("wow").LeaveAlone, "WoW is left alone from the start");
            settings.On = true;
            settings.FreeKey = Modifiers.Ctrl;
            AppProfile code = new AppProfile(AppSettings.Tidy(" \"C:\\Programs\\Code.EXE\" "));
            settings.Profiles.Add(code);
            code.Actions[0] = ButtonAction.ForKey(Modifiers.Ctrl | Modifiers.RightShift, KeyTable.ByName("Num +").Usage);
            code.Actions[1] = ButtonAction.ForKey(Modifiers.Win, 0);
            code.Actions[2] = ButtonAction.ForKey(Modifiers.None, KeyTable.ByName("=").Usage);
            code.Actions[3] = ButtonAction.ForMedia(0xCD);
            code.Actions[11] = ButtonAction.ForClick(ClickKind.Forward);
            settings.Save(path);
            AppSettings back = AppSettings.Load(path);
            True(back.On, "on");
            Equal(Modifiers.Ctrl, back.FreeKey, "free key");
            Equal(3, back.Profiles.Count, "profiles");
            Equal("Code", back.Find("CODE").Program, "name");
            for (int i = 0; i < 12; i++)
                Equal(code.Actions[i].Kind + code.Actions[i].Describe(null), back.Find("code").Actions[i].Kind + back.Find("code").Actions[i].Describe(null), "side " + (i + 1));
            True(back.For("Wow").LeaveAlone && !back.For("other").LeaveAlone, "left alone");

            // Every key and media key can be written down and read back.
            for (int i = 0; i < KeyTable.Keys.Count; i++)
            {
                settings.Default.Actions[0] = ButtonAction.ForKey(Modifiers.Shift, KeyTable.Keys[i].Usage);
                Equal(KeyTable.Keys[i].Usage, AppSettings.FromText(settings.ToText()).Default.Actions[0].KeyUsage, KeyTable.Keys[i].Name);
            }
            foreach (MediaInfo media in KeyTable.Media)
            {
                settings.Default.Actions[0] = ButtonAction.ForMedia(media.Usage);
                Equal(media.Usage, AppSettings.FromText(settings.ToText()).Default.Actions[0].MediaUsage, media.Name);
                True(Strokes.MediaKey(media.Usage) != Strokes.Unused, media.Name + " has a Windows key");
            }

            AppSettings odd = AppSettings.FromText("Click apps 1\non = yes\n[everywhere else]\nleave alone = yes\nside 1 = key Ctrl + Alt + F1\n" +
                "side 2 = key Nonsense\nside 13 = key A\nside 3 = mouse 8\nside 4 = key\nside 5 = key A\n");
            True(!odd.Default.LeaveAlone, "everywhere else can't be left alone");
            Equal(ActionKind.Nothing, odd.Default.Actions[0].Kind, "its own combination would go round in circles");
            Equal(ActionKind.Nothing, odd.Default.Actions[1].Kind, "nonsense");
            Equal(ActionKind.Key, odd.Default.Actions[4].Kind, "the good line");
            Throws<InvalidDataException>(delegate { AppSettings.FromText("shopping list"); }, "another file");
        }

        private static void Test_what_is_sent_for_keys_with_a_twin()
        {
            Equal(true, Strokes.For(ButtonAction.ForKey(Modifiers.None, KeyTable.ByName("Num Enter").Usage), Modifiers.None)[0].Extended, "Num Enter");
            Equal(false, Strokes.For(ButtonAction.ForKey(Modifiers.None, KeyTable.ByName("Enter").Usage), Modifiers.None)[0].Extended, "Enter");
            Equal(true, Strokes.For(ButtonAction.ForKey(Modifiers.None, KeyTable.ByName("Left").Usage), Modifiers.None)[0].Extended, "Left");
            Equal(false, Strokes.For(ButtonAction.ForKey(Modifiers.None, KeyTable.ByName("Num 4").Usage), Modifiers.None)[0].Extended, "Num 4");
            int size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(WindowsDesktop.Input));
            Equal(IntPtr.Size == 8 ? 40 : 28, size, "size of what SendInput takes");
        }

        // ---- battery colours ----

        private static readonly DateTime Noon = new DateTime(2026, 12, 24, 12, 0, 0);

        /// <summary>Does what the window does for one battery reading. Returns the stage changed to, or -1.</summary>
        private static int Tend(BatteryLights lights, MouseSession session, int percent, DateTime now)
        {
            LightPlan plan = lights.Next(session.Current, percent, now);
            if (plan == null) return -1;
            lights.Begin(plan, session.Current, now);
            session.WriteLight(plan, session.BackupPath);
            lights.Done(plan, session.Current);
            return plan.Stage;
        }

        private static string Light(SimulatedMouse mouse) { return Wire.Hex(mouse.Memory, MouseImage.ColourAt, 10); }

        private static void Test_the_lights_follow_the_battery_and_come_back()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            MouseSession session = Ready(mouse);
            byte[] before = (byte[])mouse.Memory.Clone();
            BatteryLights lights = new BatteryLights(null);
            Equal(-1, Tend(lights, session, 10, Noon), "off from the start");
            lights.Switch(true);
            Equal(-1, Tend(lights, session, 40, Noon), "40%");
            Equal(1, Tend(lights, session, 30, Noon), "30%");
            Equal("ff 5a 00 fc 01 54", Light(mouse).Substring(0, 17), "steady orange");
            Equal(2, mouse.Writes.Count, "writes for one stage");
            Equal(-1, Tend(lights, session, 30, Noon), "still 30%");
            Equal(-1, Tend(lights, session, 40, Noon), "a wobble up");
            Equal(2, Tend(lights, session, 20, Noon), "20%");
            Equal(3, mouse.Writes.Count, "only the colour changes for red");
            Equal(-1, Tend(lights, session, 40, Noon), "charging");
            Equal(0, Tend(lights, session, 50, Noon), "charged enough");
            for (int i = 0; i < before.Length; i++) Equal(before[i], mouse.Memory[i], "byte " + i.ToString("x4"));
            Equal(-1, Tend(lights, session, 100, Noon), "nothing left to do");
        }

        private static void Test_the_own_colour_survives_a_crash()
        {
            string path = Path.Combine(folder, "lights", "lights.txt");
            SimulatedMouse mouse = new SimulatedMouse();
            MouseSession session = Ready(mouse);
            string own = Light(mouse);
            BatteryLights lights = new BatteryLights(path);
            lights.Switch(true);
            LightPlan plan = lights.Next(session.Current, 30, Noon);
            lights.Begin(plan, session.Current, Noon);
            session.WriteLight(plan, session.BackupPath); // and the app stops here, before Done

            lights = new BatteryLights(path);
            True(lights.On, "still on");
            session = Ready(mouse);
            True(lights.Showing(session.Current), "knows that the colour isn't the person's");
            int writes = mouse.Writes.Count;
            Equal(1, Tend(lights, session, 30, Noon), "finishes what it began");
            Equal(writes, mouse.Writes.Count, "without writing anything again");
            lights = new BatteryLights(path);
            Equal(0, Tend(lights, session, 90, Noon), "charged while the app was closed");
            Equal(own, Light(mouse), "own colour");

            // Switched off while the lights are orange: the own colour comes back too.
            Equal(1, Tend(lights, session, 30, Noon), "orange again");
            lights.Switch(false);
            Equal(0, Tend(lights, session, 30, Noon), "off");
            Equal(own, Light(mouse), "own colour again");
        }

        private static void Test_a_colour_picked_meanwhile_is_left_alone()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            MouseSession session = Ready(mouse);
            BatteryLights lights = new BatteryLights(null);
            lights.Switch(true);
            Tend(lights, session, 30, Noon);
            MouseImage target = session.Current.Clone();
            target.LightColour = System.Drawing.Color.FromArgb(0, 0, 255);
            session.Write(target, false, null);
            Equal(-1, Tend(lights, session, 30, Noon), "not orange again");
            Equal(2, Tend(lights, session, 20, Noon), "but red at 20%");
            Equal(0, Tend(lights, session, 60, Noon), "back");
            Equal("00 00 ff 56 01 54", Light(mouse).Substring(0, 17), "the newer colour");

            Tend(lights, session, 30, Noon);
            session.Write(target, false, null);
            int writes = mouse.Writes.Count;
            Equal(-1, Tend(lights, session, 100, Noon), "charged, and the colour is already the person's");
            Equal(writes, mouse.Writes.Count, "nothing written");

            target.Light = LightMode.Off;
            session.Write(target, false, null);
            writes = mouse.Writes.Count;
            Equal(-1, Tend(lights, session, 10, Noon.AddDays(1)), "lights that are off");
            Equal(-1, Tend(lights, session, 90, Noon.AddDays(1)), "stay off");
            Equal(writes, mouse.Writes.Count, "nothing written for lights that are off");
        }

        private static void Test_battery_colours_have_a_daily_limit()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            MouseSession session = Ready(mouse);
            BatteryLights lights = new BatteryLights(null);
            lights.Switch(true);
            int done = 0;
            for (int i = 0; i < 20; i++) if (Tend(lights, session, i % 2 == 0 ? 10 : 100, Noon) >= 0) done++;
            Equal(BatteryLights.MostPerDay, done, "changes in one day");
            True(Tend(lights, session, 10, Noon.AddDays(1)) >= 0, "the next day");
        }

        private static void Test_battery_colours_write_only_what_is_safe()
        {
            SimulatedMouse mouse = new SimulatedMouse();
            MouseSession session = Session(mouse);
            session.ReadSettings(null);
            LightPlan plan = new LightPlan { Stage = 1, Colour = System.Drawing.Color.Orange, Mode = LightMode.Steady };
            Throws<MouseException>(delegate { session.WriteLight(plan, null); }, "no backup");
            string backup = Ready(mouse).BackupPath;
            mouse.Memory[MouseImage.ProfileAt] = 1;
            Throws<MouseException>(delegate { session.WriteLight(plan, backup); }, "the other profile came on");
            session.ReadSettings(null);
            Throws<MouseException>(delegate { session.WriteLight(plan, backup); }, "a backup of the other profile");
            mouse.Memory[MouseImage.ProfileAt] = 0;
            session.ReadSettings(null);
            mouse.Asleep = true;
            Throws<MouseAsleepException>(delegate { session.WriteLight(plan, backup); }, "asleep");
            Equal(0, mouse.Writes.Count, "written");

            string path = Path.Combine(folder, "lights", "odd.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "Click battery colours 1\non = yes\nprofile 1 stage = 1\nprofile 1 own = purple Steady\n");
            BatteryLights odd = new BatteryLights(path);
            True(!odd.On && !odd.Usable && odd.Problem != null, "a damaged file switches it off");
            odd.Switch(true);
            True(!odd.On && File.ReadAllText(path).Contains("purple"), "and stays as it is");
        }

        private static void Test_the_icon_has_a_drawing_for_each_size()
        {
            foreach (int size in new int[] { 16, 20, 24, 28, 30, 32, 36, 40, 42, 48, 60, 64, 72, 96 })
                using (Stream file = typeof(Ui).Assembly.GetManifestResourceStream("Click.ico"))
                using (System.Drawing.Icon icon = new System.Drawing.Icon(file, size, size))
                    Equal(size, icon.Width, "drawing");
            using (System.Drawing.Icon icon = Ui.AppIcon()) True(icon.Handle != IntPtr.Zero, "the window's icon");
        }
    }
}
