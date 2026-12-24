using System;
using System.Collections.Generic;
using System.Linq;

namespace ZongziTEK_Blackboard_Sticker.Models
{
    public static class CurriculumPresets
    {
        public static readonly string[] PrimarySubjects = new[]
        {
            "早读", "语文", "数学", "英语", "道德与法治", "科学", "体育与健康", "音乐", "美术", "劳动", "信息科技", "班会"
        };

        public static readonly string[] JuniorSubjects = new[]
        {
            "早读", "语文", "数学", "英语", "道德与法治", "历史", "地理", "物理", "化学", "生物学", "体育与健康", "音乐", "美术", "信息技术", "劳动", "班会"
        };

        public static readonly string[] SeniorSubjects = new[]
        {
            "早读", "语文", "数学", "英语", "物理", "化学", "生物", "思想政治", "历史", "地理", "技术", "体育与健康", "音乐", "美术", "劳动", "班会"
        };

        public static string[] GetSubjects(string stage)
        {
            switch (stage)
            {
                case "primary":
                    return PrimarySubjects;
                case "junior":
                    return JuniorSubjects;
                case "senior":
                    return SeniorSubjects;
                default:
                    return PrimarySubjects.Concat(JuniorSubjects).Concat(SeniorSubjects).Distinct().ToArray();
            }
        }

        public static string GetStageName(string stage)
        {
            switch (stage)
            {
                case "primary":
                    return "小学";
                case "junior":
                    return "初中";
                case "senior":
                    return "高中";
                default:
                    return "自定义";
            }
        }

        public static ScheduleTemplate CreateTemplate(string kind)
        {
            var template = new ScheduleTemplate
            {
                Name = "新建时间表",
                Stage = kind,
                Periods = new List<Period>()
            };

            switch (kind)
            {
                case "primary":
                    template.Name = "小学作息";
                    AddPeriods(template, new[]
                    {
                        ("08:00", "08:40"), ("08:50", "09:30"), ("09:50", "10:30"), ("10:40", "11:20"),
                        ("14:00", "14:40"), ("14:50", "15:30"), ("15:40", "16:20"), ("16:30", "17:10")
                    });
                    break;
                case "junior":
                    template.Name = "初中作息";
                    AddPeriods(template, new[]
                    {
                        ("08:00", "08:45"), ("08:55", "09:40"), ("10:00", "10:45"), ("10:55", "11:40"),
                        ("14:00", "14:45"), ("14:55", "15:40"), ("15:50", "16:35"), ("16:45", "17:30")
                    });
                    break;
                case "senior":
                    template.Name = "高中作息";
                    AddPeriods(template, new[]
                    {
                        ("07:40", "08:25"), ("08:35", "09:20"), ("09:30", "10:15"), ("10:30", "11:15"),
                        ("11:25", "12:10"), ("14:00", "14:45"), ("14:55", "15:40"), ("15:50", "16:35"),
                        ("16:45", "17:30"), ("18:40", "19:25"), ("19:35", "20:20"), ("20:30", "21:15")
                    });
                    break;
                default:
                    template.Name = "自定义时间表";
                    template.Stage = "custom";
                    AddPeriods(template, new[]
                    {
                        ("08:00", "08:45"), ("08:55", "09:40"), ("10:00", "10:45"), ("10:55", "11:40"),
                        ("14:00", "14:45"), ("14:55", "15:40"), ("15:50", "16:35"), ("16:45", "17:30")
                    });
                    break;
            }

            template.Normalize();
            return template;
        }

        private static void AddPeriods(ScheduleTemplate template, (string start, string end)[] times)
        {
            for (int i = 0; i < times.Length; i++)
            {
                template.Periods.Add(new Period
                {
                    Index = i,
                    Label = "第" + (i + 1) + "节",
                    StartTime = TimeSpan.Parse(times[i].start),
                    EndTime = TimeSpan.Parse(times[i].end)
                });
            }
        }

        public static ScheduleStore CreateDefaultStore()
        {
            var template = CreateTemplate("junior");
            template.Name = "默认时间表";
            var store = new ScheduleStore
            {
                DefaultTemplateId = template.Id,
                Templates = new List<ScheduleTemplate> { template }
            };
            return store;
        }

        public static ScheduleTemplate BuildTemplateFromLessons(string name, IEnumerable<Lesson> lessons)
        {
            var template = new ScheduleTemplate
            {
                Name = name,
                Stage = "custom",
                Periods = new List<Period>()
            };

            var sorted = lessons.Where(l => !string.IsNullOrWhiteSpace(l.Subject)).OrderBy(l => l.StartTime).ToList();
            int index = 0;
            foreach (var lesson in sorted)
            {
                template.Periods.Add(new Period
                {
                    Index = index,
                    Label = "第" + (index + 1) + "节",
                    StartTime = lesson.StartTime,
                    EndTime = lesson.EndTime
                });
                index++;
            }

            if (template.Periods.Count == 0)
            {
                var fallback = CreateTemplate("custom");
                fallback.Name = name;
                return fallback;
            }

            return template;
        }
    }
}