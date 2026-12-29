using System;
using System.Collections.Generic;

namespace ZongziTEK_Blackboard_Sticker.Models
{
    public class ToolAction
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "";
        public string Type { get; set; } = "app";
        public string Target { get; set; } = "";
        public string Arguments { get; set; } = "";
        public int DurationSeconds { get; set; } = 300;
    }

    public class TeacherProfile
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "";
        public List<ToolAction> Tools { get; set; } = new List<ToolAction>();
    }

    public class BuiltinLauncherItem
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Type { get; set; } = "";
        public string Target { get; set; } = "";
        public string Arguments { get; set; } = "";
        public int DurationSeconds { get; set; } = 300;
        public bool DefaultVisible { get; set; } = false;
    }

    public class TeachingStore
    {
        public List<TeacherProfile> Teachers { get; set; } = new List<TeacherProfile>();
        public Dictionary<string, string> SubjectTeacherIds { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, Dictionary<string, string>> DaySubjectTeacherIds { get; set; } = new Dictionary<string, Dictionary<string, string>>();
        public List<ToolAction> LauncherExtras { get; set; } = new List<ToolAction>();
        public List<ToolAction> AfterSchoolTools { get; set; } = new List<ToolAction>();
        public List<ToolAction> FallbackTools { get; set; } = new List<ToolAction>();
        public List<string> LauncherRemovedBuiltins { get; set; } = new List<string>();
        public List<string> LauncherAddedBuiltins { get; set; } = new List<string>();

        public void Normalize()
        {
            Teachers ??= new List<TeacherProfile>();
            SubjectTeacherIds ??= new Dictionary<string, string>();
            DaySubjectTeacherIds ??= new Dictionary<string, Dictionary<string, string>>();
            foreach (string key in new List<string>(DaySubjectTeacherIds.Keys))
            {
                if (DaySubjectTeacherIds[key] == null) DaySubjectTeacherIds[key] = new Dictionary<string, string>();
            }
            LauncherExtras ??= new List<ToolAction>();
            AfterSchoolTools ??= new List<ToolAction>();
            FallbackTools ??= new List<ToolAction>();
            LauncherRemovedBuiltins ??= new List<string>();
            LauncherAddedBuiltins ??= new List<string>();
            foreach (var teacher in Teachers)
            {
                teacher.Tools ??= new List<ToolAction>();
            }
        }
    }
}