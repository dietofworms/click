using System;

namespace Click
{
    /// <summary>
    /// The mouse stores a DPI level as a step number for its sensor, roughly 84 DPI a step.
    /// Settings go from 100 to 16000 in hundreds, so 160 of the 190 step numbers are used and
    /// the ones listed here are passed over.
    /// </summary>
    public static class Dpi
    {
        public const int Min = 100;
        public const int Max = 16000;
        public const int Step = 100;
        public const int Highest = 0xBD;

        private static readonly byte[] Skipped =
        {
            0x01, 0x08, 0x0F, 0x15, 0x1C, 0x22, 0x24, 0x2B, 0x31, 0x37,
            0x3D, 0x43, 0x49, 0x4F, 0x55, 0x5B, 0x61, 0x67, 0x6D, 0x73,
            0x79, 0x7F, 0x85, 0x8B, 0x91, 0x97, 0x9D, 0xA3, 0xA9, 0xAF
        };

        public static byte ToCode(int dpi)
        {
            if (dpi < Min || dpi > Max || dpi % Step != 0) throw new ArgumentOutOfRangeException("dpi");
            int wanted = dpi / Step - 1;
            for (int code = 0; code <= Highest; code++)
            {
                if (Array.IndexOf(Skipped, (byte)code) >= 0) continue;
                if (wanted-- == 0) return (byte)code;
            }
            throw new InvalidOperationException();
        }

        /// <summary>The DPI for a step number. A passed-over number counts as the setting just above it.</summary>
        public static int FromCode(byte code)
        {
            int dpi = Min;
            for (int i = 0; i < code && i <= Highest; i++)
                if (Array.IndexOf(Skipped, (byte)i) < 0) dpi += Step;
            return Math.Min(dpi, Max);
        }
    }
}
