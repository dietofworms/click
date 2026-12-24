using System;

namespace Click
{
    /// <summary>
    /// Requests and answers: reading memory, writing memory, and the two status questions.
    /// Every request can safely be repeated, so a lost answer is simply asked for again.
    /// </summary>
    public sealed class MouseLink : IDisposable
    {
        private const int Attempts = 3;
        private readonly ITransport transport;

        /// <summary>How long to wait for one answer.</summary>
        public int TimeoutMs = 500;

        // Counters for the report.
        public int Requests;
        public int Retries;
        public int OddChecksums;

        public MouseLink(ITransport transport)
        {
            this.transport = transport;
        }

        public string Description { get { return transport.Description; } }
        public bool OnCable { get { return transport.OnCable; } }

        public void Dispose() { transport.Dispose(); }

        /// <summary>False when the receiver says the mouse is asleep or out of range.</summary>
        public bool IsOnline()
        {
            byte[] answer = Ask(Wire.CmdOnline, 0, null, 0, false);
            if (answer == null) throw new MouseGoneException("The mouse's receiver is not answering.");
            return answer.Length > 0 && answer[0] == 1;
        }

        /// <summary>Battery level in percent (the mouse only knows steps of ten), or -1 if it gave no usable answer.</summary>
        public int Battery()
        {
            byte[] answer = Ask(Wire.CmdBattery, 0, null, 0, false);
            if (answer == null || answer.Length == 0 || answer[0] > 10) return -1;
            return answer[0] * 10;
        }

        public byte[] Read(int address, int count)
        {
            byte[] result = new byte[count];
            int done = 0;
            while (done < count)
            {
                int part = Math.Min(Wire.MaxData, count - done);
                byte[] answer = Ask(Wire.CmdRead, address + done, null, part, true);
                if (answer == null) throw NoAnswer("reading", address + done);
                Array.Copy(answer, 0, result, done, part);
                done += part;
            }
            return result;
        }

        /// <summary>
        /// Writes, then reads the same bytes back. The mouse can acknowledge a write and still
        /// ignore it, so only the read counts as proof.
        /// </summary>
        public void WriteVerified(int address, byte[] data)
        {
            for (int done = 0; done < data.Length; done += Wire.MaxData)
            {
                int part = Math.Min(Wire.MaxData, data.Length - done);
                byte[] chunk = new byte[part];
                Array.Copy(data, done, chunk, 0, part);
                if (Ask(Wire.CmdWrite, address + done, chunk, part, true) == null)
                    throw NoAnswer("writing", address + done);
            }

            byte[] stored = Read(address, data.Length);
            for (int i = 0; i < data.Length; i++)
            {
                if (stored[i] != data[i])
                    throw new MouseException("The mouse did not keep a change (at " + (address + i).ToString("x4") +
                        ": sent " + data[i].ToString("x2") + ", it holds " + stored[i].ToString("x2") + ").");
            }
        }

        private MouseException NoAnswer(string doing, int address)
        {
            // A sleeping mouse and a missing one look the same from here, so ask the receiver.
            byte[] online = Ask(Wire.CmdOnline, 0, null, 0, false);
            if (online != null && online.Length > 0 && online[0] == 0) return new MouseAsleepException();
            return new MouseException("The mouse stopped answering while " + doing + " address " +
                address.ToString("x4") + ". Move it, then try again.");
        }

        /// <summary>Returns the data of the matching answer, or null if none came.</summary>
        private byte[] Ask(byte command, int address, byte[] data, int count, bool matchAddress)
        {
            byte[] request = Wire.Frame(command, address, data, count);
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                if (attempt > 0) Retries++;
                Requests++;
                transport.DiscardPending();
                transport.Send(request);

                int deadline = Environment.TickCount + TimeoutMs;
                while (true)
                {
                    int left = deadline - Environment.TickCount;
                    if (left <= 0) break;
                    byte[] report = transport.Receive(left);
                    if (report == null) break;
                    if (!Matches(report, request, matchAddress)) continue; // some other report, keep listening

                    if (report[2] != 0)
                        throw new MouseException("The mouse refused a request (" + Wire.Hex(request, 0, request.Length) + ").");
                    if (report.Length >= Wire.FrameLength && report[16] != Wire.Checksum(report, 0, 16)) OddChecksums++;

                    int size = Math.Min(report[5], report.Length - 6);
                    byte[] payload = new byte[size];
                    Array.Copy(report, 6, payload, 0, size);
                    return payload;
                }
            }
            return null;
        }

        private static bool Matches(byte[] report, byte[] request, bool matchAddress)
        {
            if (report.Length < 7 || report[0] != Wire.AnswerId || report[1] != request[1]) return false;
            if (!matchAddress) return true;
            return report[3] == request[3] && report[4] == request[4] && report[5] == request[5]
                && report.Length >= 6 + request[5];
        }
    }
}
