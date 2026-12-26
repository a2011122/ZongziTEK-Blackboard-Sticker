using IWshRuntimeLibrary;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ZongziTEK_Blackboard_Sticker.Models;
using File = System.IO.File;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class LauncherBuiltinHelper
    {
        private static readonly object cacheLock = new object();
        private static List<BuiltinLauncherItem> cachedItems;
        private static DateTime cacheTime = DateTime.MinValue;

        public static void ClearCache()
        {
            lock (cacheLock)
            {
                cachedItems = null;
                cacheTime = DateTime.MinValue;
            }
        }

        public static List<BuiltinLauncherItem> GetAll(bool forceRefresh = false)
        {
            if (!forceRefresh)
            {
                lock (cacheLock)
                {
                    if (cachedItems != null && (DateTime.UtcNow - cacheTime).TotalMinutes < 5)
                    {
                        return new List<BuiltinLauncherItem>(cachedItems);
                    }
                }
            }

            List<BuiltinLauncherItem> items = BuildAll();
            lock (cacheLock)
            {
                cachedItems = new List<BuiltinLauncherItem>(items);
                cacheTime = DateTime.UtcNow;
            }
            return items;
        }

        private static List<BuiltinLauncherItem> BuildAll()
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

            HashSet<string> currentTargets = new HashSet<string>(items.Where(i => !string.IsNullOrWhiteSpace(i.Target)).Select(i => i.Target), StringComparer.OrdinalIgnoreCase);
            HashSet<string> currentNames = new HashSet<string>(items.Where(i => i.Id.StartsWith("seewo_")).Select(i => i.Name), StringComparer.OrdinalIgnoreCase);
            foreach (BuiltinLauncherItem sidebarTool in FindSeewoSidebarReferencedTools(currentTargets, currentNames))
            {
                items.Add(sidebarTool);
            }

            return items;
        }

        private static List<BuiltinLauncherItem> FindSeewoSidebarReferencedTools(HashSet<string> knownTargets, HashSet<string> knownNames)
        {
            List<BuiltinLauncherItem> results = new List<BuiltinLauncherItem>();
            HashSet<string> seenNames = new HashSet<string>(knownNames, StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenTargets = new HashSet<string>(knownTargets, StringComparer.OrdinalIgnoreCase);
            FindMaxHubAppWidgetTools(results, seenNames, seenTargets);
            FindResidentSideBarRegistryTools(results, seenNames, seenTargets);
            int registryVisited = 0;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Seewo"))
                {
                    if (key != null) ScanSeewoRegistryKey(key, 0, ref registryVisited, results, seenNames, seenTargets);
                }
            }
            catch { }
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"Software\Seewo"))
                {
                    if (key != null) ScanSeewoRegistryKey(key, 0, ref registryVisited, results, seenNames, seenTargets);
                }
            }
            catch { }
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"Software\WOW6432Node\Seewo"))
                {
                    if (key != null) ScanSeewoRegistryKey(key, 0, ref registryVisited, results, seenNames, seenTargets);
                }
            }
            catch { }

            int scannedFiles = 0;
            foreach (string root in GetSeewoRoots())
            {
                if (scannedFiles >= 300 || results.Count >= 16) break;
                if (!Directory.Exists(root)) continue;
                Stack<string> dirs = new Stack<string>();
                dirs.Push(root);
                while (dirs.Count > 0 && scannedFiles < 300 && results.Count < 16)
                {
                    string dir = dirs.Pop();
                    string[] subDirs;
                    string[] files;
                    try
                    {
                        subDirs = Directory.GetDirectories(dir);
                        files = Directory.GetFiles(dir);
                    }
                    catch { continue; }
                    foreach (string sub in subDirs)
                    {
                        string folder = Path.GetFileName(sub).ToLowerInvariant();
                        if (folder == "cache" || folder == "log" || folder == "logs" || folder == "temp" || folder == "data" || folder == "resources" || folder == "easicarecache" || folder == "tempcache") continue;
                        dirs.Push(sub);
                    }
                    foreach (string file in files)
                    {
                        string ext = Path.GetExtension(file).ToLowerInvariant();
                        if (ext != ".json" && ext != ".xml" && ext != ".ini" && ext != ".config" && ext != ".cfg" && ext != ".txt") continue;
                        string fileName = Path.GetFileName(file).ToLowerInvariant();
                        if (!(fileName.Contains("sidebar") || fileName.Contains("tool") || fileName.Contains("bar") || fileName.Contains("config") || fileName.Contains("setting") || fileName.Contains("menu") || fileName.Contains("plugin") || fileName.Contains("extension"))) continue;
                        try
                        {
                            FileInfo info = new FileInfo(file);
                            if (info.Length > 512 * 1024) continue;
                            scannedFiles++;
                            string content = File.ReadAllText(file);
                            foreach (string line in content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                            {
                                if (results.Count >= 16) break;
                                string mapped = MapSeewoToolText(line);
                                if (string.IsNullOrEmpty(mapped) || seenNames.Contains(mapped)) continue;
                                if (!TryExtractCommand(new[] { line }, out string target, out string args)) continue;
                                AddSidebarTool(results, seenNames, seenTargets, mapped, target, args);
                            }
                        }
                        catch { }
                    }
                }
            }
            return results;
        }

        private static void ScanSeewoRegistryKey(RegistryKey key, int depth, ref int visited, List<BuiltinLauncherItem> results, HashSet<string> seenNames, HashSet<string> seenTargets)
        {
            if (key == null || depth > 5 || visited > 1500 || results.Count >= 16) return;
            visited++;
            List<string> texts = new List<string>();
            try
            {
                texts.Add(key.Name);
                foreach (string valueName in key.GetValueNames())
                {
                    object value = key.GetValue(valueName);
                    if (value is string text)
                    {
                        texts.Add(valueName + "=" + text);
                    }
                }
                string mapped = MapSeewoToolText(string.Join("\n", texts));
                if (!string.IsNullOrEmpty(mapped) && !seenNames.Contains(mapped) && TryExtractCommand(texts, out string target, out string args))
                {
                    AddSidebarTool(results, seenNames, seenTargets, mapped, target, args);
                }
                if (depth < 5)
                {
                    foreach (string subName in key.GetSubKeyNames())
                    {
                        if (results.Count >= 16 || visited > 1500) break;
                        try
                        {
                            using (RegistryKey sub = key.OpenSubKey(subName))
                            {
                                ScanSeewoRegistryKey(sub, depth + 1, ref visited, results, seenNames, seenTargets);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private static void FindMaxHubAppWidgetTools(List<BuiltinLauncherItem> results, HashSet<string> seenNames, HashSet<string> seenTargets)
        {
            foreach (RegistryView view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            {
                if (results.Count >= 24) break;
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    {
                        string widgetPath = view == RegistryView.Registry32 ? @"SOFTWARE\MAXHUB\AppWidget" : @"SOFTWARE\WOW6432Node\MAXHUB\AppWidget";
                        string managerPath = view == RegistryView.Registry32 ? @"SOFTWARE\MAXHUB\AppManager" : @"SOFTWARE\WOW6432Node\MAXHUB\AppManager";
                        using (RegistryKey widgetRoot = baseKey.OpenSubKey(widgetPath))
                        using (RegistryKey managerRoot = baseKey.OpenSubKey(managerPath))
                        {
                            if (widgetRoot == null) continue;
                            foreach (string widgetKey in widgetRoot.GetSubKeyNames())
                            {
                                if (results.Count >= 24) break;
                                if (!widgetKey.StartsWith("com.cvte.maxhub.appwidget.", StringComparison.OrdinalIgnoreCase)) continue;
                                string lowerKey = widgetKey.ToLowerInvariant();
                                if (lowerKey.Contains("random") || lowerKey.Contains("rollcall") || lowerKey.Contains("lottery") || lowerKey.Contains("pick")) continue;
                                using (RegistryKey widget = widgetRoot.OpenSubKey(widgetKey))
                                {
                                    if (widget == null) continue;
                                    string appName = ReadString(managerRoot, widgetKey);
                                    if (string.IsNullOrWhiteSpace(appName)) continue;
                                    string display = ReadString(widget, "zh-CN");
                                    if (string.IsNullOrWhiteSpace(display)) display = ReadString(widget, "zh-CHS");
                                    if (string.IsNullOrWhiteSpace(display)) display = ReadString(widget, "default_lan");
                                    if (string.IsNullOrWhiteSpace(display)) display = MapSeewoToolText(widgetKey);
                                    if (string.IsNullOrWhiteSpace(display)) display = MapSeewoToolText(appName);
                                    if (string.IsNullOrWhiteSpace(display)) display = "希沃工具 " + widgetKey.Substring(widgetKey.LastIndexOf('.') + 1);
                                    if (IsExcludedSeewoName(display) || IsExcludedSeewoName(appName)) continue;
                                    string exePath = "";
                                    using (RegistryKey appKey = baseKey.OpenSubKey(@"SOFTWARE\MAXHUB\" + appName))
                                    {
                                        exePath = ReadString(appKey, "ActualExePath");
                                    }
                                    if (string.IsNullOrWhiteSpace(exePath))
                                    {
                                        exePath = ReadString(baseKey.OpenSubKey(@"SOFTWARE\MAXHUB\AppManager"), appName);
                                    }
                                    exePath = Environment.ExpandEnvironmentVariables(exePath ?? "").Trim().Trim('"');
                                    if (!File.Exists(exePath)) continue;
                                    string args = ReadString(widget, "params") ?? "";
                                    AddSidebarTool(results, seenNames, seenTargets, display, exePath, args);
                                }
                            }
                        }
                    }
                }
                catch { }
            }
        }

        private static void FindResidentSideBarRegistryTools(List<BuiltinLauncherItem> results, HashSet<string> seenNames, HashSet<string> seenTargets)
        {
            List<Tuple<RegistryHive, RegistryView, string>> roots = new List<Tuple<RegistryHive, RegistryView, string>>
            {
                Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\WOW6432Node\ResidentSideBar\QuickApp"),
                Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\WOW6432Node\ResidentSideBar\QuickTool"),
                Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\ResidentSideBar\QuickApp"),
                Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\ResidentSideBar\QuickTool"),
                Tuple.Create(RegistryHive.CurrentUser, RegistryView.Registry64, @"SOFTWARE\WOW6432Node\ResidentSideBar\QuickApp"),
                Tuple.Create(RegistryHive.CurrentUser, RegistryView.Registry64, @"SOFTWARE\WOW6432Node\ResidentSideBar\QuickTool"),
                Tuple.Create(RegistryHive.CurrentUser, RegistryView.Registry32, @"SOFTWARE\ResidentSideBar\QuickApp"),
                Tuple.Create(RegistryHive.CurrentUser, RegistryView.Registry32, @"SOFTWARE\ResidentSideBar\QuickTool")
            };
            foreach (Tuple<RegistryHive, RegistryView, string> root in roots)
            {
                if (results.Count >= 24) break;
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(root.Item1, root.Item2))
                    using (RegistryKey rootKey = baseKey.OpenSubKey(root.Item3))
                    {
                        if (rootKey == null) continue;
                        foreach (string subName in rootKey.GetSubKeyNames())
                        {
                            if (results.Count >= 24) break;
                            using (RegistryKey sub = rootKey.OpenSubKey(subName))
                            {
                                if (sub == null) continue;
                                string appName = ReadString(sub, "appName");
                                string appId = ReadString(sub, "appid");
                                string exePath = ReadString(sub, "exePath");
                                exePath = Environment.ExpandEnvironmentVariables(exePath ?? "").Trim().Trim('"');
                                if (!File.Exists(exePath)) continue;
                                string display = ReadString(sub, "zh-CN");
                                if (string.IsNullOrWhiteSpace(display)) display = ReadString(sub, "zh-CHS");
                                if (string.IsNullOrWhiteSpace(display)) display = ReadString(sub, "zh-Hans");
                                if (string.IsNullOrWhiteSpace(display)) display = ReadString(sub, "default_lan");
                                if (string.IsNullOrWhiteSpace(display))
                                {
                                    foreach (string valueName in sub.GetValueNames())
                                    {
                                        string lowerName = valueName.ToLowerInvariant();
                                        if (lowerName == "appid" || lowerName == "appname" || lowerName == "exepath" || lowerName == "iconpath" || lowerName == "params" || lowerName == "isneedposition" || lowerName == "isnew" || lowerName == "priority" || lowerName == "widget") continue;
                                        string candidate = ReadString(sub, valueName);
                                        if (!string.IsNullOrWhiteSpace(candidate))
                                        {
                                            display = candidate;
                                            break;
                                        }
                                    }
                                }
                                if (string.IsNullOrWhiteSpace(display)) display = MapSeewoToolText(appName + " " + subName + " " + appId + " " + exePath);
                                if (string.IsNullOrWhiteSpace(display)) display = appName;
                                if (string.IsNullOrWhiteSpace(display)) display = Path.GetFileNameWithoutExtension(exePath);
                                if (IsExcludedSeewoName(display) || IsExcludedSeewoName(appName) || IsExcludedSeewoName(exePath)) continue;
                                string args = ReadString(sub, "params") ?? "";
                                AddSidebarTool(results, seenNames, seenTargets, display, exePath, args);
                            }
                        }
                    }
                }
                catch { }
            }
        }

        private static string ReadString(RegistryKey key, string valueName)
        {
            if (key == null) return "";
            try
            {
                object value = key.GetValue(valueName);
                return value == null ? "" : value.ToString().Trim();
            }
            catch
            {
                return "";
            }
        }

        private static bool IsExcludedSeewoName(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            string lower = text.ToLowerInvariant();
            return lower.Contains("随机") || lower.Contains("抽选") || lower.Contains("选人") || lower.Contains("rollcall") || lower.Contains("random");
        }

        private static void AddSidebarTool(List<BuiltinLauncherItem> results, HashSet<string> seenNames, HashSet<string> seenTargets, string name, string target, string args)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            bool isUrl = Regex.IsMatch(target, @"^[a-zA-Z][a-zA-Z0-9+\-.]*://");
            string dedupe = target + "|" + args;
            if (seenTargets.Contains(dedupe)) return;
            if (!seenNames.Add(name)) return;
            seenTargets.Add(dedupe);
            string id = "seewo_side_" + LockScreenHelper.Sha256Hex(dedupe).Substring(0, 10);
            results.Add(new BuiltinLauncherItem
            {
                Id = id,
                Name = name,
                Type = isUrl ? "url" : "app",
                Target = target,
                Arguments = args ?? "",
                DefaultVisible = false
            });
        }

        private static bool TryExtractCommand(IEnumerable<string> values, out string target, out string args)
        {
            target = "";
            args = "";
            List<string> list = values.Where(v => !string.IsNullOrWhiteSpace(v)).ToList();
            string explicitArgs = "";
            foreach (string value in list)
            {
                int eq = value.IndexOf('=');
                if (eq > 0)
                {
                    string name = value.Substring(0, eq).Trim().ToLowerInvariant();
                    if (name == "args" || name == "arguments" || name == "parameters" || name == "startargs" || name == "cmdargs")
                    {
                        explicitArgs = value.Substring(eq + 1).Trim();
                    }
                }
                Match urlMatch = Regex.Match(value, @"(?:seewo[a-z0-9+.-]*|https?)://[^\s""'<>]+", RegexOptions.IgnoreCase);
                if (urlMatch.Success)
                {
                    target = urlMatch.Value.TrimEnd(',', ';', ')', ']');
                    args = "";
                    return true;
                }
            }
            foreach (string value in list)
            {
                Match exeMatch = Regex.Match(value, @"([A-Za-z]:\\[^""\r\n<>|]*?\.exe)", RegexOptions.IgnoreCase);
                if (!exeMatch.Success) continue;
                string candidate = exeMatch.Groups[1].Value.Trim();
                if (!File.Exists(candidate)) continue;
                target = candidate;
                string rest = value.Substring(exeMatch.Index + exeMatch.Length).Trim().Trim('"');
                if (!string.IsNullOrEmpty(explicitArgs)) args = explicitArgs;
                else if (!string.IsNullOrEmpty(rest) && !rest.Contains("=")) args = rest;
                else args = "";
                return true;
            }
            return false;
        }

        private static string MapSeewoToolText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string lower = text.ToLowerInvariant();
            if (lower.Contains("随机") || lower.Contains("抽选") || lower.Contains("选人") || lower.Contains("rollcall") || lower.Contains("random")) return null;
            if (lower.Contains("计时") || lower.Contains("倒计时") || lower.Contains("秒表") || lower.Contains("timer") || lower.Contains("countdown") || lower.Contains("stopwatch")) return "希沃计时器";
            if (lower.Contains("节拍器") || lower.Contains("metronome")) return "希沃节拍器";
            if (lower.Contains("聚光灯") || lower.Contains("spotlight")) return "希沃聚光灯";
            if (lower.Contains("放大镜") || lower.Contains("magnifier")) return "希沃放大镜";
            if (lower.Contains("截屏") || lower.Contains("截图") || lower.Contains("screenshot")) return "希沃截图";
            if (lower.Contains("批注") || lower.Contains("annotate")) return "希沃批注";
            if (lower.Contains("半屏") || lower.Contains("halfscreen")) return "希沃半屏";
            if (lower.Contains("冻屏") || lower.Contains("freeze")) return "希沃冻屏";
            if (lower.Contains("倒计日") || lower.Contains("倒数日")) return "希沃倒数日";
            if (lower.Contains("日历") || lower.Contains("calendar")) return "希沃日历";
            if (lower.Contains("翻译") || lower.Contains("translate")) return "希沃翻译";
            if (lower.Contains("板中板") || lower.Contains("lightboard") || lower.Contains("whiteboard")) return "希沃板中板";
            if (lower.Contains("答题")) return "希沃答题";
            if (lower.Contains("desktop") || lower.Contains("toolbox")) return "希沃桌面工具";
            return null;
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
                if (name.Contains("白板") || name.Contains("管家") || name.Contains("展台") || name.Contains("传屏") || name.Contains("授课助手") || name.Contains("随机选人") || name.Contains("随机抽选")) continue;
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
            return new BuiltinLauncherItem { Id = id, Name = name, Type = "app", Target = target, DefaultVisible = false };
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