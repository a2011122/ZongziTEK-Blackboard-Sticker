using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Threading;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class AppWatchdog
    {
        private static Timer monitorTimer;
        private static DispatcherTimer heartbeatTimer;
        private static long lastHeartbeatTicks = DateTime.UtcNow.Ticks;
        private static int memoryHighChecks;
        private static int restarting;
        private static readonly TimeSpan UiFreezeLimit = TimeSpan.FromSeconds(45);
        private const long MemoryLimitBytes = 1500L * 1024 * 1024;

        public static void Start()
        {
            if (monitorTimer != null) return;
            Interlocked.Exchange(ref lastHeartbeatTicks, DateTime.UtcNow.Ticks);
            heartbeatTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(2)
            };
            heartbeatTimer.Tick += (s, e) => Interlocked.Exchange(ref lastHeartbeatTicks, DateTime.UtcNow.Ticks);
            heartbeatTimer.Start();
            monitorTimer = new Timer(Check, null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
        }

        public static void Stop()
        {
            try { monitorTimer?.Dispose(); } catch { }
            monitorTimer = null;
            try { heartbeatTimer?.Stop(); } catch { }
            heartbeatTimer = null;
        }

        public static void ReportFatal(string reason)
        {
            ThreadPool.QueueUserWorkItem(_ => TriggerRestart(reason));
        }

        private static void Check(object state)
        {
            if (Volatile.Read(ref restarting) == 1) return;

            long lastTicks = Interlocked.Read(ref lastHeartbeatTicks);
            TimeSpan elapsed = TimeSpan.FromTicks(DateTime.UtcNow.Ticks - lastTicks);
            if (elapsed >= UiFreezeLimit)
            {
                TriggerRestart("界面线程无响应 " + (int)elapsed.TotalSeconds + " 秒");
                return;
            }

            long workingSet = 0;
            try
            {
                using (Process process = Process.GetCurrentProcess())
                {
                    workingSet = process.WorkingSet64;
                }
            }
            catch { }

            if (workingSet >= MemoryLimitBytes)
            {
                memoryHighChecks++;
                if (memoryHighChecks >= 3)
                {
                    TriggerRestart("内存占用持续过高 " + (workingSet / 1024 / 1024) + " MB");
                }
            }
            else
            {
                memoryHighChecks = 0;
            }
        }

        private static void TriggerRestart(string reason)
        {
            if (Interlocked.Exchange(ref restarting, 1) == 1) return;
            WriteLog(reason);
            Stop();

            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                string workingDirectory = Path.GetDirectoryName(exePath);
                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/c ping -n 3 127.0.0.1 >nul & start \"\" \"" + exePath + "\" -m",
                    WorkingDirectory = workingDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                Process.Start(startInfo);
            }
            catch { }

            try
            {
                Process.GetCurrentProcess().Kill();
            }
            catch
            {
                Environment.Exit(1);
            }
        }

        private static void WriteLog(string reason)
        {
            try
            {
                string directory = MainWindow.GetDataPath();
                Directory.CreateDirectory(directory);
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " 自动重启：" + reason + Environment.NewLine;
                File.AppendAllText(Path.Combine(directory, "watchdog.log"), line);
            }
            catch { }
        }
    }
}