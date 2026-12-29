using Microsoft.Win32;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using iNKORE.UI.WPF.Modern;
using iNKORE.UI.WPF.Modern.Common.IconKeys;
using iNKORE.UI.WPF.Modern.Controls;
using ZongziTEK_Blackboard_Sticker.Helpers;
using ZongziTEK_Blackboard_Sticker.Models;
using MessageBox = iNKORE.UI.WPF.Modern.Controls.MessageBox;
using WinForms = System.Windows.Forms;

namespace ZongziTEK_Blackboard_Sticker
{
    public partial class TeachingManagerWindow : Window
    {
        public event EventHandler Saved;
        private class BindingOption
        {
            public string Name { get; set; }
            public string TeacherId { get; set; }
        }

        private class BindingSubjectTag
        {
            public string DayKey { get; set; }
            public string Subject { get; set; }
        }

        private readonly TeachingStore store;
        private bool isRefreshing = false;
        private bool initializing = true;
        private bool subjectBindingsBuilt = false;
        private bool seewoToolsLoaded = false;
        private bool loadingSeewoTools = false;
        private Window recommendationPreviewWindow = null;
        private const string SeewoTagPrefix = "seewoapp\u001f";
        private readonly DispatcherTimer teacherNameRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };

        public TeachingManagerWindow(TeachingStore store)
        {
            InitializeComponent();
            this.store = store ?? new TeachingStore();
            this.store.Normalize();
            ToolActionHelper.NormalizeToolNames(this.store);
            teacherNameRefreshTimer.Tick += TeacherNameRefreshTimer_Tick;
            ComboBoxToolType.SelectedIndex = 0;
            ComboBoxDeviceAction.SelectedIndex = 0;
            ComboBoxAddDestination.SelectedIndex = 0;
            SelectDefaultBindingDay();
            RefreshTeacherList();
            UpdateToolFormVisibility();
            initializing = false;
            if (ListBoxTeachingSections != null) ListBoxTeachingSections.SelectedIndex = 0;
        }

        private void ListBoxTeachingSections_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ListBoxTeachingSections == null || ScrollViewerTeachingSection0 == null) return;
            int index = ListBoxTeachingSections.SelectedIndex;
            ScrollViewerTeachingSection0.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
            ScrollViewerTeachingSection1.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
            ScrollViewerTeachingSection2.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
            ScrollViewerTeachingSection3.Visibility = index == 3 ? Visibility.Visible : Visibility.Collapsed;
            if (index == 1 && !subjectBindingsBuilt)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (IsLoaded && ListBoxTeachingSections.SelectedIndex == 1) RefreshSubjectBindings();
                }), DispatcherPriority.Background);
            }
            else if (index == 2)
            {
                RefreshAfterSchoolTools();
                RefreshFallbackTools();
            }
            else if (index == 3)
            {
                RefreshExtras();
            }
        }

        private async void ExpanderAddTool_Expanded(object sender, RoutedEventArgs e)
        {
            if (seewoToolsLoaded || loadingSeewoTools) return;
            loadingSeewoTools = true;
            try
            {
                List<BuiltinLauncherItem> items = await Task.Run(() => LauncherBuiltinHelper.GetAll());
                if (!IsLoaded) return;
                foreach (BuiltinLauncherItem item in items.Where(i => i.Id.StartsWith("seewo_", StringComparison.OrdinalIgnoreCase)))
                {
                    if (ComboBoxToolType.Items.OfType<ComboBoxItem>().Any(c => (c.Content as string) == item.Name)) continue;
                    string tag = SeewoTagPrefix + item.Name + "\u001f" + item.Type + "\u001f" + item.Target + "\u001f" + (item.Arguments ?? "");
                    ComboBoxToolType.Items.Add(new ComboBoxItem { Content = item.Name, Tag = tag });
                }
                seewoToolsLoaded = true;
            }
            catch { }
            finally
            {
                loadingSeewoTools = false;
            }
        }

        private void TeachingManagerWindow_Loaded(object sender, RoutedEventArgs e)
        {
        }

        private string GetSelectedToolTag()
        {
            return (ComboBoxToolType.SelectedItem as ComboBoxItem)?.Tag as string ?? "app";
        }

        private static bool TryParseSeewoTag(string tag, out string name, out string toolType, out string target, out string args)
        {
            name = "";
            toolType = "app";
            target = "";
            args = "";
            if (string.IsNullOrEmpty(tag) || !tag.StartsWith(SeewoTagPrefix, StringComparison.Ordinal)) return false;
            string[] parts = tag.Substring(SeewoTagPrefix.Length).Split('\u001f');
            if (parts.Length < 3) return false;
            name = parts[0];
            toolType = string.IsNullOrWhiteSpace(parts[1]) ? "app" : parts[1];
            target = parts[2];
            args = parts.Length > 3 ? parts[3] : "";
            return !string.IsNullOrWhiteSpace(target);
        }

        private TeacherProfile SelectedTeacher => ListBoxTeachers.SelectedItem as TeacherProfile;

        private void RefreshTeacherList()
        {
            isRefreshing = true;
            string selectedId = SelectedTeacher?.Id;
            ListBoxTeachers.ItemsSource = null;
            ListBoxTeachers.ItemsSource = store.Teachers;
            TeacherProfile target = store.Teachers.FirstOrDefault(t => t.Id == selectedId) ?? store.Teachers.FirstOrDefault();
            ListBoxTeachers.SelectedItem = target;
            isRefreshing = false;
            LoadSelectedTeacher();
        }

        private void LoadSelectedTeacher()
        {
            teacherNameRefreshTimer.Stop();
            isRefreshing = true;
            if (SelectedTeacher == null)
            {
                TextBoxTeacherName.Text = "";
                StackPanelTeacherTools.Children.Clear();
                isRefreshing = false;
                return;
            }
            TextBoxTeacherName.Text = SelectedTeacher.Name;
            isRefreshing = false;
            RefreshTools();
        }

        private void ListBoxTeachers_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (isRefreshing) return;
            LoadSelectedTeacher();
        }

        private void TextBoxTeacherName_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (isRefreshing) return;
            if (SelectedTeacher == null) return;
            SelectedTeacher.Name = TextBoxTeacherName.Text.Trim();
            teacherNameRefreshTimer.Stop();
            teacherNameRefreshTimer.Start();
        }

        private void TeacherNameRefreshTimer_Tick(object sender, EventArgs e)
        {
            teacherNameRefreshTimer.Stop();
            bool oldRefresh = isRefreshing;
            isRefreshing = true;
            ListBoxTeachers.Items.Refresh();
            isRefreshing = oldRefresh;
            UpdateSubjectBindingTeacherNames();
        }

        private void UpdateSubjectBindingTeacherNames()
        {
            bool oldRefresh = isRefreshing;
            isRefreshing = true;
            List<BindingOption> options = BuildBindingOptions();
            foreach (Grid row in StackPanelSubjectBindings.Children.OfType<Grid>())
            {
                ComboBox combo = row.Children.OfType<ComboBox>().FirstOrDefault();
                if (combo == null) continue;
                string existingId = (combo.SelectedItem as BindingOption)?.TeacherId;
                if (existingId == null && combo.Tag is BindingSubjectTag tag)
                {
                    existingId = GetEffectiveTeacherId(tag.DayKey, tag.Subject);
                }
                existingId ??= "";
                combo.ItemsSource = options;
                combo.SelectedItem = options.FirstOrDefault(o => o.TeacherId == existingId) ?? options[0];
            }
            isRefreshing = oldRefresh;
        }

        private List<BindingOption> BuildBindingOptions()
        {
            var options = new List<BindingOption> { new BindingOption { Name = "未绑定", TeacherId = "" } };
            foreach (var teacher in store.Teachers)
            {
                options.Add(new BindingOption { Name = teacher.Name, TeacherId = teacher.Id });
            }
            return options;
        }

        private void ButtonNewTeacher_Click(object sender, RoutedEventArgs e)
        {
            string baseName = "新老师";
            string name = baseName;
            int n = 2;
            while (store.Teachers.Any(t => t.Name == name)) name = baseName + n++;
            var teacher = new TeacherProfile { Name = name };
            store.Teachers.Add(teacher);
            RefreshTeacherList();
            ListBoxTeachers.SelectedItem = teacher;
            RefreshSubjectBindings();
        }

        private void ButtonDeleteTeacher_Click(object sender, RoutedEventArgs e)
        {
            var teacher = SelectedTeacher;
            if (teacher == null) return;
            if (MessageBox.Show("确定删除老师“" + teacher.Name + "”及其推荐工具吗？", "删除老师", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
            store.Teachers.Remove(teacher);
            foreach (string key in store.SubjectTeacherIds.Where(p => p.Value == teacher.Id).Select(p => p.Key).ToList())
            {
                store.SubjectTeacherIds.Remove(key);
            }
            foreach (string dayKey in new List<string>(store.DaySubjectTeacherIds.Keys))
            {
                Dictionary<string, string> dayMap = store.DaySubjectTeacherIds[dayKey];
                if (dayMap == null) continue;
                foreach (string subject in dayMap.Where(p => p.Value == teacher.Id).Select(p => p.Key).ToList())
                {
                    dayMap.Remove(subject);
                }
                if (dayMap.Count == 0) store.DaySubjectTeacherIds.Remove(dayKey);
            }
            RefreshTeacherList();
            RefreshSubjectBindings();
        }

        private Border CreateActionRow(ToolAction action, Action removeAction)
        {
            Border border = new Border
            {
                Height = 40,
                Margin = new Thickness(0, 0, 0, 4),
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                BorderBrush = (Brush)FindResource("BorderBrush"),
                Background = (Brush)FindResource(ThemeKeys.CardBackgroundFillColorDefaultBrushKey)
            };
            Grid grid = new Grid { Margin = new Thickness(10, 4, 6, 4) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            FontIcon icon = new FontIcon { Icon = ToolActionHelper.GetIcon(action), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);
            TextBlock text = new TextBlock { Text = ToolActionHelper.GetSummary(action), Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);
            Button delete = new Button { Padding = new Thickness(0), Width = 28, Height = 28, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Content = new FontIcon { Icon = FluentSystemIcons.Delete_20_Regular } };
            delete.Click += (s, args) => removeAction();
            Grid.SetColumn(delete, 2);
            grid.Children.Add(delete);
            border.Child = grid;
            return border;
        }

        private void RefreshTools()
        {
            StackPanelTeacherTools.Children.Clear();
            var teacher = SelectedTeacher;
            if (teacher == null) return;
            foreach (var tool in teacher.Tools.ToList())
            {
                StackPanelTeacherTools.Children.Add(CreateActionRow(tool, () =>
                {
                    teacher.Tools.Remove(tool);
                    RefreshTools();
                }));
            }
        }

        private void RefreshExtras()
        {
            StackPanelLauncherExtras.Children.Clear();
            if (store.LauncherExtras.Count == 0)
            {
                StackPanelLauncherExtras.Children.Add(new TextBlock { Text = "暂无启动台快捷工具", Opacity = 0.6, FontSize = 12 });
                return;
            }
            foreach (var tool in store.LauncherExtras.ToList())
            {
                StackPanelLauncherExtras.Children.Add(CreateActionRow(tool, () =>
                {
                    store.LauncherExtras.Remove(tool);
                    RefreshExtras();
                }));
            }
        }

        private void RefreshAfterSchoolTools()
        {
            StackPanelAfterSchoolTools.Children.Clear();
            if (store.AfterSchoolTools.Count == 0)
            {
                StackPanelAfterSchoolTools.Children.Add(new TextBlock { Text = "暂无放学工具", Opacity = 0.6, FontSize = 12 });
                return;
            }
            foreach (var tool in store.AfterSchoolTools.ToList())
            {
                StackPanelAfterSchoolTools.Children.Add(CreateActionRow(tool, () =>
                {
                    store.AfterSchoolTools.Remove(tool);
                    RefreshAfterSchoolTools();
                }));
            }
        }

        private void RefreshFallbackTools()
        {
            StackPanelFallbackTools.Children.Clear();
            if (store.FallbackTools.Count == 0)
            {
                StackPanelFallbackTools.Children.Add(new TextBlock { Text = "暂无默认工具", Opacity = 0.6, FontSize = 12 });
                return;
            }
            foreach (var tool in store.FallbackTools.ToList())
            {
                StackPanelFallbackTools.Children.Add(CreateActionRow(tool, () =>
                {
                    store.FallbackTools.Remove(tool);
                    RefreshFallbackTools();
                }));
            }
        }

        private void RefreshSubjectBindings()
        {
            subjectBindingsBuilt = true;
            bool oldRefresh = isRefreshing;
            isRefreshing = true;
            StackPanelSubjectBindings.Children.Clear();
            string dayKey = GetSelectedBindingDayKey();
            if (ButtonSyncBindingsToAll != null) ButtonSyncBindingsToAll.IsEnabled = dayKey != "all";

            List<string> subjects = BuildSubjectList(dayKey);
            if (subjects.Count == 0)
            {
                StackPanelSubjectBindings.Children.Add(new TextBlock { Text = "当前课程表中没有可绑定的课程", Opacity = 0.6, FontSize = 12 });
                isRefreshing = oldRefresh;
                return;
            }

            List<BindingOption> options = BuildBindingOptions();
            foreach (string subject in subjects)
            {
                Grid row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                TextBlock label = new TextBlock { Text = subject, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(label, 0);
                row.Children.Add(label);

                ComboBox combo = new ComboBox
                {
                    DisplayMemberPath = "Name",
                    Tag = new BindingSubjectTag { DayKey = dayKey, Subject = subject }
                };
                combo.ItemsSource = options;
                string currentId = GetEffectiveTeacherId(dayKey, subject);
                combo.SelectedItem = options.FirstOrDefault(o => o.TeacherId == currentId) ?? options[0];
                combo.SelectionChanged += SubjectBindingCombo_SelectionChanged;
                Grid.SetColumn(combo, 1);
                row.Children.Add(combo);
                StackPanelSubjectBindings.Children.Add(row);
            }
            isRefreshing = oldRefresh;
        }

        private void SelectDefaultBindingDay()
        {
            string todayKey = DateTime.Today.DayOfWeek.ToString();
            ComboBoxItem target = ComboBoxBindingDay.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (i.Tag as string) == todayKey);
            ComboBoxBindingDay.SelectedItem = target ?? ComboBoxBindingDay.Items[0];
        }

        private string GetSelectedBindingDayKey()
        {
            return (ComboBoxBindingDay.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";
        }

        private void ComboBoxBindingDay_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (initializing || StackPanelSubjectBindings == null) return;
            if (!subjectBindingsBuilt) return;
            RefreshSubjectBindings();
        }

        private static bool IsIgnoredSubject(string subject)
        {
            if (string.IsNullOrWhiteSpace(subject)) return true;
            string s = subject.Trim();
            return s == "大课间" || s == "午休" || s == "午测" || s == "午测/自习" || s == "眼保健操" || s == "课间";
        }

        private List<string> BuildSubjectList(string dayKey)
        {
            var ordered = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = MainWindow.GetDataPath() + MainWindow.timetableFileName;
                if (File.Exists(path))
                {
                    var timetable = JsonConvert.DeserializeObject<Timetable>(File.ReadAllText(path));
                    if (timetable != null)
                    {
                        IEnumerable<string> keys = dayKey == "all" ? Timetable.DayKeys : new[] { dayKey };
                        foreach (string key in keys)
                        {
                            var day = timetable.GetDay(key);
                            if (day == null) continue;
                            foreach (var lesson in day)
                            {
                                string subject = lesson?.Subject?.Trim();
                                if (string.IsNullOrEmpty(subject) || IsIgnoredSubject(subject)) continue;
                                if (seen.Add(subject)) ordered.Add(subject);
                            }
                        }
                    }
                }
            }
            catch { }
            return ordered;
        }

        private string GetEffectiveTeacherId(string dayKey, string subject)
        {
            if (dayKey != "all" && store.DaySubjectTeacherIds != null && store.DaySubjectTeacherIds.TryGetValue(dayKey, out Dictionary<string, string> dayMap) && dayMap != null && dayMap.TryGetValue(subject, out string dayTeacherId))
            {
                return dayTeacherId ?? "";
            }
            if (store.SubjectTeacherIds != null && store.SubjectTeacherIds.TryGetValue(subject, out string teacherId))
            {
                return teacherId ?? "";
            }
            return "";
        }

        private void SetDayOverride(string dayKey, string subject, string teacherId)
        {
            if (!store.DaySubjectTeacherIds.TryGetValue(dayKey, out Dictionary<string, string> dayMap) || dayMap == null)
            {
                dayMap = new Dictionary<string, string>();
                store.DaySubjectTeacherIds[dayKey] = dayMap;
            }
            dayMap[subject] = teacherId ?? "";
        }

        private void RemoveDayOverride(string dayKey, string subject)
        {
            if (!store.DaySubjectTeacherIds.TryGetValue(dayKey, out Dictionary<string, string> dayMap) || dayMap == null) return;
            dayMap.Remove(subject);
            if (dayMap.Count == 0) store.DaySubjectTeacherIds.Remove(dayKey);
        }

        private void RemoveDayOverridesForSubject(string subject)
        {
            foreach (string dayKey in new List<string>(store.DaySubjectTeacherIds.Keys))
            {
                Dictionary<string, string> dayMap = store.DaySubjectTeacherIds[dayKey];
                if (dayMap == null) continue;
                dayMap.Remove(subject);
                if (dayMap.Count == 0) store.DaySubjectTeacherIds.Remove(dayKey);
            }
        }

        private void SubjectBindingCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (isRefreshing) return;
            if (sender is not ComboBox combo || combo.Tag is not BindingSubjectTag tag) return;
            if (combo.SelectedItem is not BindingOption option) return;
            string teacherId = option.TeacherId ?? "";
            if (tag.DayKey == "all")
            {
                if (string.IsNullOrEmpty(teacherId)) store.SubjectTeacherIds.Remove(tag.Subject);
                else store.SubjectTeacherIds[tag.Subject] = teacherId;
                RemoveDayOverridesForSubject(tag.Subject);
            }
            else
            {
                store.SubjectTeacherIds.TryGetValue(tag.Subject, out string globalId);
                globalId ??= "";
                if (teacherId == globalId) RemoveDayOverride(tag.DayKey, tag.Subject);
                else SetDayOverride(tag.DayKey, tag.Subject, teacherId);
            }
        }

        private void ButtonSyncBindingsToAll_Click(object sender, RoutedEventArgs e)
        {
            string dayKey = GetSelectedBindingDayKey();
            if (dayKey == "all") return;
            string dayName = (ComboBoxBindingDay.SelectedItem as ComboBoxItem)?.Content as string ?? dayKey;
            if (MessageBox.Show("将“" + dayName + "”的课程老师绑定同步到所有课程表吗？", "同步到所有课程表", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
            foreach (string subject in BuildSubjectList(dayKey))
            {
                string teacherId = GetEffectiveTeacherId(dayKey, subject);
                if (string.IsNullOrEmpty(teacherId)) store.SubjectTeacherIds.Remove(subject);
                else store.SubjectTeacherIds[subject] = teacherId;
                RemoveDayOverridesForSubject(subject);
            }
            RefreshSubjectBindings();
        }

        private void ComboBoxToolType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateToolFormVisibility();
        }

        private void ButtonBrowseToolTarget_Click(object sender, RoutedEventArgs e)
{
    string rawTag = GetSelectedToolTag();
    bool isSeewoApp = rawTag.StartsWith(SeewoTagPrefix, StringComparison.Ordinal);
    string type = isSeewoApp ? "seewoapp" : rawTag;
    if (type == "folder")
    {
        string current = TextBoxToolTarget.Text.Trim();
        string selected = ModernFolderPicker.Show(this, current);
        if (!string.IsNullOrWhiteSpace(selected))
        {
            TextBoxToolTarget.Text = selected;
        }
    }
    else if (type == "app")
    {
        OpenFileDialog dialog = new OpenFileDialog
        {
            Title = "选择要用作教学工具的软件",
            Filter = "程序 (*.exe;*.bat;*.cmd;*.lnk)|*.exe;*.bat;*.cmd;*.lnk|所有文件 (*.*)|*.*",
            CheckFileExists = true
        };
        string current = TextBoxToolTarget.Text.Trim();
        try
        {
            if (File.Exists(current)) dialog.FileName = current;
        }
        catch { }
        if (dialog.ShowDialog(this) == true)
        {
            TextBoxToolTarget.Text = dialog.FileName;
        }
    }
}

private string GetAddDestinationTag()
        {
            return (ComboBoxAddDestination.SelectedItem as ComboBoxItem)?.Tag as string ?? "teacher";
        }

        private void ComboBoxAddDestination_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ButtonAddTool == null) return;
            switch (GetAddDestinationTag())
            {
                case "afterschool":
                    ButtonAddTool.Content = "添加到放学";
                    break;
                case "fallback":
                    ButtonAddTool.Content = "添加到默认";
                    break;
                case "launcher":
                    ButtonAddTool.Content = "添加到启动台快捷工具";
                    break;
                default:
                    ButtonAddTool.Content = "添加到当前老师";
                    break;
            }
        }

        private void PrepareAddDestination(string tag)
        {
            if (ListBoxTeachingSections != null) ListBoxTeachingSections.SelectedIndex = 0;
            ExpanderAddTool.IsExpanded = true;
            foreach (ComboBoxItem item in ComboBoxAddDestination.Items)
            {
                if ((item.Tag as string) == tag)
                {
                    ComboBoxAddDestination.SelectedItem = item;
                    break;
                }
            }
            ExpanderAddTool.BringIntoView();
            TextBoxToolName.Focus();
        }

        private void ButtonGoAddAfterSchoolTool_Click(object sender, RoutedEventArgs e)
        {
            PrepareAddDestination("afterschool");
        }

        private void ButtonGoAddFallbackTool_Click(object sender, RoutedEventArgs e)
        {
            PrepareAddDestination("fallback");
        }

        private void ButtonGoAddExtra_Click(object sender, RoutedEventArgs e)
        {
            PrepareAddDestination("launcher");
        }

private void UpdateToolFormVisibility()
        {
            string rawTag = GetSelectedToolTag();
            bool isSeewoApp = rawTag.StartsWith(SeewoTagPrefix, StringComparison.Ordinal);
            string type = isSeewoApp ? "seewoapp" : rawTag;
            if (PanelToolTarget == null) return;
            PanelToolTarget.Visibility = !isSeewoApp && (type == "app" || type == "folder") ? Visibility.Visible : Visibility.Collapsed;
            if (TextBlockToolTargetLabel != null)
            {
                TextBlockToolTargetLabel.Text = type == "folder" ? "目标路径（文件夹、网络位置或网页地址）" : "目标路径（软件）";
            }
            if (ButtonBrowseToolTarget != null)
            {
                ButtonBrowseToolTarget.Content = type == "folder" ? "浏览文件夹…" : "浏览程序…";
            }
            PanelToolArguments.Visibility = !isSeewoApp && type == "app" ? Visibility.Visible : Visibility.Collapsed;
            PanelToolDevice.Visibility = type == "device" ? Visibility.Visible : Visibility.Collapsed;
            PanelToolTimer.Visibility = type == "timer" ? Visibility.Visible : Visibility.Collapsed;
        }

        private ToolAction BuildToolFromForm()
        {
            string rawTag = GetSelectedToolTag();
            bool isSeewoApp = TryParseSeewoTag(rawTag, out string seewoName, out string seewoType, out string seewoTarget, out string seewoArgs);
            string type = isSeewoApp ? "seewoapp" : rawTag;
            string target = TextBoxToolTarget.Text.Trim();
            string args = TextBoxToolArguments.Text.Trim();
            string name = TextBoxToolName.Text.Trim();

            if (!isSeewoApp && (type == "app" || type == "folder") && string.IsNullOrWhiteSpace(target))
            {
                MessageBox.Show("请填写目标路径");
                return null;
            }

            int duration = 300;
            if (type == "timer")
            {
                if (!int.TryParse(TextBoxTimerMinutes.Text.Trim(), out int minutes) || minutes <= 0 || minutes > 600)
                {
                    MessageBox.Show("请填写 1 到 600 之间的计时分钟数");
                    return null;
                }
                duration = minutes * 60;
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                switch (type)
                {
                    case "app":
                    case "folder":
                        try { name = Path.GetFileNameWithoutExtension(target); } catch { }
                        break;
                    case "seewoapp":
                        name = seewoName;
                        break;
                    case "device":
                        name = ToolActionHelper.GetDeviceDisplayName((ComboBoxDeviceAction.SelectedItem as ComboBoxItem)?.Tag as string ?? "shutdown");
                        break;
                    case "timer":
                        name = "计时器";
                        break;
                    case "timerclassend":
                        name = "计时器到下课";
                        break;
                    case "usbcheckin":
                        name = "可移动磁盘打开";
                        break;
                    case "fullscreenclock":
                        name = "全屏时钟";
                        break;
                    case "lockscreen":
                        name = "锁屏";
                        break;
                }
            }

            ToolAction tool = new ToolAction
            {
                Name = name,
                Type = type == "seewoapp" ? seewoType : type,
                Target = type == "seewoapp" ? seewoTarget : (type == "device" ? ((ComboBoxDeviceAction.SelectedItem as ComboBoxItem)?.Tag as string ?? "shutdown") : target),
                Arguments = type == "seewoapp" ? seewoArgs : (type == "app" ? args : ""),
                DurationSeconds = duration
            };
            return tool;
        }

        private void ButtonAddTool_Click(object sender, RoutedEventArgs e)
        {
            string destination = GetAddDestinationTag();
            TeacherProfile teacher = SelectedTeacher;
            if (destination == "teacher" && teacher == null)
            {
                MessageBox.Show("请先新建或选择一位老师");
                return;
            }
            ToolAction tool = BuildToolFromForm();
            if (tool == null) return;
            switch (destination)
            {
                case "afterschool":
                    store.AfterSchoolTools.Add(tool);
                    RefreshAfterSchoolTools();
                    break;
                case "fallback":
                    store.FallbackTools.Add(tool);
                    RefreshFallbackTools();
                    break;
                case "launcher":
                    store.LauncherExtras.Add(tool);
                    RefreshExtras();
                    break;
                default:
                    teacher.Tools.Add(tool);
                    RefreshTools();
                    break;
            }
            TextBoxToolName.Text = "";
            TextBoxToolTarget.Text = "";
            TextBoxToolArguments.Text = "";
        }

        private void ButtonPreviewRecommendation_Click(object sender, RoutedEventArgs e)
        {
            if (!ClickDebouncer.TryEnter("teaching_preview", 700)) return;
            if (recommendationPreviewWindow != null)
            {
                if (recommendationPreviewWindow.WindowState == WindowState.Minimized) recommendationPreviewWindow.WindowState = WindowState.Normal;
                recommendationPreviewWindow.Activate();
                return;
            }
            var teacher = SelectedTeacher;
            if (teacher == null)
            {
                MessageBox.Show("请先选择或新建一位老师");
                return;
            }
            if (teacher.Tools == null || teacher.Tools.Count == 0)
            {
                MessageBox.Show("当前老师还没有添加推荐工具");
                return;
            }
            Window preview = new Window
            {
                Title = "教学推荐预览",
                Width = 340,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false
            };
            recommendationPreviewWindow = preview;
            preview.Closed += (s, args) =>
            {
                if (ReferenceEquals(recommendationPreviewWindow, preview)) recommendationPreviewWindow = null;
            };
            StackPanel panel = new StackPanel { Margin = new Thickness(16) };
            panel.Children.Add(new TextBlock
            {
                Text = teacher.Name + " · 推荐工具预览",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 10)
            });
            foreach (ToolAction tool in teacher.Tools)
            {
                Button button = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Height = 36,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 0, 0, 4)
                };
                StackPanel stack = new StackPanel { Orientation = Orientation.Horizontal };
                stack.Children.Add(new FontIcon { Icon = ToolActionHelper.GetIcon(tool), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
                stack.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(tool.Name) ? ToolActionHelper.GetTypeDisplayName(tool.Type) : tool.Name,
                    VerticalAlignment = VerticalAlignment.Center
                });
                button.Content = stack;
                button.Click += (s, args) => ToolActionHelper.Execute(tool);
                panel.Children.Add(button);
            }
            preview.Content = panel;
            preview.Show();
        }

        private void ButtonCancel_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void ButtonSave_Click(object sender, RoutedEventArgs e)
        {
            store.Normalize();
            ToolActionHelper.Save(store);
            Saved?.Invoke(this, EventArgs.Empty);
            Close();
        }
    }
}