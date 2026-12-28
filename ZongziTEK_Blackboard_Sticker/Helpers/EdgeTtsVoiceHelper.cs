using Newtonsoft.Json;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ZongziTEK_Blackboard_Sticker.Models;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    internal static class EdgeTtsVoiceHelper
    {
        private const string VoiceListResource = "ZongziTEK_Blackboard_Sticker.Resources.EdgeTts.VoiceList.json";

        private static List<EdgeTtsVoice> voices;

        public static List<EdgeTtsVoice> GetVoices()
        {
            if (voices != null)
            {
                return voices;
            }

            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(VoiceListResource))
            using (var reader = new StreamReader(stream))
            {
                voices = JsonConvert.DeserializeObject<List<EdgeTtsVoice>>(reader.ReadToEnd());
            }

            return voices;
        }
    }
}
