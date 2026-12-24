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

            return items;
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