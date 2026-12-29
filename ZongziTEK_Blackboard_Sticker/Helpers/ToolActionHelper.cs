using Newtonsoft.Json;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using iNKORE.UI.WPF.Modern.Common.IconKeys;
using ZongziTEK_Blackboard_Sticker.Models;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class ToolActionHelper
    {
        public const string FileName = "Teaching.json";

        public static Func<Rect> TargetWorkAreaProvider;
        public static Func<int> ClassEndRemainingSecondsProvider;

        public static TeachingStore Load()
        {
            string path = MainWindow.GetDataPath() + FileName;
            if (File.Exists(path))
            {
                try
                {
                    var store = JsonConvert.DeserializeObject<TeachingStore>(File.ReadAllText(path)) ?? new TeachingStore();
                    store.Normalize();
                    NormalizeToolNames(store);
                    return store;
                }
                catch { }
            }
            return new TeachingStore();
        }

        public static bool NormalizeToolNames(TeachingStore store)
        {
            if (store == null) return false;
            store.Normalize();
            bool changed = false;
            foreach (TeacherProfile teacher in store.Teachers)
            {
                foreach (ToolAction tool in teacher.Tools)
                {
                    changed |= NormalizeToolName(tool);
                }
            }
            foreach (ToolAction tool in store.LauncherExtras)
            {
                changed |= NormalizeToolName(tool);
            }
            foreach (ToolAction tool in store.AfterSchoolTools)
            {
                changed |= NormalizeToolName(tool);
            }
            foreach (ToolAction tool in store.FallbackTools)
            {
                changed |= NormalizeToolName(tool);
            }
            return changed;
        }

        private static bool NormalizeToolName(ToolAction tool)
        {
            if (tool == null) return false;
            string name = (tool.Name ?? "").Trim();
            if (name != "工具名称" && name != "") return false;
            string replacement = GetTypeDisplayName(tool.Type);
            if (tool.Name == replacement) return false;
            tool.Name = replacement;
            return true;
        }

        public static void Save(TeachingStore store)
        {
            if (store == null) return;
            store.Normalize();
            try
            {
                File.WriteAllText(MainWindow.GetDataPath() + FileName, JsonConvert.SerializeObject(store, Formatting.Indented));
            }
            catch { }
        }

        public static string GetTypeDisplayName(string type)
        {
            switch (type)
            {
                case "app": return "软件";
                case "url": return "链接";
                case "folder": return "文件夹";
                case "device": return "设备操作";
                case "timer": return "计时器";
                case "timerclassend": return "计时器到下课";
                case "usbcheckin": return "可移动磁盘打开";
                case "fullscreenclock": return "全屏时钟";
                case "lockscreen": return "锁屏";
            }
            return "未知";
        }

        public static string GetDeviceDisplayName(string target)
        {
            switch (target)
            {
                case "shutdown": return "关机";
                case "restart": return "重启";
                case "logoff": return "注销";
                case "lock": return "锁屏";
                case "sleep": return "休眠";
            }
            return string.IsNullOrWhiteSpace(target) ? "未选择" : target;
        }

        public static FontIconData GetIcon(ToolAction tool)
        {
            switch (tool?.Type)
            {
                case "app": return FluentSystemIcons.AppGeneric_20_Regular;
                case "url": return FluentSystemIcons.AppGeneric_20_Regular;
                case "folder": return FluentSystemIcons.Folder_20_Regular;
                case "device": return FluentSystemIcons.Power_20_Regular;
                case "timer": return FluentSystemIcons.Timer_20_Regular;
                case "timerclassend": return FluentSystemIcons.Timer_20_Regular;
                case "usbcheckin": return FluentSystemIcons.FolderOpen_20_Regular;
                case "fullscreenclock": return FluentSystemIcons.BookClock_20_Regular;
                case "lockscreen": return FluentSystemIcons.LockClosed_20_Regular;
            }
            return FluentSystemIcons.AppGeneric_20_Regular;
        }

        public static string GetSummary(ToolAction tool)
        {
            if (tool == null) return "";
            string name = string.IsNullOrWhiteSpace(tool.Name) ? GetTypeDisplayName(tool.Type) : tool.Name;
            switch (tool.Type)
            {
                case "app":
                    return name + " · " + (string.IsNullOrWhiteSpace(tool.Arguments) ? tool.Target : tool.Target + " " + tool.Arguments);
                case "url":
                    return name + " · " + tool.Target;
                case "folder":
                    return name + " · " + tool.Target;
                case "device":
                    return name + " · " + GetDeviceDisplayName(tool.Target);
                case "timer":
                    return name + " · " + Math.Max(1, tool.DurationSeconds / 60) + " 分钟";
                case "timerclassend":
                    return name + " · 到下课";
                case "usbcheckin":
                    return name + " · 自动识别盘符";
                case "fullscreenclock":
                    return name + " · 全屏时钟";
                case "lockscreen":
                    return name + " · 全屏锁屏";
            }
            return name;
        }

        private static string ExpandTarget(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return "";
            return Environment.ExpandEnvironmentVariables(target.Trim().Trim('"'));
        }

        public static void Execute(ToolAction tool)
        {
            if (tool == null) return;
            string debounceKey = "tool|" + (tool.Type ?? "") + "|" + (tool.Target ?? "") + "|" + (tool.Name ?? "") + "|" + (tool.Arguments ?? "");
            if (!ClickDebouncer.TryEnter(debounceKey, 900)) return;
            try
            {
                switch (tool.Type)
                {
                    case "app":
                        {
                            string target = ExpandTarget(tool.Target);
                            if (string.IsNullOrWhiteSpace(target)) return;
                            var info = new ProcessStartInfo
                            {
                                FileName = target,
                                Arguments = tool.Arguments ?? "",
                                UseShellExecute = true
                            };
                            Process.Start(info);
                        }
                        break;
                    case "url":
                        {
                            string target = ExpandTarget(tool.Target);
                            if (string.IsNullOrWhiteSpace(target)) return;
                            Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
                        }
                        break;
                    case "folder":
                        {
                            string target = ExpandTarget(tool.Target);
                            if (string.IsNullOrWhiteSpace(target)) return;
                            if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                                target.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                                target.StartsWith("::{", StringComparison.OrdinalIgnoreCase) ||
                                target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
                            {
                                Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
                            }
                            else
                            {
                                Process.Start("explorer.exe", "\"" + target + "\"");
                            }
                        }
                        break;
                    case "device":
                        ExecuteDevice(tool.Target);
                        break;
                    case "timer":
                        new CountdownTimerWindow(string.IsNullOrWhiteSpace(tool.Name) ? "计时器" : tool.Name, tool.DurationSeconds > 0 ? tool.DurationSeconds : 300).Show();
                        break;
                    case "timerclassend":
                        {
                            int seconds = ClassEndRemainingSecondsProvider?.Invoke() ?? 0;
                            if (seconds <= 0)
                            {
                                MessageBox.Show("当前不在上课时间，无法计时到下课", "计时器到下课");
                                return;
                            }
                            new CountdownTimerWindow(string.IsNullOrWhiteSpace(tool.Name) ? "计时器到下课" : tool.Name, seconds).Show();
                        }
                        break;
                    case "usbcheckin":
                        ExecuteUsbOpen();
                        break;
                    case "fullscreenclock":
                        {
                            Rect workArea = TargetWorkAreaProvider != null ? TargetWorkAreaProvider() : SystemParameters.WorkArea;
                            new FullScreenClock(workArea).Show();
                        }
                        break;
                    case "lockscreen":
                        LockScreenHelper.ShowLockScreen();
                        break;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("执行操作时出现错误：\r\n" + ex.Message, "教学工具");
            }
        }

        private static void ExecuteUsbOpen()
        {
            DriveInfo[] drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Removable && d.IsReady).ToArray();
            if (drives.Length == 0)
            {
                MessageBox.Show("未检测到可移动磁盘", "可移动磁盘");
                return;
            }
            Process.Start("explorer.exe", "\"" + drives[0].RootDirectory.FullName + "\"");
        }

        private static void ExecuteDevice(string target)
        {
            switch (target)
            {
                case "lock":
                    Process.Start(new ProcessStartInfo("rundll32.exe", "user32.dll,LockWorkStation") { UseShellExecute = false, CreateNoWindow = true });
                    break;
                case "sleep":
                    if (MessageBox.Show("确定要让电脑进入休眠吗？", "设备操作", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
                    Process.Start(new ProcessStartInfo("rundll32.exe", "powrprof.dll,SetSuspendState 0,1,0") { UseShellExecute = false, CreateNoWindow = true });
                    break;
                case "shutdown":
                    if (MessageBox.Show("确定要立即关机吗？", "设备操作", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
                    Process.Start(new ProcessStartInfo("shutdown.exe", "/s /t 0") { UseShellExecute = false, CreateNoWindow = true });
                    break;
                case "restart":
                    if (MessageBox.Show("确定要立即重启吗？", "设备操作", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
                    Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0") { UseShellExecute = false, CreateNoWindow = true });
                    break;
                case "logoff":
                    if (MessageBox.Show("确定要注销当前用户吗？", "设备操作", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
                    Process.Start(new ProcessStartInfo("shutdown.exe", "/l") { UseShellExecute = false, CreateNoWindow = true });
                    break;
            }
        }
    }
}