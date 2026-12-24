using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Click
{
    /// <summary>One of the several "devices" Windows shows for a single USB mouse.</summary>
    public sealed class HidPart
    {
        public string Path;
        public int Product;
        public int Version;
        public int UsagePage;
        public int Usage;
        public int InputLength;
        public int OutputLength;
        public int FeatureLength;

        public override string ToString()
        {
            return "product " + Product.ToString("x4") + " version " + Version.ToString("x4") +
                " page " + UsagePage.ToString("x4") + " usage " + Usage.ToString("x4") +
                " input " + InputLength + " output " + OutputLength + " feature " + FeatureLength;
        }
    }

    /// <summary>
    /// The real mouse, reached through Windows' own HID functions. Requests go out as feature
    /// reports on one part of the device and the answers come in on another.
    /// </summary>
    public sealed class UsbMouse : ITransport
    {
        public const int Vendor = 0x25A7;
        public const int ProductCable = 0xFA08;
        public const int ProductReceiver = 0xFA07;
        private const int RequestPage = 0xFF02;
        private const int AnswerPage = 0xFF01;

        private readonly SafeFileHandle request;
        private readonly SafeFileHandle answer;
        private readonly int featureLength;
        private readonly int inputLength;
        private readonly bool cable;

        // One read is kept waiting at all times once started, in memory Windows may write to.
        private readonly IntPtr buffer;
        private readonly IntPtr overlapped;
        private readonly IntPtr ready;
        private bool reading;
        private bool disposed;

        public bool OnCable { get { return cable; } }

        public string Description
        {
            get { return cable ? "Impact Elite M913 (cable)" : "Impact Elite M913 (wireless receiver)"; }
        }

        private UsbMouse(HidPart requestPart, HidPart answerPart)
        {
            cable = requestPart.Product == ProductCable;
            featureLength = requestPart.FeatureLength;
            inputLength = answerPart.InputLength;
            request = Open(requestPart.Path, 0);
            try
            {
                answer = Open(answerPart.Path, Native.FILE_FLAG_OVERLAPPED);
            }
            catch
            {
                request.Dispose();
                throw;
            }
            Native.HidD_SetNumInputBuffers(answer, 64);
            buffer = Marshal.AllocHGlobal(inputLength);
            overlapped = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Native.OVERLAPPED)));
            ready = Native.CreateEvent(IntPtr.Zero, true, false, null);
        }

        private static SafeFileHandle Open(string path, uint flags)
        {
            SafeFileHandle handle = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE,
                Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, flags, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                handle.Dispose();
                throw new MouseGoneException("Windows would not open the mouse: " + new Win32Exception(error).Message);
            }
            return handle;
        }

        /// <summary>Opens the mouse if it is there, preferring the cable. Null if it isn't.</summary>
        public static UsbMouse Find()
        {
            List<HidPart> parts = List();
            foreach (int product in new[] { ProductCable, ProductReceiver })
            {
                HidPart requestPart = null, answerPart = null;
                foreach (HidPart part in parts)
                {
                    if (part.Product != product) continue;
                    if (part.UsagePage == RequestPage && part.FeatureLength >= Wire.FrameLength) requestPart = part;
                    if (part.UsagePage == AnswerPage && part.InputLength >= Wire.FrameLength) answerPart = part;
                }
                if (requestPart != null && answerPart != null) return new UsbMouse(requestPart, answerPart);
            }
            return null;
        }

        /// <summary>
        /// Every part of every connected device that carries the mouse's vendor number. Other
        /// devices are skipped by name and never opened.
        /// </summary>
        public static List<HidPart> List()
        {
            List<HidPart> parts = new List<HidPart>();
            Guid hid;
            Native.HidD_GetHidGuid(out hid);
            IntPtr set = Native.SetupDiGetClassDevs(ref hid, null, IntPtr.Zero,
                Native.DIGCF_PRESENT | Native.DIGCF_DEVICEINTERFACE);
            if (set == new IntPtr(-1)) return parts;
            try
            {
                Native.SP_DEVICE_INTERFACE_DATA item = new Native.SP_DEVICE_INTERFACE_DATA();
                item.cbSize = Marshal.SizeOf(typeof(Native.SP_DEVICE_INTERFACE_DATA));
                for (int i = 0; Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hid, i, ref item); i++)
                {
                    string path = PathOf(set, ref item);
                    if (path == null || path.IndexOf("vid_" + Vendor.ToString("x4"), StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    HidPart part = Describe(path);
                    if (part != null) parts.Add(part);
                }
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(set);
            }
            return parts;
        }

        private static string PathOf(IntPtr set, ref Native.SP_DEVICE_INTERFACE_DATA item)
        {
            int size;
            Native.SetupDiGetDeviceInterfaceDetail(set, ref item, IntPtr.Zero, 0, out size, IntPtr.Zero);
            if (size <= 4) return null;
            IntPtr detail = Marshal.AllocHGlobal(size);
            try
            {
                // The structure is a size field followed by the text. Windows wants the size it
                // has with its own padding: 8 in a 64-bit program, 6 in a 32-bit one.
                Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                if (!Native.SetupDiGetDeviceInterfaceDetail(set, ref item, detail, size, out size, IntPtr.Zero)) return null;
                return Marshal.PtrToStringUni(new IntPtr(detail.ToInt64() + 4));
            }
            finally
            {
                Marshal.FreeHGlobal(detail);
            }
        }

        private static HidPart Describe(string path)
        {
            // Asking for no access is enough to read what a device is.
            using (SafeFileHandle handle = Native.CreateFile(path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
            {
                if (handle.IsInvalid) return null;
                Native.HIDD_ATTRIBUTES attributes = new Native.HIDD_ATTRIBUTES();
                attributes.Size = Marshal.SizeOf(typeof(Native.HIDD_ATTRIBUTES));
                if (!Native.HidD_GetAttributes(handle, ref attributes) || attributes.VendorID != Vendor) return null;

                IntPtr parsed;
                if (!Native.HidD_GetPreparsedData(handle, out parsed)) return null;
                try
                {
                    Native.HIDP_CAPS caps;
                    if (Native.HidP_GetCaps(parsed, out caps) != Native.HIDP_STATUS_SUCCESS) return null;
                    return new HidPart
                    {
                        Path = path,
                        Product = attributes.ProductID,
                        Version = attributes.VersionNumber,
                        UsagePage = caps.UsagePage,
                        Usage = caps.Usage,
                        InputLength = caps.InputReportByteLength,
                        OutputLength = caps.OutputReportByteLength,
                        FeatureLength = caps.FeatureReportByteLength
                    };
                }
                finally
                {
                    Native.HidD_FreePreparsedData(parsed);
                }
            }
        }

        public void Send(byte[] frame)
        {
            if (disposed) throw new MouseGoneException("The connection to the mouse is closed.");
            if (!reading) StartRead(); // so that a quick answer is not missed
            byte[] report = frame;
            if (featureLength > frame.Length)
            {
                report = new byte[featureLength];
                Array.Copy(frame, report, frame.Length);
            }
            if (!Native.HidD_SetFeature(request, report, report.Length))
                throw Gone(Marshal.GetLastWin32Error());
        }

        public byte[] Receive(int timeoutMs)
        {
            if (disposed) throw new MouseGoneException("The connection to the mouse is closed.");
            if (!reading) StartRead();
            uint waited = Native.WaitForSingleObject(ready, (uint)Math.Max(0, timeoutMs));
            if (waited == Native.WAIT_TIMEOUT) return null; // the read stays waiting for next time
            if (waited != 0) throw Gone(Marshal.GetLastWin32Error());

            uint count;
            bool ok = Native.GetOverlappedResult(answer, overlapped, out count, false);
            int error = Marshal.GetLastWin32Error();
            reading = false;
            if (!ok) throw Gone(error);

            byte[] report = new byte[count];
            Marshal.Copy(buffer, report, 0, (int)count);
            return report;
        }

        public void DiscardPending()
        {
            while (Receive(0) != null) { }
        }

        private void StartRead()
        {
            Native.ResetEvent(ready);
            Native.OVERLAPPED start = new Native.OVERLAPPED();
            start.hEvent = ready;
            Marshal.StructureToPtr(start, overlapped, false);
            if (!Native.ReadFile(answer, buffer, (uint)inputLength, IntPtr.Zero, overlapped))
            {
                int error = Marshal.GetLastWin32Error();
                if (error != Native.ERROR_IO_PENDING) throw Gone(error);
            }
            reading = true;
        }

        private static MouseGoneException Gone(int error)
        {
            return new MouseGoneException("The connection to the mouse was lost: " + new Win32Exception(error).Message);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (reading)
            {
                // The memory below may only be freed once Windows has let go of it.
                uint count;
                Native.CancelIoEx(answer, overlapped);
                Native.GetOverlappedResult(answer, overlapped, out count, true);
                reading = false;
            }
            answer.Dispose();
            request.Dispose();
            Native.CloseHandle(ready);
            Marshal.FreeHGlobal(overlapped);
            Marshal.FreeHGlobal(buffer);
        }

        /// <summary>
        /// Listing HID devices, opening one, and sending and receiving its reports. Outside this
        /// class the program calls Windows directly in one place, for the row colours in Ui.List.
        /// </summary>
        private static class Native
        {
            public const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
            public const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2, OPEN_EXISTING = 3;
            public const uint FILE_FLAG_OVERLAPPED = 0x40000000;
            public const int DIGCF_PRESENT = 0x02, DIGCF_DEVICEINTERFACE = 0x10;
            public const int HIDP_STATUS_SUCCESS = 0x00110000;
            public const int ERROR_IO_PENDING = 997;
            public const uint WAIT_TIMEOUT = 258;

            [StructLayout(LayoutKind.Sequential)]
            public struct SP_DEVICE_INTERFACE_DATA
            {
                public int cbSize;
                public Guid InterfaceClassGuid;
                public int Flags;
                public IntPtr Reserved;
            }

            [StructLayout(LayoutKind.Sequential)]
            public struct HIDD_ATTRIBUTES
            {
                public int Size;
                public ushort VendorID;
                public ushort ProductID;
                public ushort VersionNumber;
            }

            [StructLayout(LayoutKind.Sequential)]
            public struct HIDP_CAPS
            {
                public ushort Usage;
                public ushort UsagePage;
                public ushort InputReportByteLength;
                public ushort OutputReportByteLength;
                public ushort FeatureReportByteLength;
                [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
                public ushort NumberLinkCollectionNodes;
                public ushort NumberInputButtonCaps;
                public ushort NumberInputValueCaps;
                public ushort NumberInputDataIndices;
                public ushort NumberOutputButtonCaps;
                public ushort NumberOutputValueCaps;
                public ushort NumberOutputDataIndices;
                public ushort NumberFeatureButtonCaps;
                public ushort NumberFeatureValueCaps;
                public ushort NumberFeatureDataIndices;
            }

            [StructLayout(LayoutKind.Sequential)]
            public struct OVERLAPPED
            {
                public IntPtr Internal;
                public IntPtr InternalHigh;
                public uint Offset;
                public uint OffsetHigh;
                public IntPtr hEvent;
            }

            [DllImport("hid.dll")]
            public static extern void HidD_GetHidGuid(out Guid guid);

            [DllImport("hid.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.U1)]
            public static extern bool HidD_GetAttributes(SafeFileHandle device, ref HIDD_ATTRIBUTES attributes);

            [DllImport("hid.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.U1)]
            public static extern bool HidD_GetPreparsedData(SafeFileHandle device, out IntPtr parsed);

            [DllImport("hid.dll")]
            [return: MarshalAs(UnmanagedType.U1)]
            public static extern bool HidD_FreePreparsedData(IntPtr parsed);

            [DllImport("hid.dll")]
            public static extern int HidP_GetCaps(IntPtr parsed, out HIDP_CAPS caps);

            [DllImport("hid.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.U1)]
            public static extern bool HidD_SetFeature(SafeFileHandle device, byte[] report, int length);

            [DllImport("hid.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.U1)]
            public static extern bool HidD_SetNumInputBuffers(SafeFileHandle device, uint count);

            [DllImport("setupapi.dll", EntryPoint = "SetupDiGetClassDevsW", CharSet = CharSet.Unicode, SetLastError = true)]
            public static extern IntPtr SetupDiGetClassDevs(ref Guid guid, string enumerator, IntPtr parent, int flags);

            [DllImport("setupapi.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr device, ref Guid guid, int index,
                ref SP_DEVICE_INTERFACE_DATA item);

            [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInterfaceDetailW", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA item,
                IntPtr detail, int size, out int needed, IntPtr device);

            [DllImport("setupapi.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

            [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
            public static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
                uint creation, uint flags, IntPtr template);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool ReadFile(SafeFileHandle file, IntPtr buffer, uint length, IntPtr read, IntPtr overlapped);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool GetOverlappedResult(SafeFileHandle file, IntPtr overlapped, out uint count,
                [MarshalAs(UnmanagedType.Bool)] bool wait);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool CancelIoEx(SafeFileHandle file, IntPtr overlapped);

            [DllImport("kernel32.dll", EntryPoint = "CreateEventW", CharSet = CharSet.Unicode, SetLastError = true)]
            public static extern IntPtr CreateEvent(IntPtr security, [MarshalAs(UnmanagedType.Bool)] bool manualReset,
                [MarshalAs(UnmanagedType.Bool)] bool initialState, string name);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool ResetEvent(IntPtr handle);

            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern uint WaitForSingleObject(IntPtr handle, uint timeoutMs);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool CloseHandle(IntPtr handle);
        }
    }
}
