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

    public class TeachingStore
    {
        public List<TeacherProfile> Teachers { get; set; } = new List<TeacherProfile>();
        public Dictionary<string, string> SubjectTeacherIds { get; set; } = new Dictionary<string, string>();
        public List<ToolAction> LauncherExtras { get; set; } = new List<ToolAction>();

        public void Normalize()
        {
            Teachers ??= new List<TeacherProfile>();
            SubjectTeacherIds ??= new Dictionary<string, string>();
            LauncherExtras ??= new List<ToolAction>();
            foreach (var teacher in Teachers)
            {
                teacher.Tools ??= new List<ToolAction>();
            }
        }
    }
}