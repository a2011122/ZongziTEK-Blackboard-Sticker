using System;
using System.Collections.Generic;
using System.Linq;

namespace ZongziTEK_Blackboard_Sticker.Models
{
    public class Period
    {
        public int Index { get; set; }
        public string Label { get; set; } = "";
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
    }

    public class ScheduleTemplate
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "";
        public string Stage { get; set; } = "custom";
        public List<Period> Periods { get; set; } = new List<Period>();

        public ScheduleTemplate Clone()
        {
            return new ScheduleTemplate
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = Name,
                Stage = Stage,
                Periods = Periods.Select(p => new Period
                {
                    Index = p.Index,
                    Label = p.Label,
                    StartTime = p.StartTime,
                    EndTime = p.EndTime
                }).ToList()
            };
        }

        public void Normalize()
        {
            if (Periods == null) Periods = new List<Period>();
            for (int i = 0; i < Periods.Count; i++)
            {
                Periods[i].Index = i;
                if (string.IsNullOrWhiteSpace(Periods[i].Label)) Periods[i].Label = "第" + (i + 1) + "节";
            }
        }
    }

    public class ScheduleStore
    {
        public string DefaultTemplateId { get; set; } = "";
        public List<ScheduleTemplate> Templates { get; set; } = new List<ScheduleTemplate>();

        public ScheduleTemplate GetTemplate(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return Templates.FirstOrDefault(t => t.Id == id);
        }

        public ScheduleTemplate GetDefaultTemplate()
        {
            var template = GetTemplate(DefaultTemplateId);
            if (template == null && Templates.Count > 0)
            {
                template = Templates[0];
                DefaultTemplateId = template.Id;
            }
            return template;
        }

        public void Normalize()
        {
            if (Templates == null) Templates = new List<ScheduleTemplate>();
            foreach (var template in Templates) template.Normalize();
            if (GetTemplate(DefaultTemplateId) == null && Templates.Count > 0) DefaultTemplateId = Templates[0].Id;
        }
    }
}