using System;
using System.Collections.Generic;
using System.Linq;
using System.Speech.Synthesis;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using ZongziTEK_Blackboard_Sticker.Helpers;
using ZongziTEK_Blackboard_Sticker.Models;

namespace ZongziTEK_Blackboard_Sticker.Pages.SettingsPages.TimetableSettingsPages
{
    public partial class TimetableSpeechSettingsPage : Page
    {
        public TimetableSpeechSettingsPage()
        {
            InitializeComponent();

            DataContext = MainWindow.Settings.TimetableSettings;

            if (!MainWindow.Settings.TimetableSettings.IsTimetableEnabled)
            {
                ScrollViewerRoot.Visibility = Visibility.Collapsed;
                LabelTimetableDisabledHint.Visibility = Visibility.Visible;
            }

            LoadSpeechModeItems();
            LoadOnlineVoices();
            LoadLocalVoices();
            LoadIFlytekStatus();
            isLoaded = true;
        }

        private List<VoiceItem> voiceItems = new List<VoiceItem>();
        private List<LocalVoiceItem> localVoiceItems = new List<LocalVoiceItem>();
        private bool isLoaded = false;

        private void LoadSpeechModeItems()
        {
            ComboBoxSpeechMode.Items.Clear();
            ComboBoxItem online = new ComboBoxItem
            {
                Content = "在线语音（失败时自动切换本地）",
                Tag = "online"
            };
            ComboBoxItem local = new ComboBoxItem
            {
                Content = "本地语音（失败时自动切换在线）",
                Tag = "local"
            };
            ComboBoxItem iflytek = new ComboBoxItem
            {
                Content = "讯飞离线（使用旧版资源，失败时自动切换）",
                Tag = "iflytek"
            };
            ComboBoxSpeechMode.Items.Add(online);
            ComboBoxSpeechMode.Items.Add(local);
            ComboBoxSpeechMode.Items.Add(iflytek);
            string configured = MainWindow.Settings.TimetableSettings.SpeechMode;
            ComboBoxSpeechMode.SelectedItem = configured == "local" ? local : configured == "iflytek" ? iflytek : online;
        }

        private void LoadIFlytekStatus()
        {
            bool ready = IFlytekOfflineTts.IsAvailable(out string status);
            TextBlockIFlytekStatus.Text = status;
            TextBlockIFlytekHint.Text = "把旧版讯飞 Windows 离线语音 SDK 的 bin 内容放入：" + IFlytekOfflineTts.FolderPath +
                "\\（需包含 msc_x64.dll、res\\tts\\common.jet、res\\tts\\xiaoyan.jet；若 SDK 里是 bin 子目录，直接把 bin 里的内容放进来即可），并在该目录新建 appid.txt 填写与资源包对应的 AppId。";
            ButtonPreviewIFlytekVoice.IsEnabled = ready;
        }

        private void LoadOnlineVoices()
        {
            var voices = EdgeTtsVoiceHelper.GetVoices();
            foreach (EdgeTtsVoice voice in voices)
            {
                if (voice.Locale.Contains("zh"))
                {
                    voiceItems.Add(new VoiceItem() { Voice = voice, Index = voices.IndexOf(voice) });
                }
            }

            foreach (var voiceItem in voiceItems)
            {
                ComboBoxItem item = new()
                {
                    Content = voiceItem.Voice.FriendlyName
                };
                ComboBoxVoice.Items.Add(item);
                if (voiceItem.Index == MainWindow.Settings.TimetableSettings.Voice)
                {
                    ComboBoxVoice.SelectedItem = item;
                }
            }
            if (ComboBoxVoice.SelectedItem == null && ComboBoxVoice.Items.Count > 0)
            {
                ComboBoxVoice.SelectedIndex = 0;
            }
        }

        private void LoadLocalVoices()
        {
            localVoiceItems.Clear();
            localVoiceItems.Add(new LocalVoiceItem { Name = "", Display = "系统默认（自动选择中文女声）" });
            try
            {
                using (var synthesizer = new SpeechSynthesizer())
                {
                    foreach (InstalledVoice voice in synthesizer.GetInstalledVoices())
                    {
                        if (!voice.Enabled) continue;
                        localVoiceItems.Add(new LocalVoiceItem
                        {
                            Name = voice.VoiceInfo.Name,
                            Display = voice.VoiceInfo.Name + "（" + voice.VoiceInfo.Culture + "）"
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.WriteLogToFile("读取本地语音列表失败：" + ex.Message, LogHelper.LogType.Error);
            }

            ComboBoxLocalVoice.Items.Clear();
            string selectedName = MainWindow.Settings.TimetableSettings.LocalVoice ?? "";
            foreach (var voiceItem in localVoiceItems)
            {
                ComboBoxItem item = new()
                {
                    Content = voiceItem.Display,
                    Tag = voiceItem.Name
                };
                ComboBoxLocalVoice.Items.Add(item);
                if (string.Equals(voiceItem.Name, selectedName, StringComparison.OrdinalIgnoreCase))
                {
                    ComboBoxLocalVoice.SelectedItem = item;
                }
            }
            if (ComboBoxLocalVoice.SelectedItem == null && ComboBoxLocalVoice.Items.Count > 0)
            {
                ComboBoxLocalVoice.SelectedIndex = 0;
            }
            if (localVoiceItems.Count <= 1)
            {
                TextBlockLocalVoiceHint.Text = "系统未检测到可用的本地语音包，本地语音不可用时会自动尝试在线语音。";
            }
        }

        private void CheckBox_Checked(object sender, RoutedEventArgs e)
        {
            MainWindow.SaveSettings();
        }

        private class VoiceItem
        {
            public EdgeTtsVoice Voice { get; set; }
            public int Index { get; set; }
        }

        private class LocalVoiceItem
        {
            public string Name { get; set; }
            public string Display { get; set; }
        }

        private void ComboBoxSpeechMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!isLoaded) return;
            string mode = (ComboBoxSpeechMode.SelectedItem as ComboBoxItem)?.Tag as string ?? "online";
            if (mode != "local" && mode != "iflytek") mode = "online";
            MainWindow.Settings.TimetableSettings.SpeechMode = mode;
            MainWindow.SaveSettings();
        }

        private void ComboBoxVoice_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!isLoaded) return;
            if (ComboBoxVoice.SelectedIndex < 0 || ComboBoxVoice.SelectedIndex >= voiceItems.Count) return;
            MainWindow.Settings.TimetableSettings.Voice = voiceItems[ComboBoxVoice.SelectedIndex].Index;
            MainWindow.SaveSettings();
        }

        private void ComboBoxLocalVoice_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!isLoaded) return;
            string name = (ComboBoxLocalVoice.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            MainWindow.Settings.TimetableSettings.LocalVoice = name;
            MainWindow.SaveSettings();
        }

        private void ButtonResetVoice_Click(object sender, RoutedEventArgs e)
        {
            foreach (ComboBoxItem item in ComboBoxVoice.Items)
            {
                if (item.Content.ToString().ToLower().Contains("xiaoxiao"))
                {
                    ComboBoxVoice.SelectedItem = item;
                    break;
                }
            }
        }

        private void ButtonResetLocalVoice_Click(object sender, RoutedEventArgs e)
        {
            if (ComboBoxLocalVoice.Items.Count > 0)
            {
                ComboBoxLocalVoice.SelectedIndex = 0;
            }
            MainWindow.Settings.TimetableSettings.LocalVoice = "";
            MainWindow.SaveSettings();
        }

        private void ButtonPreviewVoice_Click(object sender, RoutedEventArgs e)
        {
            TTSHelper.PlayText("试听语音。距上课还有3分钟。准备上课，自习课即将开始。下课。下一节是自习课。", "online");
        }

        private void ButtonPreviewLocalVoice_Click(object sender, RoutedEventArgs e)
        {
            TTSHelper.PlayText("试听语音。距上课还有3分钟。准备上课，自习课即将开始。下课。下一节是自习课。", "local");
        }

        private void ButtonPreviewIFlytekVoice_Click(object sender, RoutedEventArgs e)
        {
            if (!IFlytekOfflineTts.IsAvailable(out _)) return;
            Task.Run(() => IFlytekOfflineTts.Speak("试听语音。距上课还有3分钟。准备上课，自习课即将开始。下课。下一节是自习课。"));
        }
    }
}