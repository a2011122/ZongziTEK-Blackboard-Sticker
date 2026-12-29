using System;
using System.Runtime.InteropServices;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class PhysicalKeyboardHelper
    {
        private const uint RIDI_DEVICENAME = 0x20000007;
        private const uint RIM_TYPEKEYBOARD = 1;
        private const uint RIDI_DEVICEINFO = 0x2000000b;

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTDEVICELIST
        {
            public IntPtr hDevice;
            public uint dwType;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RID_DEVICE_INFO
        {
            public uint cbSize;
            public uint dwType;
            public uint mouse0;
            public uint mouse1;
            public uint mouse2;
            public uint mouse3;
            public uint mouse4;
            public uint mouse5;
            public uint mouse6;
            public uint mouse7;
            public uint mouse8;
            public uint mouse9;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetRawInputDeviceList(IntPtr pRawInputDeviceList, ref uint uiNumDevices, uint cbSize);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetRawInputDeviceInfo(IntPtr hDevice, uint uiCommand, IntPtr pData, ref uint pcbSize);

        public static bool HasPhysicalKeyboard()
        {
            try
            {
                uint count = 0;
                uint itemSize = (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICELIST));
                uint result = GetRawInputDeviceList(IntPtr.Zero, ref count, itemSize);
                if (result != 0 || count == 0)
                {
                    count = 0;
                    result = GetRawInputDeviceList(IntPtr.Zero, ref count, itemSize);
                    if (result != 0 || count == 0) return false;
                }
                IntPtr deviceBuffer = Marshal.AllocHGlobal((int)(itemSize * count));
                uint listed;
                try
                {
                    listed = GetRawInputDeviceList(deviceBuffer, ref count, itemSize);
                    if (listed == uint.MaxValue) return false;
                    int keyboards = 0;
                    for (int i = 0; i < (int)count; i++)
                    {
                        RAWINPUTDEVICELIST device = (RAWINPUTDEVICELIST)Marshal.PtrToStructure(
                            new IntPtr(deviceBuffer.ToInt64() + i * (long)itemSize), typeof(RAWINPUTDEVICELIST));
                        if (device.dwType != RIM_TYPEKEYBOARD) continue;
                        string name = GetDeviceName(device.hDevice);
                        string upper = (name ?? "").ToUpperInvariant();
                        if (upper.Contains("ROOT#") || upper.Contains("VIRTUAL") || upper.Contains("RDP") || upper.Contains("TERMINAL")) continue;
                        keyboards++;
                    }
                    return keyboards > 0;
                }
                finally
                {
                    Marshal.FreeHGlobal(deviceBuffer);
                }
            }
            catch
            {
                return false;
            }
        }

        private static string GetDeviceName(IntPtr device)
        {
            try
            {
                uint size = 0;
                GetRawInputDeviceInfo(device, RIDI_DEVICENAME, IntPtr.Zero, ref size);
                if (size == 0 || size > 4096) return "";
                IntPtr buffer = Marshal.AllocHGlobal((int)size * 2);
                try
                {
                    uint copied = GetRawInputDeviceInfo(device, RIDI_DEVICENAME, buffer, ref size);
                    if (copied == uint.MaxValue) return "";
                    return Marshal.PtrToStringUni(buffer) ?? "";
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            catch
            {
                return "";
            }
        }

        public static bool IsKeyboardDevicePresent(IntPtr device)
        {
            try
            {
                RID_DEVICE_INFO info = new RID_DEVICE_INFO();
                info.cbSize = (uint)Marshal.SizeOf(typeof(RID_DEVICE_INFO));
                uint size = info.cbSize;
                IntPtr buffer = Marshal.AllocHGlobal((int)size);
                try
                {
                    Marshal.StructureToPtr(info, buffer, false);
                    uint copied = GetRawInputDeviceInfo(device, RIDI_DEVICEINFO, buffer, ref size);
                    if (copied == uint.MaxValue) return false;
                    info = (RID_DEVICE_INFO)Marshal.PtrToStructure(buffer, typeof(RID_DEVICE_INFO));
                    return info.dwType == RIM_TYPEKEYBOARD;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            catch
            {
                return false;
            }
        }
    }
}