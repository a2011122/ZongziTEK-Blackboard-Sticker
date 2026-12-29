using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class UIAccessHelper
    {
        public class UIAccessSelfTestResult
        {
            public bool Success { get; set; }
            public string Detail { get; set; } = "";
        }

        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        private const uint TOKEN_QUERY = 0x0008;
        private const uint TOKEN_DUPLICATE = 0x0002;
        private const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
        private const uint MAXIMUM_ALLOWED = 0x02000000;
        private const int TokenUIAccess = 26;
        private const uint SE_PRIVILEGE_ENABLED = 0x00000002;
        private const int SecurityImpersonation = 2;
        private const int TokenPrimary = 1;
        private const uint LOGON_WITH_PROFILE = 0x00000001;
        private static readonly object tokenCacheLock = new object();
        private static IntPtr cachedUIAccessToken = IntPtr.Zero;
        private static string cachedUIAccessSource = "";

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr hProcess, uint desiredAccess, out IntPtr tokenHandle);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(IntPtr tokenHandle, int tokenInformationClass, IntPtr tokenInformation, int tokenInformationLength, out int returnLength);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool DuplicateTokenEx(IntPtr existingToken, uint desiredAccess, IntPtr tokenAttributes, int impersonationLevel, int tokenType, out IntPtr newToken);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CreateProcessAsUserW(IntPtr token, string applicationName, StringBuilder commandLine, IntPtr processAttributes, IntPtr threadAttributes, bool inheritHandles, uint creationFlags, IntPtr environment, string currentDirectory, ref STARTUPINFO startupInfo, out PROCESS_INFORMATION processInformation);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CreateProcessWithTokenW(IntPtr token, uint logonFlags, string applicationName, StringBuilder commandLine, uint creationFlags, IntPtr environment, string currentDirectory, ref STARTUPINFO startupInfo, out PROCESS_INFORMATION processInformation);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool LookupPrivilegeValue(string systemName, string name, out LUID luid);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool AdjustTokenPrivileges(IntPtr tokenHandle, bool disableAllPrivileges, ref TOKEN_PRIVILEGES newState, int bufferLength, IntPtr previousState, IntPtr returnLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc enumProc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [StructLayout(LayoutKind.Sequential)]
        private struct LUID
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TOKEN_PRIVILEGES
        {
            public int PrivilegeCount;
            public LUID Luid;
            public uint Attributes;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct STARTUPINFO
        {
            public int cb;
            public IntPtr lpReserved;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string lpDesktop;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string lpTitle;
            public int dwX;
            public int dwY;
            public int dwXSize;
            public int dwYSize;
            public int dwXCountChars;
            public int dwYCountChars;
            public int dwFillAttribute;
            public int dwFlags;
            public short wShowWindow;
            public short cbReserved2;
            public IntPtr lpReserved2;
            public IntPtr hStdInput;
            public IntPtr hStdOutput;
            public IntPtr hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_INFORMATION
        {
            public IntPtr hProcess;
            public IntPtr hThread;
            public int dwProcessId;
            public int dwThreadId;
        }

        public static string LastDiagnostic { get; private set; } = "";

        public static bool IsCurrentProcessUIAccess()
        {
            IntPtr token = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, out token)) return false;
                return GetUIAccessFlag(token) != 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (token != IntPtr.Zero) CloseHandle(token);
            }
        }

        private static int GetUIAccessFlag(IntPtr token)
        {
            IntPtr buffer = Marshal.AllocHGlobal(4);
            try
            {
                Marshal.WriteInt32(buffer, 0);
                int length;
                if (!GetTokenInformation(token, TokenUIAccess, buffer, 4, out length)) return 0;
                return Marshal.ReadInt32(buffer);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static void EnableProcessPrivilege(string privilegeName)
        {
            IntPtr token = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY | TOKEN_ADJUST_PRIVILEGES, out token)) return;
                LUID luid;
                if (!LookupPrivilegeValue(null, privilegeName, out luid)) return;
                TOKEN_PRIVILEGES privileges = new TOKEN_PRIVILEGES
                {
                    PrivilegeCount = 1,
                    Luid = luid,
                    Attributes = SE_PRIVILEGE_ENABLED
                };
                AdjustTokenPrivileges(token, false, ref privileges, Marshal.SizeOf(typeof(TOKEN_PRIVILEGES)), IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
            finally
            {
                if (token != IntPtr.Zero) CloseHandle(token);
            }
        }

        private static IntPtr TryGetUIAccessTokenFromProcess(int processId, out string source)
        {
            source = "";
            IntPtr processHandle = IntPtr.Zero;
            IntPtr processToken = IntPtr.Zero;
            IntPtr duplicatedToken = IntPtr.Zero;
            try
            {
                processHandle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
                if (processHandle == IntPtr.Zero) return IntPtr.Zero;
                if (!OpenProcessToken(processHandle, TOKEN_QUERY | TOKEN_DUPLICATE, out processToken)) return IntPtr.Zero;
                if (GetUIAccessFlag(processToken) == 0) return IntPtr.Zero;
                if (!DuplicateTokenEx(processToken, MAXIMUM_ALLOWED, IntPtr.Zero, SecurityImpersonation, TokenPrimary, out duplicatedToken)) return IntPtr.Zero;
                if (GetUIAccessFlag(duplicatedToken) == 0)
                {
                    CloseHandle(duplicatedToken);
                    return IntPtr.Zero;
                }
                try
                {
                    using (Process process = Process.GetProcessById(processId))
                    {
                        source = process.ProcessName + "(" + processId + ")";
                    }
                }
                catch
                {
                    source = "pid=" + processId;
                }
                IntPtr result = duplicatedToken;
                duplicatedToken = IntPtr.Zero;
                return result;
            }
            catch
            {
                return IntPtr.Zero;
            }
            finally
            {
                if (duplicatedToken != IntPtr.Zero) CloseHandle(duplicatedToken);
                if (processToken != IntPtr.Zero) CloseHandle(processToken);
                if (processHandle != IntPtr.Zero) CloseHandle(processHandle);
            }
        }

        private static IntPtr FindUIAccessToken(out string source)
        {
            source = "";
            string[] preferredNames = { "ctfmon", "ChsIME", "ChtIME", "osk", "TabTip", "msra", "narrator", "magnify" };
            HashSet<int> tried = new HashSet<int>();
            int currentSession = Process.GetCurrentProcess().SessionId;
            int currentPid = Process.GetCurrentProcess().Id;

            foreach (string name in preferredNames)
            {
                Process[] processes;
                try { processes = Process.GetProcessesByName(name); }
                catch { continue; }
                foreach (Process process in processes)
                {
                    try
                    {
                        if (process.Id == currentPid) continue;
                        if (process.SessionId != currentSession) continue;
                        if (!tried.Add(process.Id)) continue;
                        string tokenSource;
                        IntPtr token = TryGetUIAccessTokenFromProcess(process.Id, out tokenSource);
                        if (token != IntPtr.Zero)
                        {
                            source = tokenSource;
                            return token;
                        }
                    }
                    catch { }
                }
            }

            Process[] allProcesses;
            try { allProcesses = Process.GetProcesses(); }
            catch { return IntPtr.Zero; }
            foreach (Process process in allProcesses)
            {
                try
                {
                    if (process.Id == currentPid) continue;
                    if (process.SessionId != currentSession) continue;
                    if (!tried.Add(process.Id)) continue;
                    string tokenSource;
                    IntPtr token = TryGetUIAccessTokenFromProcess(process.Id, out tokenSource);
                    if (token != IntPtr.Zero)
                    {
                        source = tokenSource;
                        return token;
                    }
                }
                catch { }
            }
            return IntPtr.Zero;
        }

        public static bool HasSystemUIAccessTokenSource(out string detail)
        {
            string[] preferredNames = { "ctfmon", "ChsIME", "ChtIME", "osk", "TabTip", "msra", "narrator", "magnify" };
            int currentSession = Process.GetCurrentProcess().SessionId;
            int currentPid = Process.GetCurrentProcess().Id;
            foreach (string name in preferredNames)
            {
                Process[] processes;
                try { processes = Process.GetProcessesByName(name); }
                catch { continue; }
                foreach (Process process in processes)
                {
                    try
                    {
                        if (process.Id == currentPid) continue;
                        if (process.SessionId != currentSession) continue;
                        string tokenSource;
                        IntPtr token = TryGetUIAccessTokenFromProcess(process.Id, out tokenSource);
                        if (token != IntPtr.Zero)
                        {
                            CloseHandle(token);
                            detail = "已找到系统 UIAccess 进程：" + tokenSource;
                            return true;
                        }
                    }
                    catch { }
                }
            }
            string oskPath = Path.Combine(Environment.SystemDirectory, "osk.exe");
            if (File.Exists(oskPath))
            {
                detail = "当前没有常驻 UIAccess 进程，但系统屏幕键盘 osk.exe 可用，启动锁屏时会自动借用其令牌";
                return true;
            }
            detail = "未找到可用的 UIAccess 令牌来源，且系统屏幕键盘 osk.exe 不存在";
            return false;
        }

        private static IntPtr StartOskForTokenIfNeeded(out string source, List<int> temporaryPids)
        {
            source = "";
            HashSet<int> before = new HashSet<int>();
            try
            {
                foreach (Process process in Process.GetProcessesByName("osk")) before.Add(process.Id);
            }
            catch { }

            string oskPath = Path.Combine(Environment.SystemDirectory, "osk.exe");
            if (!File.Exists(oskPath)) return IntPtr.Zero;

            try
            {
                Process.Start(new ProcessStartInfo { FileName = oskPath, UseShellExecute = true });
            }
            catch
            {
                return IntPtr.Zero;
            }

            for (int attempt = 0; attempt < 25; attempt++)
            {
                System.Threading.Thread.Sleep(150);
                try
                {
                    foreach (Process process in Process.GetProcessesByName("osk"))
                    {
                        if (before.Contains(process.Id)) continue;
                        HideProcessWindows(process.Id);
                        if (!temporaryPids.Contains(process.Id)) temporaryPids.Add(process.Id);
                        string tokenSource;
                        IntPtr token = TryGetUIAccessTokenFromProcess(process.Id, out tokenSource);
                        if (token != IntPtr.Zero)
                        {
                            source = "屏幕键盘 " + tokenSource;
                            return token;
                        }
                    }
                }
                catch { }
            }
            return IntPtr.Zero;
        }

        private static void KillTemporaryProcesses(List<int> pids)
        {
            foreach (int pid in pids)
            {
                try
                {
                    using (Process process = Process.GetProcessById(pid))
                    {
                        if (!process.HasExited) process.Kill();
                    }
                }
                catch { }
            }
        }

        private static void HideProcessWindows(int processId)
        {
            try
            {
                EnumWindows((hWnd, lParam) =>
                {
                    uint pid;
                    GetWindowThreadProcessId(hWnd, out pid);
                    if (pid == processId && IsWindowVisible(hWnd)) ShowWindow(hWnd, 0);
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
        }

        private static IntPtr AcquireUIAccessToken(out string source)
        {
            lock (tokenCacheLock)
            {
                if (cachedUIAccessToken != IntPtr.Zero)
                {
                    if (GetUIAccessFlag(cachedUIAccessToken) != 0)
                    {
                        source = cachedUIAccessSource;
                        return cachedUIAccessToken;
                    }
                    CloseHandle(cachedUIAccessToken);
                    cachedUIAccessToken = IntPtr.Zero;
                    cachedUIAccessSource = "";
                }

                List<int> temporaryPids = new List<int>();
                IntPtr token = FindUIAccessToken(out source);
                if (token == IntPtr.Zero)
                {
                    token = StartOskForTokenIfNeeded(out source, temporaryPids);
                }
                KillTemporaryProcesses(temporaryPids);
                if (token != IntPtr.Zero)
                {
                    cachedUIAccessToken = token;
                    cachedUIAccessSource = source;
                }
                return token;
            }
        }

        public static void Prewarm()
        {
            try
            {
                EnableProcessPrivilege("SeAssignPrimaryTokenPrivilege");
                EnableProcessPrivilege("SeIncreaseQuotaPrivilege");
                EnableProcessPrivilege("SeImpersonatePrivilege");
                string source;
                AcquireUIAccessToken(out source);
            }
            catch { }
        }

        public static bool LaunchWithUIAccess(string arguments, out int processId)
        {
            processId = 0;
            LastDiagnostic = "";
            EnableProcessPrivilege("SeAssignPrimaryTokenPrivilege");
            EnableProcessPrivilege("SeIncreaseQuotaPrivilege");
            EnableProcessPrivilege("SeImpersonatePrivilege");

            IntPtr token = IntPtr.Zero;
            string source = "";
            try
            {
                token = AcquireUIAccessToken(out source);
                if (token == IntPtr.Zero)
                {
                    LastDiagnostic = "找不到可复制的系统 UIAccess 令牌（已尝试 ctfmon、输入法、屏幕键盘等）";
                    return false;
                }

                string exePath = typeof(UIAccessHelper).Assembly.Location;
                string workingDirectory = Path.GetDirectoryName(exePath);
                string commandLine = "\"" + exePath + "\"";
                if (!string.IsNullOrWhiteSpace(arguments)) commandLine += " " + arguments;

                STARTUPINFO startupInfo = new STARTUPINFO();
                startupInfo.cb = Marshal.SizeOf(typeof(STARTUPINFO));
                startupInfo.lpDesktop = "winsta0\\default";
                PROCESS_INFORMATION processInformation = new PROCESS_INFORMATION();

                bool created = CreateProcessAsUserW(
                    token,
                    exePath,
                    new StringBuilder(commandLine),
                    IntPtr.Zero,
                    IntPtr.Zero,
                    false,
                    0,
                    IntPtr.Zero,
                    workingDirectory,
                    ref startupInfo,
                    out processInformation);
                int firstError = created ? 0 : Marshal.GetLastWin32Error();

                if (!created)
                {
                    created = CreateProcessWithTokenW(
                        token,
                        LOGON_WITH_PROFILE,
                        exePath,
                        new StringBuilder(commandLine),
                        0,
                        IntPtr.Zero,
                        workingDirectory,
                        ref startupInfo,
                        out processInformation);
                    if (!created && firstError == 0) firstError = Marshal.GetLastWin32Error();
                }

                if (!created)
                {
                    int secondError = Marshal.GetLastWin32Error();
                    LastDiagnostic = "UIAccess 令牌来源=" + source + "，但创建进程失败（CreateProcessAsUser=" + firstError + "，CreateProcessWithToken=" + secondError + "）";
                    return false;
                }

                processId = processInformation.dwProcessId;
                if (processInformation.hThread != IntPtr.Zero) CloseHandle(processInformation.hThread);
                if (processInformation.hProcess != IntPtr.Zero) CloseHandle(processInformation.hProcess);
                LastDiagnostic = "UIAccess 令牌来源=" + source + "，已启动独立进程 PID=" + processId;
                return true;
            }
            catch (Exception ex)
            {
                LastDiagnostic = "启动 UIAccess 进程异常：" + ex.Message;
                return false;
            }
            finally
            {
            }
        }

        public static UIAccessSelfTestResult RunSelfTest()
        {
            string probeFile = Path.Combine(Path.GetTempPath(), "zbs_uia_probe_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                if (File.Exists(probeFile)) File.Delete(probeFile);
                int processId;
                if (!LaunchWithUIAccess("--uia-probe \"" + probeFile + "\"", out processId))
                {
                    return new UIAccessSelfTestResult { Success = false, Detail = LastDiagnostic };
                }
                string content = "";
                DateTime deadline = DateTime.UtcNow.AddSeconds(8);
                while (DateTime.UtcNow < deadline)
                {
                    try
                    {
                        if (File.Exists(probeFile))
                        {
                            content = File.ReadAllText(probeFile);
                            if (!string.IsNullOrWhiteSpace(content)) break;
                        }
                    }
                    catch { }
                    System.Threading.Thread.Sleep(100);
                }
                if (content.IndexOf("uiaccess=1", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return new UIAccessSelfTestResult { Success = true, Detail = "已实际启动 UIAccess 子进程并验证通过；" + LastDiagnostic };
                }
                if (content.IndexOf("uiaccess=0", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return new UIAccessSelfTestResult { Success = false, Detail = "测试子进程已启动，但没有获得 UIAccess；" + LastDiagnostic };
                }
                return new UIAccessSelfTestResult { Success = false, Detail = "测试子进程未返回结果；" + LastDiagnostic };
            }
            catch (Exception ex)
            {
                return new UIAccessSelfTestResult { Success = false, Detail = "UIAccess 自检异常：" + ex.Message };
            }
            finally
            {
                try { if (File.Exists(probeFile)) File.Delete(probeFile); } catch { }
            }
        }
    }
}