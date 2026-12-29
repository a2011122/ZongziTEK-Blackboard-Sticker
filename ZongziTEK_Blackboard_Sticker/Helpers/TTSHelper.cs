using System;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Speech.Synthesis;
using System.Threading.Tasks;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class TTSHelper
    {
        public static void PlayText(string text)
        {
            string mode = MainWindow.Settings?.TimetableSettings?.SpeechMode;
            PlayText(text, mode);
        }

        public static void PlayText(string text, string modeOverride)
        {
            string mode = string.Equals(modeOverride, "local", StringComparison.OrdinalIgnoreCase) ? "local"
                : string.Equals(modeOverride, "iflytek", StringComparison.OrdinalIgnoreCase) ? "iflytek"
                : "online";
            Task.Run(async () =>
            {
                if (mode == "iflytek")
                {
                    if (TryIFlytekOffline(text)) return;
                    if (SysTTSPlayText(text)) return;
                    if (NetworkInterface.GetIsNetworkAvailable()) await EdgeTTSPlayText(text);
                    return;
                }
                if (mode == "local")
                {
                    if (SysTTSPlayText(text)) return;
                    if (TryIFlytekOffline(text)) return;
                    if (NetworkInterface.GetIsNetworkAvailable()) await EdgeTTSPlayText(text);
                    return;
                }
                if (NetworkInterface.GetIsNetworkAvailable())
                {
                    if (await EdgeTTSPlayText(text)) return;
                }
                if (SysTTSPlayText(text)) return;
                TryIFlytekOffline(text);
            });
        }

        private static bool TryIFlytekOffline(string text)
        {
            return IFlytekOfflineTts.IsAvailable(out _) && IFlytekOfflineTts.Speak(text);
        }

        private static async Task<bool> EdgeTTSPlayText(string text)
        {
            try
            {
                var voices = EdgeTtsVoiceHelper.GetVoices();
                int index = MainWindow.Settings.TimetableSettings.Voice;

                if (index < 0 || index >= voices.Count)
                {
                    throw new IndexOutOfRangeException($"语音序号 {index} 无效。");
                }

                await EdgeTtsClient.PlayTextAsync(text, voices[index]);
                return true;
            }
            catch (Exception ex)
            {
                LogHelper.WriteLogToFile("在线语音播放失败：" + ex.Message, LogHelper.LogType.Error);
                return false;
            }
        }

        private static bool SysTTSPlayText(string text)
        {
            try
            {
                using (var synthesizer = new SpeechSynthesizer())
                {
                    synthesizer.Volume = 100;
                    string selectedName = MainWindow.Settings?.TimetableSettings?.LocalVoice;
                    if (!string.IsNullOrWhiteSpace(selectedName))
                    {
                        bool found = false;
                        foreach (InstalledVoice voice in synthesizer.GetInstalledVoices())
                        {
                            if (voice.Enabled && string.Equals(voice.VoiceInfo.Name, selectedName, StringComparison.OrdinalIgnoreCase))
                            {
                                synthesizer.SelectVoice(voice.VoiceInfo.Name);
                                found = true;
                                break;
                            }
                        }
                        if (!found)
                        {
                            LogHelper.WriteLogToFile("所选本地语音不可用，改用系统默认语音：" + selectedName, LogHelper.LogType.Error);
                        }
                    }
                    if (string.IsNullOrWhiteSpace(selectedName))
                    {
                        try { synthesizer.SelectVoiceByHints(VoiceGender.Female, VoiceAge.Adult, 0, new CultureInfo("zh-CN")); }
                        catch { }
                    }
                    synthesizer.Speak(text);
                    return true;
                }
            }
            catch (Exception ex)
            {
                LogHelper.WriteLogToFile("本地语音播放失败：" + ex.Message, LogHelper.LogType.Error);
                return false;
            }
        }
    }
}
