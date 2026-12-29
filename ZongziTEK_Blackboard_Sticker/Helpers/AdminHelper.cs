using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class AdminHelper
    {
        public static bool IsAdministrator()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool IsUacEnabled()
        {
            try
            {
                object value = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA", 1);
                if (value == null) return true;
                return Convert.ToInt32(value) != 0;
            }
            catch
            {
                return true;
            }
        }

        public static bool IsSpecialMode(string[] args)
        {
            if (args == null) return false;
            return args.Any(a =>
                string.Equals(a, "--lockscreen", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--uia-probe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--uia-selftest", StringComparison.OrdinalIgnoreCase));
        }

        public static bool StartElevated(string[] args)
        {
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                ProcessStartInfo info = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = BuildArguments(args),
                    Verb = "runas",
                    UseShellExecute = true
                };
                Process.Start(info);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool StartElevatedForRestart()
        {
            return StartElevated(new[] { "-m" });
        }

        public static bool OpenUacSettings()
        {
            try
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "UserAccountControlSettings.exe");
                if (File.Exists(path))
                {
                    Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
                }
                else
                {
                    Process.Start(new ProcessStartInfo { FileName = "UserAccountControlSettings.exe", UseShellExecute = true });
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool HasAutoStartTask(string taskName)
        {
            return RunSchtasks("/Query /TN \"" + taskName + "\"") == 0;
        }

        public static bool IsAutoStartEnabled(string exeName)
        {
            if (HasAutoStartTask(exeName)) return true;
            try
            {
                string shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), exeName + ".lnk");
                return File.Exists(shortcut);
            }
            catch
            {
                return false;
            }
        }

        public static bool EnableAutoStartTask(string taskName)
        {
            string xmlPath = Path.Combine(Path.GetTempPath(), "zongzitek_autostart_" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                string userName = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name) ?? "";
                string escapedExe = SecurityElement.Escape(exePath) ?? exePath;
                string xml =
                    "<?xml version=\"1.0\" encoding=\"UTF-16\"?>" +
                    "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
                    "<RegistrationInfo><Description>ZongziTEK Blackboard Sticker AutoStart</Description></RegistrationInfo>" +
                    "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + userName + "</UserId></LogonTrigger></Triggers>" +
                    "<Principals><Principal id=\"Author\"><UserId>" + userName + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>" +
                    "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>" +
                    "<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>" +
                    "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                    "<AllowHardTerminate>true</AllowHardTerminate>" +
                    "<StartWhenAvailable>true</StartWhenAvailable>" +
                    "<RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>" +
                    "<AllowStartOnDemand>true</AllowStartOnDemand>" +
                    "<Enabled>true</Enabled><Hidden>false</Hidden><RunOnlyIfIdle>false</RunOnlyIfIdle>" +
                    "<WakeToRun>false</WakeToRun><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>7</Priority></Settings>" +
                    "<Actions Context=\"Author\"><Exec><Command>" + escapedExe + "</Command><Arguments>-m -autostart</Arguments></Exec></Actions>" +
                    "</Task>";
                File.WriteAllText(xmlPath, xml, Encoding.Unicode);
                return RunSchtasks("/Create /TN \"" + taskName + "\" /XML \"" + xmlPath + "\" /F") == 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                try { if (File.Exists(xmlPath)) File.Delete(xmlPath); } catch { }
            }
        }

        public static bool DisableAutoStartTask(string taskName)
        {
            int code = RunSchtasks("/Delete /TN \"" + taskName + "\" /F");
            return code == 0 || !HasAutoStartTask(taskName);
        }

        private static int RunSchtasks(string arguments)
        {
            try
            {
                ProcessStartInfo info = new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process process = Process.Start(info))
                {
                    if (process == null) return -1;
                    process.StandardOutput.ReadToEnd();
                    process.StandardError.ReadToEnd();
                    if (!process.WaitForExit(20000))
                    {
                        try { process.Kill(); } catch { }
                        return -1;
                    }
                    return process.ExitCode;
                }
            }
            catch
            {
                return -1;
            }
        }

        private static string BuildArguments(string[] args)
        {
            if (args == null || args.Length == 0) return "";
            return string.Join(" ", args.Select(a => "\"" + (a ?? "").Replace("\"", "\\\"") + "\""));
        }
    }
}