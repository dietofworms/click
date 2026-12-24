using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace Click
{
    /// <summary>
    /// A plain-text account of what the app sees, for checking a new mouse. Making one only
    /// reads. It holds no serial numbers, file names or anything else about the PC.
    /// </summary>
    public static class Report
    {
        public static string Make()
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("Click " + App.Version + " report (nothing was written to the mouse)");
            try
            {
                text.AppendLine();
                text.AppendLine("USB parts found:");
                List<HidPart> parts = UsbMouse.List();
                foreach (HidPart part in parts) text.AppendLine("  " + part);
                if (parts.Count == 0) text.AppendLine("  none with vendor number 25a7");

                UsbMouse mouse = UsbMouse.Find();
                if (mouse == null)
                {
                    text.AppendLine();
                    text.AppendLine("No mouse with the expected parts, so nothing was read.");
                    return text.ToString();
                }
                using (MouseSession session = new MouseSession(mouse)) Describe(session, text);
            }
            catch (Exception problem)
            {
                text.AppendLine();
                text.AppendLine("Stopped: " + problem.Message);
            }
            return text.ToString();
        }

        public static void Describe(MouseSession session, StringBuilder text)
        {
            text.AppendLine();
            text.AppendLine("Connected: " + session.Link.Description);
            Stopwatch watch = Stopwatch.StartNew();
            MouseImage image = session.ReadSettings(null);
            watch.Stop();
            MouseLink link = session.Link;
            text.AppendLine("Read in " + watch.ElapsedMilliseconds + " ms: " + link.Requests + " requests, " +
                link.Retries + " repeated, " + link.OddChecksums + " answers with an odd checksum");
            int battery = link.Battery();
            text.AppendLine("Battery: " + (battery < 0 ? "no usable answer" : battery + "%"));

            List<string> problems = image.LayoutProblems();
            text.AppendLine("Memory layout: " + (problems.Count == 0
                ? "as expected"
                : "NOT as expected (" + string.Join(", ", problems.ToArray()) + ")"));

            text.AppendLine();
            text.AppendLine("Profile: " + image.Profile);
            text.AppendLine("Polling rate: " + image.PollingRate + " Hz");
            text.Append("DPI levels:");
            for (int i = 0; i < MouseImage.DpiLevels; i++) text.Append(" " + image.GetDpi(i));
            text.AppendLine();
            text.AppendLine("DPI level byte: " + image.Data[MouseImage.DpiByteAt]);
            text.AppendLine("Light: " + image.Light + ", colour " + Wire.Hex(image.Data, MouseImage.ColourAt, 3) +
                ", brightness " + image.Brightness + ", speed " + image.LightSpeed);
            foreach (ButtonInfo button in MouseImage.Buttons)
                text.AppendLine(button.Name + ": " + image.GetButton(button.Slot).Describe(image));

            text.AppendLine();
            text.AppendLine("Memory:");
            for (int at = 0; at < MouseImage.MainSize; at += 16)
                text.AppendLine("  " + at.ToString("x4") + "  " + Wire.Hex(image.Data, at, 16));
            for (int i = 0; i < MouseImage.ButtonCount; i++)
                text.AppendLine("  " + (MouseImage.SlotsAt + i * MouseImage.SlotSize).ToString("x4") + "  " +
                    Wire.Hex(image.Data, MouseImage.SlotsAt + i * MouseImage.SlotSize, MouseImage.SlotSize));
        }
    }
}
