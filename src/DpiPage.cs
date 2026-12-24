using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Click
{
    /// <summary>DPI levels and polling rate.</summary>
    public sealed class DpiPage : Page
    {
        private readonly NumericUpDown[] numbers = new NumericUpDown[MouseImage.DpiLevels];
        private readonly Slider[] sliders = new Slider[MouseImage.DpiLevels];
        private readonly RadioButton[] rates = new RadioButton[MouseImage.PollingRates.Length];

        public DpiPage(IEditor editor) : base(editor, "DPI")
        {
            GroupBox levels = Ui.Group(this, "DPI levels", 10, 8, 812, 322);
            Ui.Label(levels, "The buttons behind the wheel step through these.", 14, 24, 780, 18);
            for (int i = 0; i < numbers.Length; i++)
            {
                int level = i;
                int y = 58 + i * 50;
                Ui.Label(levels, "Level " + (i + 1) + ":", 14, y + 4, 60, 18);
                sliders[i] = Ui.Slider(levels, Stops(), 76, y, 630, delegate(int value) { SetDpi(level, value); });
                sliders[i].AccessibleName = "DPI level " + (i + 1);
                NumericUpDown number = Ui.Number(levels, 714, y + 1, 84, Dpi.Min, Dpi.Max, Dpi.Step);
                number.AccessibleName = "DPI level " + (i + 1);
                number.ValueChanged += delegate
                {
                    if (!Filling) SetDpi(level, (int)Math.Round(number.Value / Dpi.Step) * Dpi.Step);
                };
                numbers[i] = number;
            }

            GroupBox polling = Ui.Group(this, "Polling rate", 10, 338, 812, 116);
            Ui.Label(polling, "How often the mouse reports to the PC. Lower rates save battery.", 14, 24, 780, 18);
            for (int i = 0; i < rates.Length; i++)
            {
                int rate = MouseImage.PollingRates[i];
                rates[i] = Ui.Radio(polling, rate + " Hz", 14 + i * 124, 60, 116,
                    delegate { Editor.Edit.PollingRate = rate; Editor.EditChanged(); });
            }
        }

        /// <summary>Fine steps where they matter, coarser ones higher up; the box takes any hundred.</summary>
        private static int[] Stops()
        {
            List<int> stops = new List<int>();
            for (int i = 100; i < 3200; i += 100) stops.Add(i);
            for (int i = 3200; i < 6400; i += 200) stops.Add(i);
            for (int i = 6400; i <= 16000; i += 400) stops.Add(i);
            return stops.ToArray();
        }

        private void SetDpi(int level, int value)
        {
            Editor.Edit.SetDpi(level, value);
            Editor.EditChanged();
        }

        protected override void Fill()
        {
            for (int i = 0; i < numbers.Length; i++)
            {
                numbers[i].Value = Editor.Edit.GetDpi(i);
                sliders[i].Stop = Editor.Edit.GetDpi(i);
            }
            for (int i = 0; i < rates.Length; i++) rates[i].Checked = MouseImage.PollingRates[i] == Editor.Edit.PollingRate;
        }
    }
}
