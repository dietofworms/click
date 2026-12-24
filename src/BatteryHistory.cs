using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Click
{
    /// <summary>One battery level the mouse gave, and when (in UTC).</summary>
    public struct BatteryReading
    {
        public readonly DateTime At;
        public readonly int Percent;
        public BatteryReading(DateTime at, int percent) { At = at; Percent = percent; }
    }

    /// <summary>When the battery should be down to the level the app warns at.</summary>
    public sealed class BatteryGuess
    {
        public DateTime LowAt;
        public double PercentPerDay;
        public bool FromEarlierCharge;
    }

    /// <summary>
    /// The levels seen over time. A line is added when the level changes, and otherwise once an
    /// hour while the mouse is awake, to a text file that can be opened in a spreadsheet.
    /// </summary>
    public sealed class BatteryHistory
    {
        private const string Format = "yyyy-MM-dd HH:mm:ss'Z'";
        private static readonly TimeSpan Again = TimeSpan.FromHours(1);
        private static readonly TimeSpan ShortestRun = TimeSpan.FromHours(3);

        private readonly string path; // null keeps it in memory only, for the demo
        private readonly List<BatteryReading> readings = new List<BatteryReading>();

        public IList<BatteryReading> Readings { get { return readings.AsReadOnly(); } }

        /// <summary>What went wrong with the file, or null. The history then lives until the app closes.</summary>
        public string Problem { get; private set; }

        public static string FilePath { get { return Path.Combine(BackupFile.DataFolder, "Battery history.csv"); } }

        public BatteryHistory(string path)
        {
            this.path = path;
            if (path == null || !File.Exists(path)) return;
            try
            {
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string[] parts = line.Split(',');
                    DateTime at;
                    int percent;
                    if (parts.Length != 2 || // the title line and anything damaged are passed over
                        !DateTime.TryParseExact(parts[0].Trim(), Format, CultureInfo.InvariantCulture,
                            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out at) ||
                        !int.TryParse(parts[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out percent) || percent > 100) continue;
                    if (readings.Count == 0 || at > readings[readings.Count - 1].At) readings.Add(new BatteryReading(at, percent));
                }
            }
            catch (IOException trouble) { Problem = trouble.Message; }
            catch (UnauthorizedAccessException trouble) { Problem = trouble.Message; }
        }

        /// <summary>Takes a level that the mouse just gave. True if it was worth a line.</summary>
        public bool Add(DateTime at, int percent)
        {
            if (readings.Count > 0)
            {
                BatteryReading last = readings[readings.Count - 1];
                if (at <= last.At || percent == last.Percent && at - last.At < Again) return false;
            }
            readings.Add(new BatteryReading(at, percent));
            if (path == null) return true;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                string line = at.ToString(Format, CultureInfo.InvariantCulture) + "," + percent.ToString(CultureInfo.InvariantCulture) + "\r\n";
                if (!File.Exists(path)) line = "time (UTC),battery %\r\n" + line;
                File.AppendAllText(path, line, Encoding.UTF8);
                Problem = null;
            }
            catch (IOException trouble) { Problem = trouble.Message; }
            catch (UnauthorizedAccessException trouble) { Problem = trouble.Message; }
            return true;
        }

        /// <summary>
        /// The levels at which the battery first got lower, one list per charge. A rise of a
        /// single step is not a charge: a battery that was just working hard recovers that much.
        /// </summary>
        private List<List<BatteryReading>> Runs()
        {
            List<List<BatteryReading>> runs = new List<List<BatteryReading>>();
            List<BatteryReading> run = null;
            foreach (BatteryReading reading in readings)
            {
                int lowest = run == null ? 0 : run[run.Count - 1].Percent;
                if (run == null || reading.Percent >= lowest + 20 || reading.Percent == 100 && lowest < 100)
                {
                    run = new List<BatteryReading>();
                    runs.Add(run);
                    run.Add(reading);
                }
                else if (reading.Percent < lowest) run.Add(reading);
            }
            return runs;
        }

        /// <summary>
        /// A guess from how fast the level has been dropping, nights and all, or null while there
        /// is too little to go on. It measures between drops and not from the first level, because nobody knows
        /// how far into its first step the battery was.
        /// </summary>
        public BatteryGuess Guess(int lowPercent)
        {
            List<List<BatteryReading>> runs = Runs();
            for (int i = runs.Count - 1; i >= 0; i--)
            {
                List<BatteryReading> run = runs[i];
                if (run.Count < 3) continue;
                TimeSpan took = run[run.Count - 1].At - run[1].At;
                if (took < ShortestRun) continue;
                BatteryGuess guess = new BatteryGuess();
                guess.PercentPerDay = (run[1].Percent - run[run.Count - 1].Percent) / took.TotalDays;
                guess.FromEarlierCharge = i < runs.Count - 1;
                List<BatteryReading> now = runs[runs.Count - 1];
                BatteryReading last = now[now.Count - 1];
                double days = Math.Max(0, last.Percent - lowPercent) / guess.PercentPerDay;
                guess.LowAt = last.At.AddDays(Math.Min(days, 3650));
                return guess;
            }
            return null;
        }
    }
}
