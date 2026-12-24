using System;

namespace Click
{
    /// <summary>Anything that goes wrong while talking to the mouse, worded for the person using it.</summary>
    public class MouseException : Exception
    {
        public MouseException(string message) : base(message) { }
        public MouseException(string message, Exception inner) : base(message, inner) { }
    }

    /// <summary>The receiver is there but the mouse is not answering it.</summary>
    public class MouseAsleepException : MouseException
    {
        public MouseAsleepException() : base("The mouse is asleep. Move it, then try again.") { }
    }

    /// <summary>The USB side has gone away (unplugged, or taken over by something else).</summary>
    public class MouseGoneException : MouseException
    {
        public MouseGoneException(string message) : base(message) { }
    }

    /// <summary>Carries 17-byte reports to and from a mouse, real or simulated.</summary>
    public interface ITransport : IDisposable
    {
        string Description { get; }
        bool OnCable { get; }

        /// <summary>Sends one request. Byte 0 is the report ID.</summary>
        void Send(byte[] frame);

        /// <summary>The next report from the mouse (byte 0 is its report ID), or null after the timeout.</summary>
        byte[] Receive(int timeoutMs);

        /// <summary>Throws away reports that arrived before now.</summary>
        void DiscardPending();
    }

    /// <summary>
    /// The format on the wire. A request is 17 bytes and so is its answer:
    ///
    ///   0        report ID: 08 to the mouse, 09 back
    ///   1        command
    ///   2        0 (in an answer: 0 means accepted)
    ///   3, 4     memory address, high byte first
    ///   5        number of data bytes, 0 to 10
    ///   6 to 15  data, padded with 0
    ///   16       checksum
    /// </summary>
    public static class Wire
    {
        public const int FrameLength = 17;
        public const int MaxData = 10;
        public const byte RequestId = 0x08;
        public const byte AnswerId = 0x09;

        public const byte CmdOnline = 0x03;
        public const byte CmdBattery = 0x04;
        public const byte CmdWrite = 0x07;
        public const byte CmdRead = 0x08;

        /// <summary>The value that makes a run of bytes and its checksum add up to 0x55.</summary>
        public static byte Checksum(byte[] data, int start, int count)
        {
            int left = 0x55;
            for (int i = 0; i < count; i++) left -= data[start + i];
            return (byte)(left & 0xFF);
        }

        public static byte[] Frame(byte command, int address, byte[] data, int count)
        {
            if (count < 0 || count > MaxData) throw new ArgumentOutOfRangeException("count");
            byte[] frame = new byte[FrameLength];
            frame[0] = RequestId;
            frame[1] = command;
            frame[3] = (byte)(address >> 8);
            frame[4] = (byte)address;
            frame[5] = (byte)count;
            if (data != null) Array.Copy(data, 0, frame, 6, Math.Min(count, data.Length));
            frame[16] = Checksum(frame, 0, 16);
            return frame;
        }

        public static string Hex(byte[] data, int start, int count)
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder(count * 3);
            for (int i = 0; i < count; i++)
            {
                if (i > 0) text.Append(' ');
                text.Append(data[start + i].ToString("x2"));
            }
            return text.ToString();
        }
    }
}
