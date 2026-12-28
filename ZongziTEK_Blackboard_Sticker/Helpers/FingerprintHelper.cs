using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class FingerprintHelper
    {
        private const int WinBioTypeFingerprint = 0x00000008;
        private const int WinBioPoolSystem = 1;
        private const int WinBioFlagDefault = 0;

        [DllImport("winbio.dll")]
        private static extern int WinBioOpenSession(int factor, int poolType, int sessionFlags, IntPtr unitArray, UIntPtr unitCount, IntPtr databaseId, out uint sessionHandle);

        [DllImport("winbio.dll")]
        private static extern int WinBioIdentify(uint sessionHandle, out uint unitId, IntPtr identity, out uint subFactor, out uint rejectDetail);

        [DllImport("winbio.dll")]
        private static extern int WinBioCancel(uint sessionHandle);

        [DllImport("winbio.dll")]
        private static extern int WinBioCloseSession(uint sessionHandle);

        public static bool IsAvailable()
        {
            uint sessionHandle;
            try
            {
                int hr = WinBioOpenSession(WinBioTypeFingerprint, WinBioPoolSystem, WinBioFlagDefault, IntPtr.Zero, UIntPtr.Zero, IntPtr.Zero, out sessionHandle);
                if (hr < 0) return false;
                WinBioCloseSession(sessionHandle);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static Task<string> IdentifyAsync(CancellationToken cancellationToken)
        {
            return Task.Run(() =>
            {
                uint sessionHandle = 0;
                bool opened = false;
                try
                {
                    int hr = WinBioOpenSession(WinBioTypeFingerprint, WinBioPoolSystem, WinBioFlagDefault, IntPtr.Zero, UIntPtr.Zero, IntPtr.Zero, out sessionHandle);
                    if (hr < 0) return null;
                    opened = true;
                    using (cancellationToken.Register(() =>
                    {
                        try { WinBioCancel(sessionHandle); }
                        catch { }
                    }))
                    {
                        IntPtr identity = Marshal.AllocHGlobal(128);
                        try
                        {
                            while (!cancellationToken.IsCancellationRequested)
                            {
                                uint unitId;
                                uint subFactor;
                                uint rejectDetail;
                                int result = WinBioIdentify(sessionHandle, out unitId, identity, out subFactor, out rejectDetail);
                                if (result == 0)
                                {
                                    byte[] raw = new byte[64];
                                    Marshal.Copy(identity, raw, 0, raw.Length);
                                    using (SHA256 sha = SHA256.Create())
                                    {
                                        byte[] hash = sha.ComputeHash(raw);
                                        return "fp-" + BitConverter.ToString(hash, 0, 3).Replace("-", "");
                                    }
                                }
                                Thread.Sleep(150);
                            }
                        }
                        finally
                        {
                            Marshal.FreeHGlobal(identity);
                        }
                    }
                }
                catch
                {
                    return null;
                }
                finally
                {
                    if (opened)
                    {
                        try { WinBioCloseSession(sessionHandle); }
                        catch { }
                    }
                }
                return null;
            }, cancellationToken);
        }
    }
}