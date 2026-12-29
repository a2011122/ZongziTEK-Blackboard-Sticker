using System;
using System.Collections.Generic;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class ClickDebouncer
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, DateTime> LastClicks = new Dictionary<string, DateTime>();

        public static bool TryEnter(string key, int cooldownMilliseconds = 800)
        {
            if (string.IsNullOrEmpty(key)) return true;
            DateTime now = DateTime.UtcNow;
            lock (Sync)
            {
                DateTime last;
                if (LastClicks.TryGetValue(key, out last) && (now - last).TotalMilliseconds < cooldownMilliseconds)
                {
                    return false;
                }
                LastClicks[key] = now;
                if (LastClicks.Count > 128)
                {
                    List<string> expired = new List<string>();
                    foreach (KeyValuePair<string, DateTime> pair in LastClicks)
                    {
                        if ((now - pair.Value).TotalSeconds > 60) expired.Add(pair.Key);
                    }
                    foreach (string item in expired) LastClicks.Remove(item);
                }
                return true;
            }
        }
    }
}