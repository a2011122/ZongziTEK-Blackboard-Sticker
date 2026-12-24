using IWshRuntimeLibrary;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ZongziTEK_Blackboard_Sticker.Models;
using File = System.IO.File;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class LauncherBuiltinHelper
    {
        public static List<BuiltinLauncherItem> GetAll()
        {
            List<BuiltinLauncherItem> items = new List<BuiltinLauncherItem>
            {
                new BuiltinLauncherItem { Id = "thispc", Name = "此电脑", Type = "thispc", DefaultVisible = true },
                new BuiltinLauncherItem { Id = "timer", Name = "计时器", Type = "timer", DurationSeconds = 300 },
                new BuiltinLauncherItem { Id = "timerclassend", Name = "计时器到下课", Type = "timerclassend" },
                new BuiltinLauncherItem { Id = "fullscreenclock", Name = "全屏时钟", Type = "fullscreenclock" },
                new BuiltinLauncherItem { Id = "lockscreen", Name = "锁屏", Type = "lockscreen" }
            };

            string easinote = FindSeewoApp(new[] { "希沃白板", "EN5", "EasiNote", "swenlauncher" }, new[]
            {
                @"C:\Program Files (x86)\Seewo\EasiNote5\swenlauncher\swenlauncher.exe",
                @"C:\Program Files\Seewo\EasiNote5\swenlauncher\swenlauncher.exe",
                @"C:\Program Files (x86)\Seewo\EasiNote5\EasiNote5.exe",
                @"C:\Program Files\Seewo\EasiNote5\EasiNote5.exe"
            });
            if (!string.IsNullOrEmpty(easinote))
            {
                items.Add(new BuiltinLauncherItem { Id = "seewo_easinote", Name = "希沃白板", Type = "app", Target = easinote, Arguments = "-m Display -iwb", DefaultVisible = true });
            }

            string manager = FindSeewoApp(new[] { "希沃管家", "希沃桌面助手", "SeewoServiceAssistant", "SeewoService-startup" }, new[]
            {
                @"C:\Program Files (x86)\Seewo\SeewoService\SeewoService-startup-with-main-window.exe",
                @"C:\Program Files\Seewo\SeewoService\SeewoService-startup-with-main-window.exe",
                @"C:\Program Files (x86)\Seewo\SeewoService\SeewoServiceAssistant.exe",
                @"C:\Program Files\Seewo\SeewoService\SeewoServiceAssistant.exe"
            });
            if (!string.IsNullOrEmpty(manager))
            {
                items.Add(new BuiltinLauncherItem { Id = "seewo_manager", Name = "希沃管家", Type = "app", Target = manager, DefaultVisible = true });
            }

            string show = FindSeewoApp(new[] { "希沃视频展台", "希沃展台", "SeewoVideoShow" }, Array.Empty<string>());
            if (!string.IsNullOrEmpty(show))
            {
                items.Add(new BuiltinLauncherItem { Id = "seewo_show", Name = "希沃视频展台", Type = "app", Target = show, DefaultVisible = true });
            }

            string cast = FindSeewoApp(new[] { "希沃传屏", "希沃授课助手", "SeewoCast", "EasyLink" }, Array.Empty<string>());
            if (!string.IsNullOrEmpty(cast))
            {
                items.Add(new BuiltinLauncherItem { Id = "seewo_cast", Name = "希沃传屏", Type = "app", Target = cast, DefaultVisible = true });
            }

            HashSet<string> knownTargets = new HashSet<string>(items.Where(i => !string.IsNullOrWhiteSpace(i.Target)).Select(i => i.Target), StringComparer.OrdinalIgnoreCase);
            HashSet<string> knownNames = new HashSet<string>(items.Where(i => i.Id.StartsWith("seewo_")).Select(i => i.Name), StringComparer.OrdinalIgnoreCase);
            foreach (BuiltinLauncherItem seewoTool in FindSeewoStandaloneTools(knownTargets, knownNames))
            {
                items.Add(seewoTool);
            }

            return items;
        }

        private static List<BuiltinLauncherItem> FindSeewoStandaloneTools(HashSet<string> knownTargets, HashSet<string> knownNames)
        {
            List<BuiltinLauncherItem> results = new List<BuiltinLauncherItem>();
            HashSet<string> seenNames = new HashSet<string>(knownNames, StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenTargets = new HashSet<string>(knownTargets, StringComparer.OrdinalIgnoreCase);

            foreach (string shortcut in EnumerateSeewoShortcuts())
            {
                string name = Path.GetFileNameWithoutExtension(shortcut);
                if (string.IsNullOrWhiteSpace(name)) continue;
                if (!name.Contains("希沃") && !name.StartsWith("Seewo", StringComparison.OrdinalIgnoreCase)) continue;
                if (name.Contains("白板") || name.Contains("管家") || name.Contains("展台") || name.Contains("传屏") || name.Contains("授课助手")) continue;
                string target = ReadShortcutTarget(shortcut);
                if (string.IsNullOrWhiteSpace(target) || !File.Exists(target)) continue;
                if (!seenTargets.Add(target) || !seenNames.Add(name)) continue;
                results.Add(CreateSeewoItem(name, target));
            }

            foreach (string root in GetSeewoRoots())
            {
                if (!Directory.Exists(root)) continue;
                int visited = 0;
                Stack<string> dirs = new Stack<string>();
                dirs.Push(root);
                while (dirs.Count > 0 && visited < 3000)
                {
                    string dir = dirs.Pop();
                    string[] subDirs;
                    string[] files;
                    try
                    {
                        subDirs = Directory.GetDirectories(dir);
                        files = Directory.GetFiles(dir, "*.exe");
                    }
                    catch { continue; }
                    foreach (string sub in subDirs)
                    {
                        string folder = Path.GetFileName(sub).ToLowerInvariant();
                        if (folder == "cache" || folder == "log" || folder == "logs" || folder == "temp" || folder == "data" || folder == "resources") continue;
                        dirs.Push(sub);
                    }
                    foreach (string file in files)
                    {
                        visited++;
                        string mapped = MapSeewoExeName(Path.GetFileNameWithoutExtension(file));
                        if (string.IsNullOrEmpty(mapped)) continue;
                        if (!seenTargets.Add(file) || !seenNames.Add(mapped)) continue;
                        results.Add(CreateSeewoItem(mapped, file));
                        if (results.Count >= 8) return results;
                    }
                }
            }
            return results;
        }

        private static BuiltinLauncherItem CreateSeewoItem(string name, string target)
        {
            string id = "seewo_tool_" + LockScreenHelper.Sha256Hex(target).Substring(0, 10);
            return new BuiltinLauncherItem { Id = id, Name = name, Type = "app", Target = target, DefaultVisible = true };
        }

        private static string MapSeewoExeName(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return null;
            string lower = fileName.ToLowerInvariant();
            if (lower.Contains("easinote") || lower.Contains("swenlauncher") || lower.Contains("seewoservice") ||
                lower.Contains("uninstall") || lower.Contains("updater") || lower.Contains("update") ||
                lower.Contains("crash") || lower.Contains("setup") || lower.Contains("install") || lower.Contains("repair"))
            {
                return null;
            }
            if (lower.Contains("timer") || lower.Contains("countdown") || lower.Contains("clock")) return "希沃计时器";
            if (lower.Contains("metronome") || lower.Contains("beat")) return "希沃节拍器";
            if (lower.Contains("random") || lower.Contains("picker") || lower.Contains("rollcall") || lower.Contains("lottery")) return "希沃随机选人";
            if (lower.Contains("spotlight")) return "希沃聚光灯";
            if (lower.Contains("magnifier") || lower.Contains("magnify") || lower.Contains("zoom")) return "希沃放大镜";
            if (lower.Contains("screenshot") || lower.Contains("snip") || lower.Contains("capture")) return "希沃截图";
            if (lower.Contains("desktop") || lower.Contains("toolbox")) return "希沃桌面工具";
            if (lower.Contains("lightboard") || lower.Contains("whiteboard")) return "希沃轻白板";
            return null;
        }

        private static IEnumerable<string> GetSeewoRoots()
        {
            List<string> roots = new List<string>
            {
                @"C:\Program Files (x86)\Seewo",
                @"C:\Program Files\Seewo",
                @"C:\ProgramData\Seewo"
            };
            try { roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Seewo")); } catch { }
            try { roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Seewo")); } catch { }
            foreach (string drive in DriveInfo.GetDrives().Where(d => d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable)).Select(d => d.RootDirectory.FullName))
            {
                try
                {
                    string dir = Path.Combine(drive, "Seewo");
                    if (Directory.Exists(dir)) roots.Add(dir);
                }
                catch { }
            }
            return roots.Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private static IEnumerable<string> EnumerateSeewoShortcuts()
        {
            List<string> roots = new List<string>();
            try { roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu)); } catch { }
            try { roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu)); } catch { }
            try { roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)); } catch { }
            try { roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)); } catch { }
            foreach (string root in roots.Distinct())
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                string[] shortcuts;
                try { shortcuts = Directory.GetFiles(root, "*.lnk", SearchOption.AllDirectories); }
                catch { continue; }
                foreach (string shortcut in shortcuts) yield return shortcut;
            }
        }

        private static string ReadShortcutTarget(string shortcut)
        {
            try
            {
                WshShell shell = new WshShell();
                IWshShortcut link = (IWshShortcut)shell.CreateShortcut(shortcut);
                return link.TargetPath;
            }
            catch { return null; }
        }

        public static bool IsVisible(BuiltinLauncherItem item, TeachingStore store)
        {
            if (item == null || store == null) return false;
            store.Normalize();
            bool removed = store.LauncherRemovedBuiltins.Contains(item.Id);
            if (item.DefaultVisible) return !removed;
            return store.LauncherAddedBuiltins.Contains(item.Id) && !removed;
        }

        public static void Show(BuiltinLauncherItem item, TeachingStore store)
        {
            if (item == null || store == null) return;
            store.Normalize();
            store.LauncherRemovedBuiltins.Remove(item.Id);
            if (!item.DefaultVisible && !store.LauncherAddedBuiltins.Contains(item.Id))
            {
                store.LauncherAddedBuiltins.Add(item.Id);
            }
        }

        public static void Hide(BuiltinLauncherItem item, TeachingStore store)
        {
            if (item == null || store == null) return;
            store.Normalize();
            if (item.DefaultVisible)
            {
                if (!store.LauncherRemovedBuiltins.Contains(item.Id)) store.LauncherRemovedBuiltins.Add(item.Id);
            }
            else
            {
                store.LauncherAddedBuiltins.Remove(item.Id);
                store.LauncherRemovedBuiltins.Remove(item.Id);
            }
        }

        private static string FindSeewoApp(string[] keywords, string[] candidatePaths)
        {
            foreach (string path in candidatePaths)
            {
                try { if (File.Exists(path)) return path; } catch { }
            }
            List<string> roots = new List<string>();
            try { roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu)); } catch { }
            try { roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu)); } catch { }
            try { roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)); } catch { }
            try { roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)); } catch { }
            foreach (string root in roots.Distinct())
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                try
                {
                    foreach (string shortcut in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                    {
                        string fileName = Path.GetFileNameWithoutExtension(shortcut);
                        if (!keywords.Any(k => fileName.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                        try
                        {
                            WshShell shell = new WshShell();
                            IWshShortcut link = (IWshShortcut)shell.CreateShortcut(shortcut);
                            if (!string.IsNullOrEmpty(link.TargetPath) && File.Exists(link.TargetPath))
                            {
                                return link.TargetPath;
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return null;
        }
    }
}