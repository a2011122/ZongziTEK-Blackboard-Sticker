using System.Diagnostics;

namespace ZongziTEK_Blackboard_Sticker.Fork
{
    public static class ForkUtils
    {
        public const string ForkRepositoryUrl = "https://github.com/a2011122/ZongziTEK-Blackboard-Sticker";
        public const string UpstreamRepositoryUrl = "https://github.com/STBBRD/ZongziTEK-Blackboard-Sticker";
        public const bool IsAutoUpdateEnabled = false;

        public static void OpenForkRepository()
        {
            try { Process.Start(ForkRepositoryUrl); } catch { }
        }

        public static void OpenUpstreamRepository()
        {
            try { Process.Start(UpstreamRepositoryUrl); } catch { }
        }
    }
}