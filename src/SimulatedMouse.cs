using System;
using System.Collections.Generic;
using System.Threading;

namespace Click
{
    /// <summary>
    /// A pretend mouse for trying the app (start it with --demo) and for the tests. It answers
    /// like the real one is described to: it falls asleep, loses the odd answer, and accepts
    /// some writes that it then ignores.
    /// </summary>
    public sealed class SimulatedMouse : ITransport
    {
        public readonly byte[] Memory = new byte[MouseImage.Size];
        private readonly Queue<byte[]> answers = new Queue<byte[]>();
        private readonly Random random = new Random(913);

        public bool Asleep;
        public bool Unplugged;
        public int BatteryTenths = 8;
        public double LoseAnswers;
        public int DelayMs;

        /// <summary>Writes that reached the memory, as "address: bytes", for the tests.</summary>
        public readonly List<string> Writes = new List<string>();

        /// <summary>Called before each request is handled.</summary>
        public Action<byte[]> OnRequest;

        public string Description { get { return "Simulated mouse"; } }
        public bool OnCable { get; set; }

        public SimulatedMouse()
        {
            for (int i = 0; i < Memory.Length; i++) Memory[i] = 0xFF;
            for (int i = 0; i < 0x60; i++) Memory[i] = 0;

            MouseImage image = new MouseImage();
            image.PollingRate = 1000;
            Copy(image, MouseImage.PollingAt, 2);
            Memory[MouseImage.DpiByteAt] = 5;
            Memory[MouseImage.DpiByteAt + 1] = 0x50;

            int[] levels = { 1000, 2000, 4000, 8000, 16000 };
            for (int i = 0; i < levels.Length; i++) image.SetDpi(i, levels[i]);
            Copy(image, MouseImage.DpiAt, 20);
            image.LightColour = System.Drawing.Color.FromArgb(255, 0, 0);
            image.Light = LightMode.Neon;
            image.Brightness = 255;
            image.LightSpeed = 3;
            Copy(image, MouseImage.ColourAt, 10);

            image.SetButton(7, ButtonAction.ForClick(ClickKind.Left));
            image.SetButton(6, ButtonAction.ForClick(ClickKind.Right));
            image.SetButton(10, ButtonAction.ForClick(ClickKind.Middle));
            image.SetButton(11, ButtonAction.ForRapidClicks(3, 0x3A));
            int[] slots = { 0, 1, 2, 3, 4, 5, 8, 9, 12, 13, 14, 15 };
            int[] keys = { 0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x2D, 0x2E };
            for (int i = 0; i < slots.Length; i++)
            {
                image.SetButton(slots[i], ButtonAction.ForKey(Modifiers.None, keys[i]));
                Copy(image, MouseImage.SlotsAt + slots[i] * MouseImage.SlotSize, 8);
            }
            Copy(image, MouseImage.ButtonsAt, 64);
        }

        private void Copy(MouseImage from, int address, int count)
        {
            Array.Copy(from.Data, address, Memory, address, count);
        }

        public void Send(byte[] frame)
        {
            if (Unplugged) throw new MouseGoneException("The mouse was unplugged.");
            if (DelayMs > 0) Thread.Sleep(DelayMs);
            if (OnRequest != null) OnRequest(frame);
            if (frame.Length != Wire.FrameLength || frame[0] != Wire.RequestId ||
                frame[16] != Wire.Checksum(frame, 0, 16)) return; // a damaged request gets no answer

            byte[] answer = (byte[])frame.Clone();
            answer[0] = Wire.AnswerId;
            int address = frame[3] << 8 | frame[4];
            int count = frame[5];
            switch (frame[1])
            {
                case Wire.CmdOnline: // the receiver answers this one itself
                    answer[5] = 1;
                    answer[6] = (byte)(Asleep ? 0 : 1);
                    break;
                case Wire.CmdBattery:
                    if (Asleep) return;
                    answer[5] = 1;
                    answer[6] = (byte)BatteryTenths;
                    break;
                case Wire.CmdRead:
                    if (Asleep || address + count > Memory.Length) return;
                    Array.Copy(Memory, address, answer, 6, count);
                    break;
                case Wire.CmdWrite:
                    if (Asleep || address + count > Memory.Length) return;
                    Store(address, frame, count);
                    break;
                default:
                    return;
            }
            answer[16] = Wire.Checksum(answer, 0, 16);
            if (random.NextDouble() < LoseAnswers) return;
            lock (answers) answers.Enqueue(answer);
        }

        private void Store(int address, byte[] frame, int count)
        {
            Writes.Add(address.ToString("x4") + ": " + Wire.Hex(frame, 6, count));
            // An over-long key list is acknowledged and dropped.
            bool startsSlot = address >= MouseImage.SlotsAt && address < MouseImage.MacrosAt &&
                (address - MouseImage.SlotsAt) % MouseImage.SlotSize == 0;
            if (startsSlot && frame[6] > ButtonAction.MaxKeyEvents && frame[6] != 0xFF) return;
            Array.Copy(frame, 6, Memory, address, count);
        }

        /// <summary>Puts any report in the queue, as if the mouse had sent it by itself.</summary>
        public void Inject(byte[] report)
        {
            lock (answers) answers.Enqueue(report);
        }

        public byte[] Receive(int timeoutMs)
        {
            lock (answers) return answers.Count > 0 ? answers.Dequeue() : null;
        }

        public void DiscardPending()
        {
            lock (answers) answers.Clear();
        }

        public void Dispose() { }
    }
}
