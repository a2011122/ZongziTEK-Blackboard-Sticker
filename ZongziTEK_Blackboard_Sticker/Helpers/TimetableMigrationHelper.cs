using System;
using System.Collections.Generic;
using System.Linq;
using ZongziTEK_Blackboard_Sticker.Models;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public enum TimetableMigrationMode
    {
        Split,
        Merge
    }

    public class TimetableMigrationResult
    {
        public Timetable Timetable { get; set; }
        public ScheduleStore Schedules { get; set; }
        public int TemplateCount { get; set; }
        public int SplitLessonCount { get; set; }
    }

    public static class TimetableMigrationHelper
    {
        private static readonly string[] Days = Timetable.DayKeys;

        public static bool HasLegacyDays(Timetable timetable, ScheduleStore store)
        {
            if (timetable == null) return false;
            if (store == null) store = new ScheduleStore();
            foreach (string key in Days)
            {
                var day = timetable.GetDay(key);
                if (day == null || day.Count == 0) continue;
                string scheduleId = timetable.GetDayScheduleId(key);
                bool validTemplate = !string.IsNullOrEmpty(scheduleId) && store.GetTemplate(scheduleId) != null;
                if (!validTemplate && day.All(l => l.PeriodIndex < 0)) return true;
            }
            return false;
        }

        public static bool IsIrregular(Timetable timetable, ScheduleStore store)
        {
            if (timetable == null) return false;
            if (store == null) store = new ScheduleStore();
            var signatures = new HashSet<string>();
            foreach (string key in Days)
            {
                var day = timetable.GetDay(key);
                if (day == null || day.Count == 0) continue;
                string scheduleId = timetable.GetDayScheduleId(key);
                bool validTemplate = !string.IsNullOrEmpty(scheduleId) && store.GetTemplate(scheduleId) != null;
                if (!validTemplate && day.All(l => l.PeriodIndex < 0))
                {
                    signatures.Add(GetTimeSignature(day));
                }
            }
            return signatures.Count > 1;
        }

        public static string GetTimeSignature(IEnumerable<Lesson> lessons)
        {
            if (lessons == null) return "";
            return string.Join(";", lessons
                .Where(l => l != null)
                .OrderBy(l => l.StartTime)
                .ThenBy(l => l.EndTime)
                .Select(l => l.StartTime.ToString(@"hh\:mm") + "-" + l.EndTime.ToString(@"hh\:mm")));
        }

        public static TimetableMigrationResult Migrate(Timetable source, ScheduleStore store, TimetableMigrationMode mode)
        {
            var timetable = source ?? new Timetable();
            var schedules = store ?? new ScheduleStore();
            EnsureDays(timetable);
            schedules.Normalize();
            if (schedules.Templates.Count == 0)
            {
                var seed = CurriculumPresets.CreateDefaultStore();
                schedules.DefaultTemplateId = seed.DefaultTemplateId;
                schedules.Templates = seed.Templates;
            }

            var legacyDays = GetLegacyDayKeys(timetable, schedules);
            var result = new TimetableMigrationResult
            {
                Timetable = timetable,
                Schedules = schedules
            };

            foreach (string key in Days)
            {
                var day = timetable.GetDay(key);
                if (day == null) continue;
                foreach (var lesson in day) ApplyKeywordRecognition(lesson);
            }

            if (legacyDays.Count == 0)
            {
                AssignMissingScheduleIds(timetable, schedules);
                result.TemplateCount = schedules.Templates.Count;
                return result;
            }

            if (mode == TimetableMigrationMode.Split)
            {
                MigrateSplit(timetable, schedules, legacyDays, result);
            }
            else
            {
                MigrateMerge(timetable, schedules, legacyDays, result);
            }

            AssignMissingScheduleIds(timetable, schedules);
            schedules.Normalize();
            result.TemplateCount = schedules.Templates.Count;
            return result;
        }

        private static void MigrateSplit(Timetable timetable, ScheduleStore schedules, List<string> legacyDays, TimetableMigrationResult result)
        {
            var groups = new Dictionary<string, List<string>>();
            foreach (string key in legacyDays)
            {
                var day = timetable.GetDay(key);
                string sig = GetTimeSignature(day);
                if (!groups.TryGetValue(sig, out var keys))
                {
                    keys = new List<string>();
                    groups[sig] = keys;
                }
                keys.Add(key);
            }

            foreach (var group in groups)
            {
                var firstKey = group.Value[0];
                var firstDay = timetable.GetDay(firstKey).Where(l => l != null).OrderBy(l => l.StartTime).ThenBy(l => l.EndTime).ToList();
                string dayNames = string.Join("、", group.Value.Select(GetDayDisplayName));
                var template = new ScheduleTemplate
                {
                    Name = MakeUniqueTemplateName(schedules, "旧版拆分时间表（" + dayNames + "）"),
                    Stage = "custom",
                    Periods = firstDay.Select((l, i) => new Period
                    {
                        Index = i,
                        Label = "第" + (i + 1) + "节",
                        StartTime = l.StartTime,
                        EndTime = l.EndTime
                    }).ToList()
                };
                schedules.Templates.Add(template);

                foreach (string key in group.Value)
                {
                    var day = timetable.GetDay(key);
                    day.Sort((x, y) => x.StartTime.CompareTo(y.StartTime));
                    timetable.SetDayScheduleId(key, template.Id);
                    for (int i = 0; i < day.Count; i++)
                    {
                        day[i].PeriodIndex = i;
                        if (i < template.Periods.Count)
                        {
                            day[i].StartTime = template.Periods[i].StartTime;
                            day[i].EndTime = template.Periods[i].EndTime;
                        }
                        ApplyKeywordRecognition(day[i]);
                    }
                }
            }
        }

        private static void MigrateMerge(Timetable timetable, ScheduleStore schedules, List<string> legacyDays, TimetableMigrationResult result)
        {
            var candidateDays = Days
                .Select(key => new { Key = key, Lessons = timetable.GetDay(key).Where(l => l != null).OrderBy(l => l.StartTime).ThenBy(l => l.EndTime).ToList() })
                .Where(x => x.Lessons.Count > 0)
                .ToList();
            if (candidateDays.Count == 0) return;

            var baseDay = candidateDays
                .OrderByDescending(x => x.Lessons.Count)
                .ThenBy(x => x.Lessons.Average(l => Math.Max(0, (l.EndTime - l.StartTime).TotalMinutes)))
                .ThenBy(x => x.Lessons[0].StartTime)
                .First();

            var template = new ScheduleTemplate
            {
                Name = MakeUniqueTemplateName(schedules, "旧版合并时间表"),
                Stage = "custom",
                Periods = baseDay.Lessons.Select((l, i) => new Period
                {
                    Index = i,
                    Label = "第" + (i + 1) + "节",
                    StartTime = l.StartTime,
                    EndTime = l.EndTime
                }).ToList()
            };
            template.Normalize();

            var attempted = new HashSet<string>();
            for (int pass = 0; pass < 3; pass++)
            {
                var mapped = new Dictionary<string, List<Lesson>>();
                var unmatched = new List<Lesson>();
                int splitCount = 0;

                foreach (string key in Days)
                {
                    var source = timetable.GetDay(key).Where(l => l != null).OrderBy(l => l.StartTime).ThenBy(l => l.EndTime).ToList();
                    if (source.Count == 0)
                    {
                        mapped[key] = new List<Lesson>();
                        continue;
                    }

                    var matches = new List<Lesson>();
                    var matchedBySource = new Dictionary<Lesson, List<int>>();
                    var usedSource = new HashSet<Lesson>();
                    for (int p = 0; p < template.Periods.Count; p++)
                    {
                        var period = template.Periods[p];
                        Lesson best = null;
                        double bestScore = 0;
                        foreach (var lesson in source)
                        {
                            double score = OverlapScore(lesson, period);
                            if (score > bestScore)
                            {
                                bestScore = score;
                                best = lesson;
                            }
                        }

                        Lesson newLesson = null;
                        if (best != null && bestScore > 0)
                        {
                            newLesson = CloneWithPeriod(best, period, p);
                            if (!matchedBySource.TryGetValue(best, out var list))
                            {
                                list = new List<int>();
                                matchedBySource[best] = list;
                            }
                            list.Add(matches.Count);
                            usedSource.Add(best);
                        }
                        matches.Add(newLesson);
                    }

                    foreach (var entry in matchedBySource)
                    {
                        if (entry.Value.Count > 1)
                        {
                            foreach (int idx in entry.Value)
                            {
                                matches[idx].IsDoubleLesson = true;
                                splitCount++;
                            }
                        }
                        else if (entry.Value.Count == 1 && entry.Key.IsDoubleLesson)
                        {
                            matches[entry.Value[0]].IsDoubleLesson = true;
                        }
                    }

                    foreach (var lesson in source)
                    {
                        if (usedSource.Contains(lesson)) continue;
                        if (string.IsNullOrWhiteSpace(lesson.Subject)) continue;
                        unmatched.Add(lesson);
                    }

                    var dense = new List<Lesson>();
                    for (int p = 0; p < matches.Count; p++)
                    {
                        if (matches[p] == null) continue;
                        matches[p].PeriodIndex = p;
                        dense.Add(matches[p]);
                    }
                    mapped[key] = dense;
                }

                var newPeriods = new List<Period>();
                foreach (var lesson in unmatched)
                {
                    string sig = lesson.StartTime.ToString(@"hh\:mm") + "-" + lesson.EndTime.ToString(@"hh\:mm");
                    if (attempted.Contains(sig)) continue;
                    bool overlapsExisting = template.Periods.Any(p => OverlapScore(lesson, p) > 0);
                    if (overlapsExisting) continue;
                    attempted.Add(sig);
                    newPeriods.Add(new Period
                    {
                        Index = template.Periods.Count + newPeriods.Count,
                        Label = "",
                        StartTime = lesson.StartTime,
                        EndTime = lesson.EndTime
                    });
                }

                if (newPeriods.Count > 0)
                {
                    template.Periods.AddRange(newPeriods);
                    template.Periods = template.Periods.OrderBy(p => p.StartTime).ThenBy(p => p.EndTime).ToList();
                    template.Normalize();
                    continue;
                }

                schedules.Templates.Add(template);
                foreach (string key in Days)
                {
                    timetable.SetDayScheduleId(key, template.Id);
                    var target = timetable.GetDay(key);
                    target.Clear();
                    target.AddRange(mapped[key]);
                    foreach (var lesson in target) ApplyKeywordRecognition(lesson);
                }
                result.SplitLessonCount = splitCount;
                return;
            }

            schedules.Templates.Add(template);
            foreach (string key in Days)
            {
                timetable.SetDayScheduleId(key, template.Id);
            }
        }

        private static double OverlapScore(Lesson lesson, Period period)
        {
            if (lesson == null || period == null) return 0;
            if (lesson.EndTime <= period.StartTime || lesson.StartTime >= period.EndTime) return 0;
            var start = lesson.StartTime > period.StartTime ? lesson.StartTime : period.StartTime;
            var end = lesson.EndTime < period.EndTime ? lesson.EndTime : period.EndTime;
            double overlap = (end - start).TotalSeconds;
            if (overlap <= 0) return 0;
            double periodSeconds = Math.Max(1, (period.EndTime - period.StartTime).TotalSeconds);
            double lessonSeconds = Math.Max(1, (lesson.EndTime - lesson.StartTime).TotalSeconds);
            double ratio = overlap / Math.Min(periodSeconds, lessonSeconds);
            bool containsMidpoint = lesson.StartTime <= period.StartTime + TimeSpan.FromTicks((period.EndTime - period.StartTime).Ticks / 2) &&
                                    lesson.EndTime >= period.StartTime + TimeSpan.FromTicks((period.EndTime - period.StartTime).Ticks / 2);
            if (ratio < 0.35 && !containsMidpoint) return 0;
            return ratio + (containsMidpoint ? 0.05 : 0) + overlap / Math.Max(periodSeconds, lessonSeconds) * 0.01;
        }

        private static Lesson CloneWithPeriod(Lesson source, Period period, int periodIndex)
        {
            return new Lesson(
                source.Subject ?? "",
                period.StartTime,
                period.EndTime,
                source.IsSplitBelow,
                source.IsStrongClassOverNotificationEnabled,
                source.IsExam,
                periodIndex,
                source.IsMorningReading,
                source.IsDoubleLesson);
        }

        private static List<string> GetLegacyDayKeys(Timetable timetable, ScheduleStore schedules)
        {
            var result = new List<string>();
            foreach (string key in Days)
            {
                var day = timetable.GetDay(key);
                if (day == null || day.Count == 0) continue;
                string scheduleId = timetable.GetDayScheduleId(key);
                bool validTemplate = !string.IsNullOrEmpty(scheduleId) && schedules.GetTemplate(scheduleId) != null;
                if (!validTemplate && day.All(l => l.PeriodIndex < 0)) result.Add(key);
            }
            return result;
        }

        private static void AssignMissingScheduleIds(Timetable timetable, ScheduleStore schedules)
        {
            var defaultTemplate = schedules.GetDefaultTemplate();
            if (defaultTemplate == null) return;
            foreach (string key in Days)
            {
                var day = timetable.GetDay(key);
                if (day == null) continue;
                string scheduleId = timetable.GetDayScheduleId(key);
                if (string.IsNullOrEmpty(scheduleId) || schedules.GetTemplate(scheduleId) == null)
                {
                    timetable.SetDayScheduleId(key, defaultTemplate.Id);
                    for (int i = 0; i < day.Count; i++)
                    {
                        if (day[i].PeriodIndex < 0) day[i].PeriodIndex = i;
                        ApplyKeywordRecognition(day[i]);
                    }
                }
                else
                {
                    for (int i = 0; i < day.Count; i++)
                    {
                        if (day[i].PeriodIndex < 0) day[i].PeriodIndex = i;
                        ApplyKeywordRecognition(day[i]);
                    }
                }
            }
        }

        private static string MakeUniqueTemplateName(ScheduleStore schedules, string name)
        {
            if (!schedules.Templates.Any(t => t.Name == name)) return name;
            int n = 2;
            while (schedules.Templates.Any(t => t.Name == name + " " + n)) n++;
            return name + " " + n;
        }

        private static void ApplyKeywordRecognition(Lesson lesson)
        {
            if (lesson == null) return;
            string subject = lesson.Subject ?? "";
            if (subject.Contains("考试")) lesson.IsExam = true;
            if (subject.Contains("早读")) lesson.IsMorningReading = true;
        }

        private static void EnsureDays(Timetable timetable)
        {
            timetable.Monday ??= new List<Lesson>();
            timetable.Tuesday ??= new List<Lesson>();
            timetable.Wednesday ??= new List<Lesson>();
            timetable.Thursday ??= new List<Lesson>();
            timetable.Friday ??= new List<Lesson>();
            timetable.Saturday ??= new List<Lesson>();
            timetable.Sunday ??= new List<Lesson>();
            timetable.Temp ??= new List<Lesson>();
        }

        private static string GetDayDisplayName(string key)
        {
            switch (key)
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
            return key;
        }
    }
}