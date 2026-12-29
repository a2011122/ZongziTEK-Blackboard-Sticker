using iNKORE.UI.WPF.Helpers;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ZongziTEK_Blackboard_Sticker.Helpers;
using ZongziTEK_Blackboard_Sticker.Models;
using ZongziTEK_Blackboard_Sticker.Services;
using MessageBox = iNKORE.UI.WPF.Modern.Controls.MessageBox;

namespace ZongziTEK_Blackboard_Sticker
{
    public partial class TimetableEditor : Window
    {
        public TimetableEditor()
        {
            InitializeComponent();

            var classIslandConnectorService = App.ServiceManager.GetService<ClassIslandConnectorService>();
            if (classIslandConnectorService != null && classIslandConnectorService.IsConnected && classIslandConnectorService.IsTimetableSyncEnabled)
            {
                InfoBarSharedTimetableEnabled.IsOpen = true;
            }

            if (File.Exists(MainWindow.GetDataPath() + MainWindow.timetableFileName))
            {
                try
                {
                    string text = File.ReadAllText(MainWindow.GetDataPath() + MainWindow.timetableFileName);
                    Timetable = JsonConvert.DeserializeObject<Timetable>(text) ?? new Timetable();
                }
                catch { }
            }

            Timetable.Monday ??= new List<Lesson>();
            Timetable.Tuesday ??= new List<Lesson>();
            Timetable.Wednesday ??= new List<Lesson>();
            Timetable.Thursday ??= new List<Lesson>();
            Timetable.Friday ??= new List<Lesson>();
            Timetable.Saturday ??= new List<Lesson>();
            Timetable.Sunday ??= new List<Lesson>();
            Timetable.Temp ??= new List<Lesson>();

            LoadScheduleStore();
            AutoSelectTimetableToEdit();
        }

        private void TimetableEditor_Loaded(object sender, RoutedEventArgs e)
        {
            if (!Helpers.TimetableMigrationHelper.HasLegacyDays(Timetable, schedules)) return;
            TimetableMigrationMode? mode = ChooseMigrationModeIfNeeded();
            if (mode == null) return;
            ApplyMigration(mode.Value);
        }

        private void TimetableEditor_Activated(object sender, EventArgs e)
        {
            if (isLoading) return;
            if (UpdateDoubleLessonMarkers()) isEdited = true;
        }

        private TimetableMigrationMode? ChooseMigrationModeIfNeeded()
        {
            if (!Helpers.TimetableMigrationHelper.IsIrregular(Timetable, schedules))
            {
                return TimetableMigrationMode.Merge;
            }
            var result = MessageBox.Show(
                "检测到旧版课程表各天的时间安排不一致，请选择迁移方式：\n\n" +
                "“是”：拆分版——按每天实际时间拆分为多个时间表，尽量保留原样。\n" +
                "“否”：合并版——统一采用节数最多的时间表，将其他天按时间点拼入，并把跨两节的延长课拆成两节连堂。\n" +
                "“取消”：暂不迁移（保存前仍会再次询问）。",
                "选择旧版课程表迁移方式",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);
            if (result == MessageBoxResult.Yes) return TimetableMigrationMode.Split;
            if (result == MessageBoxResult.No) return TimetableMigrationMode.Merge;
            return null;
        }

        private void ApplyMigration(TimetableMigrationMode mode)
        {
            var result = Helpers.TimetableMigrationHelper.Migrate(Timetable, schedules, mode);
            Timetable = result.Timetable;
            schedules = result.Schedules;
            isEdited = true;
            SaveSchedules();
            LoadTimetable();
            if (result.SplitLessonCount > 0)
            {
                MessageBox.Show("已完成合并版迁移，并将 " + result.SplitLessonCount + " 节延长课拆分为连堂课程。", "迁移完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void MenuItemMigrateLegacySplit_Click(object sender, RoutedEventArgs e)
        {
            RunManualMigration(TimetableMigrationMode.Split);
        }

        private void MenuItemMigrateLegacyMerge_Click(object sender, RoutedEventArgs e)
        {
            RunManualMigration(TimetableMigrationMode.Merge);
        }

        private void RunManualMigration(TimetableMigrationMode mode)
        {
            if (!Helpers.TimetableMigrationHelper.HasLegacyDays(Timetable, schedules))
            {
                MessageBox.Show("当前课程表没有需要迁移的旧版数据。", "旧版课程表迁移", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (MessageBox.Show("将按" + (mode == TimetableMigrationMode.Split ? "拆分版" : "合并版") + "重新整理当前课程表的时间表，是否继续？", "旧版课程表迁移", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            ApplyMigration(mode);
        }

        public static string schedulesFileName = "Schedules.json";

        private bool isCloseWithoutWarning = false;

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!isCloseWithoutWarning && isEdited)
            {
                e.Cancel = true;
                if (MessageBox.Show("部分修改仍未保存，是否保存这些更改？", "是否保存更改", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                {
                    SaveAll();
                    e.Cancel = false;
                }
                else
                {
                    if (MessageBox.Show("此操作将导致刚才的更改丢失，确定不要保存课表吗？", "关闭而不保存", MessageBoxButton.OKCancel) == MessageBoxResult.OK)
                    {
                        e.Cancel = false;
                    }
                }
            }
        }

        private void ButtonSave_Click(object sender, RoutedEventArgs e)
        {
            SaveAll();
        }

        private void SaveAll()
        {
            if (Helpers.TimetableMigrationHelper.HasLegacyDays(Timetable, schedules))
            {
                var mode = ChooseMigrationModeIfNeeded();
                if (mode == null) return;
                ApplyMigration(mode.Value);
            }
            UpdateDoubleLessonMarkers();
            SyncAllDaysWithTemplates();

            try
            {
                File.WriteAllText(MainWindow.GetDataPath() + MainWindow.timetableFileName, JsonConvert.SerializeObject(Timetable, Formatting.Indented));
            }
            catch { }
            SaveSchedules();
            isEdited = false;
            LoadTimetable();
        }

        private void ButtonClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private async void ComboBoxDay_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (isLoading) return;
            LoadTimetable();
            if (ComboBoxDay.SelectedIndex == 7)
            {
                InfoBarTempTimetable.IsOpen = true;

                DoubleAnimation heightAnimation = new()
                {
                    From = 0,
                    To = 50,
                    Duration = TimeSpan.FromMilliseconds(500),
                    EasingFunction = new CubicEase() { EasingMode = EasingMode.EaseOut }
                };
                InfoBarTempTimetable.BeginAnimation(HeightProperty, heightAnimation);
            }
            else if (InfoBarTempTimetable.IsOpen)
            {
                DoubleAnimation heightAnimation = new()
                {
                    From = 50,
                    To = 0,
                    Duration = TimeSpan.FromMilliseconds(500),
                    EasingFunction = new CubicEase() { EasingMode = EasingMode.EaseIn }
                };
                InfoBarTempTimetable.BeginAnimation(HeightProperty, heightAnimation);

                await Task.Delay(500);
                InfoBarTempTimetable.IsOpen = false;
            }
        }

        private void ComboBoxSchedule_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (isLoading) return;
            if (ComboBoxSchedule.SelectedItem is ScheduleTemplate template)
            {
                if (Timetable.GetDayScheduleId(GetSelectedDayKey()) == template.Id) return;
                Timetable.SetDayScheduleId(GetSelectedDayKey(), template.Id);
                ApplyTemplateToSelectedDay(template);
                isEdited = true;
                LoadTimetable();
            }
        }

        private void Item_LessonInfoChanged(object sender, EventArgs e)
        {
            if (isLoading) return;
            if (sender is TimetableEditorItem changedItem)
            {
                int index = ListStackPanel.Children.IndexOf(changedItem);
                if (index < 0 || index >= GetSelectedDay().Count) return;

                Lesson existingLesson = GetSelectedDay()[index];
                int periodIndex = existingLesson != null && existingLesson.PeriodIndex >= 0 ? existingLesson.PeriodIndex : index;
                var template = GetCurrentTemplate();
                TimeSpan start = TimeSpan.Zero;
                TimeSpan end = TimeSpan.Zero;
                if (template != null && periodIndex >= 0 && periodIndex < template.Periods.Count)
                {
                    start = template.Periods[periodIndex].StartTime;
                    end = template.Periods[periodIndex].EndTime;
                }
                else if (existingLesson != null)
                {
                    start = existingLesson.StartTime;
                    end = existingLesson.EndTime;
                }

                string subject = changedItem.Subject ?? "";
                bool keywordExam = subject.Contains("考试");
                if (keywordExam && !changedItem.IsExam)
                {
                    isLoading = true;
                    changedItem.IsExam = true;
                    isLoading = false;
                }
                bool isExam = changedItem.IsExam;
                bool isMorningReading = subject.Contains("早读");

                bool keepDouble = existingLesson != null && existingLesson.IsDoubleLesson &&
                                  string.Equals((existingLesson.Subject ?? "").Trim(), subject.Trim(), StringComparison.OrdinalIgnoreCase);
                Lesson lesson = new Lesson(subject, start, end,
                    changedItem.IsSplitBelow, changedItem.IsStrongClassOverNotificationEnabled,
                    isExam, periodIndex, isMorningReading, keepDouble);

                GetSelectedDay()[index] = lesson;

                changedItem.Margin = changedItem.IsSplitBelow ? new Thickness(0, 0, 0, 8) : new Thickness(0);
                UpdateDoubleLessonMarkers();
            }

            isEdited = true;
        }

        private void Item_LessonDeleting(object sender, EventArgs e)
        {
            if (sender is TimetableEditorItem itemToDelete)
            {
                int index = ListStackPanel.Children.IndexOf(itemToDelete);
                if (index >= 0 && index < GetSelectedDay().Count)
                {
                    GetSelectedDay().RemoveAt(index);
                }
            }

            isEdited = true;
            ReindexSelectedDay();
            LoadTimetable();
        }

        private void ButtonInsertLesson_Click(object sender, RoutedEventArgs e)
        {
            var template = GetCurrentTemplate();
            int index = 0;
            var day = GetSelectedDay();
            if (day.Count > 0) index = day.Max(l => Math.Max(l.PeriodIndex, 0)) + 1;
            if (template != null && index >= template.Periods.Count) index = day.Count;
            TimeSpan start = TimeSpan.Zero;
            TimeSpan end = TimeSpan.Zero;
            if (template != null && index < template.Periods.Count)
            {
                start = template.Periods[index].StartTime;
                end = template.Periods[index].EndTime;
            }

            GetSelectedDay().Add(new Lesson("", start, end, false, false, false, index));
            isEdited = true;
            LoadTimetable();
        }

        private void ScrollViewerTimetable_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.Delta > 0) ScrollViewerTimetable.LineUp();
            else ScrollViewerTimetable.LineDown();
        }

        private Timetable Timetable = new Timetable();
        private ScheduleStore schedules = new ScheduleStore();
        private bool isEdited = false;
        private bool isLoading = false;

        private void LoadScheduleStore()
        {
            string path = MainWindow.GetDataPath() + schedulesFileName;
            if (File.Exists(path))
            {
                try
                {
                    string text = File.ReadAllText(path);
                    schedules = JsonConvert.DeserializeObject<ScheduleStore>(text) ?? CurriculumPresets.CreateDefaultStore();
                }
                catch
                {
                    schedules = CurriculumPresets.CreateDefaultStore();
                }
            }
            else
            {
                schedules = CurriculumPresets.CreateDefaultStore();
            }
            schedules.Normalize();
            if (schedules.Templates.Count == 0)
            {
                schedules = CurriculumPresets.CreateDefaultStore();
            }
        }

        private void SaveSchedules()
        {
            try
            {
                File.WriteAllText(MainWindow.GetDataPath() + schedulesFileName, JsonConvert.SerializeObject(schedules, Formatting.Indented));
            }
            catch { }
        }

        private static bool SameTemplatePeriods(ScheduleTemplate template, List<Lesson> lessons)
        {
            if (template == null || template.Periods.Count < lessons.Count) return false;
            for (int i = 0; i < lessons.Count; i++)
            {
                if (template.Periods[i].StartTime != lessons[i].StartTime || template.Periods[i].EndTime != lessons[i].EndTime) return false;
            }
            return true;
        }

        private ScheduleTemplate BuildTemplateFromDay(string dayKey, List<Lesson> day)
        {
            string dayName = GetDayDisplayName(dayKey);
            var template = new ScheduleTemplate
            {
                Name = "自定义时间表（" + dayName + "）",
                Stage = "custom",
                Periods = new List<Period>()
            };
            for (int i = 0; i < day.Count; i++)
            {
                template.Periods.Add(new Period
                {
                    Index = i,
                    Label = "第" + (i + 1) + "节",
                    StartTime = day[i].StartTime,
                    EndTime = day[i].EndTime
                });
            }
            if (template.Periods.Count == 0)
            {
                var fallback = CurriculumPresets.CreateTemplate("custom");
                fallback.Name = template.Name;
                return fallback;
            }
            return template;
        }

        private static bool LooksLikeExam(string subject)
        {
            return !string.IsNullOrEmpty(subject) && subject.Contains("考试");
        }

        private static bool LooksLikeMorningReading(string subject)
        {
            return !string.IsNullOrEmpty(subject) && subject.Contains("早读");
        }

        private static void ApplyKeywordRecognition(Lesson lesson)
        {
            if (LooksLikeExam(lesson.Subject)) lesson.IsExam = true;
            if (LooksLikeMorningReading(lesson.Subject)) lesson.IsMorningReading = true;
        }

        private string MakeUniqueTemplateNameInternal(string name)
        {
            if (!schedules.Templates.Any(t => t.Name == name)) return name;
            int n = 2;
            while (schedules.Templates.Any(t => t.Name == name + " " + n)) n++;
            return name + " " + n;
        }

        private void MigrateLegacyDays()
        {
            var defaultTemplate = schedules.GetDefaultTemplate();
            var legacyDays = new List<KeyValuePair<string, List<Lesson>>>();

            foreach (string dayKey in Timetable.DayKeys)
            {
                var day = Timetable.GetDay(dayKey);
                if (day == null) continue;
                string scheduleId = Timetable.GetDayScheduleId(dayKey);
                if (!string.IsNullOrEmpty(scheduleId) && schedules.GetTemplate(scheduleId) != null)
                {
                    for (int i = 0; i < day.Count; i++)
                    {
                        day[i].PeriodIndex = i;
                        ApplyKeywordRecognition(day[i]);
                    }
                    continue;
                }

                if (day.Count > 0 && day.All(l => l.PeriodIndex < 0))
                {
                    legacyDays.Add(new KeyValuePair<string, List<Lesson>>(dayKey, day));
                }
                else
                {
                    Timetable.SetDayScheduleId(dayKey, defaultTemplate.Id);
                    for (int i = 0; i < day.Count; i++)
                    {
                        day[i].PeriodIndex = i;
                        ApplyKeywordRecognition(day[i]);
                    }
                }
            }

            if (legacyDays.Count > 0)
            {
                var representative = legacyDays.OrderByDescending(x => x.Value.Count).First();
                var template = schedules.Templates.FirstOrDefault(t => SameTemplatePeriods(t, representative.Value));
                if (template == null)
                {
                    template = BuildTemplateFromDay("旧版课程表", representative.Value);
                    template.Name = MakeUniqueTemplateNameInternal("旧版课程表时间表");
                    foreach (var period in template.Periods) period.Label = "第" + (period.Index + 1) + "节";
                    schedules.Templates.Add(template);
                }

                foreach (var pair in legacyDays)
                {
                    Timetable.SetDayScheduleId(pair.Key, template.Id);
                    for (int i = 0; i < pair.Value.Count; i++)
                    {
                        pair.Value[i].PeriodIndex = i;
                        ApplyKeywordRecognition(pair.Value[i]);
                    }
                }
            }
        }

        private void ApplyTemplateToSelectedDay(ScheduleTemplate template)
        {
            if (template == null) return;
            var day = GetSelectedDay();
            for (int i = 0; i < day.Count; i++)
            {
                day[i].PeriodIndex = i;
                if (i < template.Periods.Count)
                {
                    day[i].StartTime = template.Periods[i].StartTime;
                    day[i].EndTime = template.Periods[i].EndTime;
                }
            }
        }

        private void SyncAllDaysWithTemplates()
        {
            foreach (string dayKey in Timetable.DayKeys)
            {
                var day = Timetable.GetDay(dayKey);
                var template = schedules.GetTemplate(Timetable.GetDayScheduleId(dayKey)) ?? schedules.GetDefaultTemplate();
                if (template != null)
                {
                    Timetable.SetDayScheduleId(dayKey, template.Id);
                }
                if (day == null) continue;
                for (int i = 0; i < day.Count; i++)
                {
                    int periodIndex = day[i].PeriodIndex >= 0 ? day[i].PeriodIndex : i;
                    day[i].PeriodIndex = periodIndex;
                    if (template != null && periodIndex < template.Periods.Count)
                    {
                        day[i].StartTime = template.Periods[periodIndex].StartTime;
                        day[i].EndTime = template.Periods[periodIndex].EndTime;
                    }
                }
            }
        }

        private bool IsSelectedDayDenseAligned()
        {
            var day = GetSelectedDay();
            for (int i = 0; i < day.Count; i++)
            {
                if (day[i].PeriodIndex != i) return false;
            }
            return true;
        }

        private void ReindexSelectedDay()
        {
            var day = GetSelectedDay();
            var template = GetCurrentTemplate();
            if (!IsSelectedDayDenseAligned())
            {
                foreach (var lesson in day)
                {
                    if (lesson.PeriodIndex < 0) lesson.PeriodIndex = 0;
                    if (template != null && lesson.PeriodIndex < template.Periods.Count)
                    {
                        lesson.StartTime = template.Periods[lesson.PeriodIndex].StartTime;
                        lesson.EndTime = template.Periods[lesson.PeriodIndex].EndTime;
                    }
                }
                return;
            }
            for (int i = 0; i < day.Count; i++)
            {
                day[i].PeriodIndex = i;
                if (template != null && i < template.Periods.Count)
                {
                    day[i].StartTime = template.Periods[i].StartTime;
                    day[i].EndTime = template.Periods[i].EndTime;
                }
            }
        }

        private void LoadTimetable()
        {
            if (ComboBoxDay.SelectedIndex < 0) return;
            isLoading = true;

            var day = GetSelectedDay();
            var template = GetCurrentTemplate();

            ComboBoxSchedule.ItemsSource = schedules.Templates;
            ComboBoxSchedule.SelectedItem = template;

            TextBlockLessonCount.Text = day.Count.ToString();
            ListStackPanel.Children.Clear();
            ScrollViewerTimetable.ScrollToTop();

            var suggestions = GetSubjectSuggestions(template);

            for (int i = 0; i < day.Count; i++)
            {
                Lesson lesson = day[i];
                int periodIndex = lesson.PeriodIndex >= 0 ? lesson.PeriodIndex : i;
                Period period = template != null && periodIndex >= 0 && periodIndex < template.Periods.Count ? template.Periods[periodIndex] : null;
                string periodLabel = period != null
                    ? period.Label + "\n" + period.StartTime.ToString(@"hh\:mm") + "-" + period.EndTime.ToString(@"hh\:mm")
                    : lesson.StartTime.ToString(@"hh\:mm") + "-" + lesson.EndTime.ToString(@"hh\:mm");

                TimetableEditorItem item = new TimetableEditorItem()
                {
                    Subject = lesson.Subject,
                    SubjectSuggestions = suggestions,
                    PeriodLabel = periodLabel,
                    IsExam = lesson.IsExam,
                    IsSplitBelow = lesson.IsSplitBelow,
                    IsDoubleLesson = lesson.IsDoubleLesson,
                    IsStrongClassOverNotificationEnabled = lesson.IsStrongClassOverNotificationEnabled
                };
                if (lesson.IsSplitBelow) item.Margin = new Thickness(0, 0, 0, 8);
                item.LessonInfoChanged += Item_LessonInfoChanged;
                item.LessonDeleting += Item_LessonDeleting;
                ListStackPanel.Children.Add(item);
            }

            isLoading = false;
            UpdateDoubleLessonMarkers();
            SetButtonCopyIsEnabled();
        }

        private List<string> GetSubjectSuggestions(ScheduleTemplate template)
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string subject in CurriculumPresets.GetSubjects(template != null ? template.Stage : "custom"))
            {
                if (seen.Add(subject)) result.Add(subject);
            }
            foreach (string dayKey in Timetable.DayKeys)
            {
                foreach (var lesson in Timetable.GetDay(dayKey))
                {
                    string subject = lesson.Subject?.Trim();
                    if (!string.IsNullOrEmpty(subject) && seen.Add(subject)) result.Add(subject);
                }
            }
            return result;
        }

        private bool UpdateDoubleLessonMarkers()
        {
            bool enabled = MainWindow.Settings.TimetableSettings.IsAutoDoubleLessonEnabled;
            var day = GetSelectedDay();
            bool changed = false;
            for (int i = 0; i < ListStackPanel.Children.Count; i++)
            {
                if (ListStackPanel.Children[i] is not TimetableEditorItem item) continue;
                bool stored = i < day.Count && day[i] != null && day[i].IsDoubleLesson;
                bool isDouble;
                if (enabled)
                {
                    isDouble = false;
                    string subject = item.Subject?.Trim();
                    if (!string.IsNullOrEmpty(subject) && !subject.Contains("考试") && !subject.Contains("早读"))
                    {
                        if (i > 0 && ListStackPanel.Children[i - 1] is TimetableEditorItem prev &&
                            string.Equals(prev.Subject?.Trim(), subject, StringComparison.OrdinalIgnoreCase)) isDouble = true;
                        if (i + 1 < ListStackPanel.Children.Count && ListStackPanel.Children[i + 1] is TimetableEditorItem next &&
                            string.Equals(next.Subject?.Trim(), subject, StringComparison.OrdinalIgnoreCase)) isDouble = true;
                    }
                }
                else
                {
                    isDouble = stored;
                }
                item.IsDoubleLesson = isDouble;
                if (i < day.Count && day[i] != null && day[i].IsDoubleLesson != isDouble)
                {
                    day[i].IsDoubleLesson = isDouble;
                    changed = true;
                }
            }
            return changed;
        }

        private void ListStackPanel_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(typeof(TimetableEditorItem)) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        }

        private void ListStackPanel_Drop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(typeof(TimetableEditorItem))) return;
            if (e.Data.GetData(typeof(TimetableEditorItem)) is not TimetableEditorItem source) return;

            int sourceIndex = ListStackPanel.Children.IndexOf(source);
            if (sourceIndex < 0) return;

            Point pos = e.GetPosition(ListStackPanel);
            int targetIndex = ListStackPanel.Children.Count;
            for (int i = 0; i < ListStackPanel.Children.Count; i++)
            {
                if (ListStackPanel.Children[i] is FrameworkElement element)
                {
                    Point center = element.TranslatePoint(new Point(0, element.ActualHeight / 2), ListStackPanel);
                    if (pos.Y < center.Y)
                    {
                        targetIndex = i;
                        break;
                    }
                }
            }
            if (sourceIndex < targetIndex) targetIndex--;
            if (targetIndex == sourceIndex || targetIndex < 0) return;

            var day = GetSelectedDay();
            if (sourceIndex >= day.Count || targetIndex > day.Count) return;
            Lesson moved = day[sourceIndex];
            day.RemoveAt(sourceIndex);
            day.Insert(targetIndex, moved);
            ReindexSelectedDay();
            isEdited = true;
            LoadTimetable();
        }

        private void ButtonCopy_Click(object sender, RoutedEventArgs e)
        {
            ClipBoard = GetSelectedDay().Select(CloneLesson).ToList();

            if (ButtonCopy.ActualWidth > 32)
            {
                DoubleAnimation buttonCopyWidthAnimation = new()
                {
                    From = ButtonCopy.ActualWidth,
                    To = 32,
                    Duration = TimeSpan.FromMilliseconds(500),
                    EasingFunction = new CubicEase() { EasingMode = EasingMode.EaseInOut }
                };
                ButtonCopy.BeginAnimation(WidthProperty, buttonCopyWidthAnimation);

                ThicknessAnimation buttonCopyPaddingAnimation = new()
                {
                    From = new Thickness(10, 0, 10, 0),
                    To = new Thickness(7, 0, 0, 0),
                    Duration = TimeSpan.FromMilliseconds(500),
                    EasingFunction = new CubicEase() { EasingMode = EasingMode.EaseInOut }
                };
                ButtonCopy.BeginAnimation(PaddingProperty, buttonCopyPaddingAnimation);

                DoubleAnimation buttonPasteWidthAnimation = new()
                {
                    From = 0,
                    To = 32,
                    Duration = TimeSpan.FromMilliseconds(500),
                    EasingFunction = new CubicEase() { EasingMode = EasingMode.EaseInOut }
                };
                ButtonPaste.BeginAnimation(WidthProperty, buttonPasteWidthAnimation);
                ButtonPaste.Visibility = Visibility.Visible;

                DoubleAnimation buttonPasteOpacityAnimation = new()
                {
                    From = 0,
                    To = 1,
                    Duration = TimeSpan.FromMilliseconds(500),
                    EasingFunction = new CubicEase() { EasingMode = EasingMode.EaseInOut }
                };
                ButtonPaste.BeginAnimation(OpacityProperty, buttonPasteOpacityAnimation);

                LabelCopy.Visibility = Visibility.Collapsed;
            }
        }

        private void ButtonPaste_Click(object sender, RoutedEventArgs e)
        {
            if (GetSelectedDay().Count > 0)
            {
                if (MessageBox.Show("这里原有的课程将被覆盖", "确定要粘贴吗？", MessageBoxButton.OKCancel) == MessageBoxResult.Cancel)
                {
                    return;
                }
            }

            GetSelectedDay().Clear();
            foreach (Lesson lesson in ClipBoard)
            {
                GetSelectedDay().Add(CloneLesson(lesson));
            }
            ReindexSelectedDay();
            isEdited = true;
            LoadTimetable();
        }

        private static Lesson CloneLesson(Lesson l)
        {
            return new Lesson(l.Subject, l.StartTime, l.EndTime, l.IsSplitBelow, l.IsStrongClassOverNotificationEnabled, l.IsExam, l.PeriodIndex, l.IsMorningReading, l.IsDoubleLesson);
        }

        private List<Lesson> ClipBoard = new List<Lesson>();

        private List<Lesson> GetSelectedDay()
        {
            return Timetable.GetDay(GetSelectedDayKey());
        }

        private string GetSelectedDayKey()
        {
            int index = ComboBoxDay.SelectedIndex;
            if (index < 0 || index >= Timetable.DayKeys.Length) index = 0;
            return Timetable.DayKeys[index];
        }

        private static string GetDayDisplayName(string dayKey)
        {
            switch (dayKey)
            {
                case "Monday": return "周一";
                case "Tuesday": return "周二";
                case "Wednesday": return "周三";
                case "Thursday": return "周四";
                case "Friday": return "周五";
                case "Saturday": return "周六";
                case "Sunday": return "周日";
                case "Temp": return "临时";
            }
            return dayKey;
        }

        private ScheduleTemplate GetCurrentTemplate()
        {
            string id = Timetable.GetDayScheduleId(GetSelectedDayKey());
            return schedules.GetTemplate(id) ?? schedules.GetDefaultTemplate();
        }

        private void AutoSelectTimetableToEdit()
        {
            switch (MainWindow.timetableToShow_index)
            {
                case 1:
                    ComboBoxDay.SelectedIndex = 0;
                    break;
                case 2:
                    ComboBoxDay.SelectedIndex = 1;
                    break;
                case 3:
                    ComboBoxDay.SelectedIndex = 2;
                    break;
                case 4:
                    ComboBoxDay.SelectedIndex = 3;
                    break;
                case 5:
                    ComboBoxDay.SelectedIndex = 4;
                    break;
                case 6:
                    ComboBoxDay.SelectedIndex = 5;
                    break;
                case 0:
                    ComboBoxDay.SelectedIndex = 6;
                    break;
                case 7:
                    ComboBoxDay.SelectedIndex = 7;
                    break;
            }
            if (ComboBoxDay.SelectedIndex < 0) ComboBoxDay.SelectedIndex = 0;
        }

        private void SetButtonCopyIsEnabled()
        {
            ButtonCopy.IsEnabled = GetSelectedDay().Count != 0;
        }

        private void MenuItemNewCustomSchedule_Click(object sender, RoutedEventArgs e)
        {
            AddScheduleFromPreset("custom");
        }

        private void MenuItemNewPrimarySchedule_Click(object sender, RoutedEventArgs e)
        {
            AddScheduleFromPreset("primary");
        }

        private void MenuItemNewJuniorSchedule_Click(object sender, RoutedEventArgs e)
        {
            AddScheduleFromPreset("junior");
        }

        private void MenuItemNewSeniorSchedule_Click(object sender, RoutedEventArgs e)
        {
            AddScheduleFromPreset("senior");
        }

        private string MakeUniqueTemplateName(string name)
        {
            if (!schedules.Templates.Any(t => t.Name == name)) return name;
            int n = 2;
            while (schedules.Templates.Any(t => t.Name == name + " " + n)) n++;
            return name + " " + n;
        }

        private void AddScheduleFromPreset(string kind)
        {
            var template = CurriculumPresets.CreateTemplate(kind);
            template.Name = MakeUniqueTemplateName(template.Name);
            schedules.Templates.Add(template);
            Timetable.SetDayScheduleId(GetSelectedDayKey(), template.Id);
            ApplyTemplateToSelectedDay(template);
            isEdited = true;
            SaveSchedules();
            LoadTimetable();
        }

        private void MenuItemEditSchedule_Click(object sender, RoutedEventArgs e)
        {
            var template = GetCurrentTemplate();
            if (template == null) return;
            var editor = new ScheduleEditorWindow(template.Clone())
            {
                Owner = this
            };
            if (editor.ShowDialog() == true)
            {
                template.Name = string.IsNullOrWhiteSpace(editor.ResultTemplate.Name) ? template.Name : editor.ResultTemplate.Name.Trim();
                template.Stage = editor.ResultTemplate.Stage;
                template.Periods = editor.ResultTemplate.Periods;
                template.Normalize();
                SaveSchedules();
                ApplyTemplateToSelectedDay(template);
                isEdited = true;
                LoadTimetable();
            }
        }

        private void MenuItemSetDefaultSchedule_Click(object sender, RoutedEventArgs e)
        {
            var template = GetCurrentTemplate();
            if (template == null) return;
            schedules.DefaultTemplateId = template.Id;
            SaveSchedules();
            isEdited = true;
        }

        private void MenuItemDeleteSchedule_Click(object sender, RoutedEventArgs e)
        {
            var template = GetCurrentTemplate();
            if (template == null) return;
            if (schedules.Templates.Count <= 1)
            {
                MessageBox.Show("至少需要保留一个时间表");
                return;
            }
            if (MessageBox.Show("确定删除时间表“" + template.Name + "”吗？使用该时间表的日期将改用默认时间表。", "删除时间表", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;

            schedules.Templates.Remove(template);
            if (schedules.DefaultTemplateId == template.Id)
            {
                schedules.DefaultTemplateId = schedules.Templates[0].Id;
            }
            var defaultTemplate = schedules.GetDefaultTemplate();
            foreach (string dayKey in Timetable.DayKeys)
            {
                if (Timetable.GetDayScheduleId(dayKey) == template.Id)
                {
                    Timetable.SetDayScheduleId(dayKey, defaultTemplate.Id);
                }
            }
            ApplyTemplateToSelectedDay(defaultTemplate);
            isEdited = true;
            SaveSchedules();
            LoadTimetable();
        }

        private class TimetableExportBundle
        {
            public int Version { get; set; } = 2;
            public Timetable Timetable { get; set; }
            public ScheduleStore Schedules { get; set; }
        }

        private void ButtonExport_Click(object sender, RoutedEventArgs e)
        {
            SaveFileDialog saveFileDialog = new()
            {
                Title = "导出课程表",
                FileName = "Timetable.json",
                Filter = "JSON 课程表文件 (*.json)|*.json"
            };

            if (saveFileDialog.ShowDialog() == true)
            {
                SyncAllDaysWithTemplates();
                string text = JsonConvert.SerializeObject(new TimetableExportBundle
                {
                    Timetable = Timetable,
                    Schedules = schedules
                }, Formatting.Indented);
                try
                {
                    File.WriteAllText(saveFileDialog.FileName, text);
                }
                catch { }
            }
        }

        private void ImportBundleIntoEditor(string text)
        {
            JObject obj = JObject.Parse(text);
            if (obj["Timetable"] != null && obj["Schedules"] != null)
            {
                var bundle = obj.ToObject<TimetableExportBundle>();
                Timetable = bundle.Timetable ?? new Timetable();
                schedules = bundle.Schedules ?? CurriculumPresets.CreateDefaultStore();
                schedules.Normalize();
            }
            else
            {
                Timetable = obj.ToObject<Timetable>() ?? new Timetable();
            }
            Timetable.Monday ??= new List<Lesson>();
            Timetable.Tuesday ??= new List<Lesson>();
            Timetable.Wednesday ??= new List<Lesson>();
            Timetable.Thursday ??= new List<Lesson>();
            Timetable.Friday ??= new List<Lesson>();
            Timetable.Saturday ??= new List<Lesson>();
            Timetable.Sunday ??= new List<Lesson>();
            Timetable.Temp ??= new List<Lesson>();
            if (schedules.Templates.Count == 0) schedules = CurriculumPresets.CreateDefaultStore();
            if (Helpers.TimetableMigrationHelper.HasLegacyDays(Timetable, schedules))
            {
                var mode = ChooseMigrationModeIfNeeded();
                if (mode == null) return;
                var result = Helpers.TimetableMigrationHelper.Migrate(Timetable, schedules, mode.Value);
                Timetable = result.Timetable;
                schedules = result.Schedules;
                if (result.SplitLessonCount > 0)
                {
                    MessageBox.Show("导入完成，并将 " + result.SplitLessonCount + " 节延长课拆分为连堂课程。", "迁移完成", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            isEdited = true;
            SaveSchedules();
            LoadTimetable();
        }

        private void MenuItemImportFromTimetable_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog openFileDialog = new()
            {
                Title = "导入课程表",
                FileName = "Timetable.json",
                Filter = "JSON 课程表文件 (*.json)|*.json|所有文件 (*.*)|*.*"
            };

            if (openFileDialog.ShowDialog() == true)
            {
                if (File.Exists(openFileDialog.FileName))
                {
                    try
                    {
                        if (MessageBox.Show("这里原有的课程将被覆盖", "确定要导入吗？", MessageBoxButton.OKCancel) == MessageBoxResult.OK)
                        {
                            string text = File.ReadAllText(openFileDialog.FileName);
                            ImportBundleIntoEditor(text);
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(ex.Message);
                    }
                }
            }
        }

        private void MenuItemImportFromCses_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog openFileDialog = new()
            {
                Title = "导入课程表",
                FileName = "Timetable.yaml",
                Filter = "CSES 档案文件 (*.yaml;*.yml)|*.yaml;*.yml|所有文件 (*.*)|*.*"
            };

            if (openFileDialog.ShowDialog() == true)
            {
                if (File.Exists(openFileDialog.FileName))
                {
                    try
                    {
                        if (MessageBox.Show("这里原有的课程将被覆盖", "确定要导入吗？", MessageBoxButton.OKCancel) == MessageBoxResult.OK)
                        {
                            string text = File.ReadAllText(openFileDialog.FileName);
                            Timetable = Timetable.ConvertFromCses(text);
                            schedules = schedules ?? new ScheduleStore();
                            if (Helpers.TimetableMigrationHelper.HasLegacyDays(Timetable, schedules))
                            {
                                var mode = ChooseMigrationModeIfNeeded();
                                if (mode == null) return;
                                var result = Helpers.TimetableMigrationHelper.Migrate(Timetable, schedules, mode.Value);
                                Timetable = result.Timetable;
                                schedules = result.Schedules;
                            }
                            isEdited = true;
                            LoadTimetable();
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(ex.Message);
                    }
                }
            }
        }
    }
}