using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ZongziTEK_Blackboard_Sticker.Helpers;
using ZongziTEK_Blackboard_Sticker.Models;
using MessageBox = iNKORE.UI.WPF.Modern.Controls.MessageBox;

namespace ZongziTEK_Blackboard_Sticker.Pages.SettingsPages
{
    public partial class LockScreenSettingsPage : Page
    {
        private class DriveItem
        {
            public string Display { get; set; } = "";
            public string Root { get; set; } = "";
        }

        private class UsbKeyView
        {
            public string Id { get; set; } = "";
            public string Display { get; set; } = "";
        }

        private class SerialPortItem
        {
            public string Display { get; set; } = "";
            public string Port { get; set; } = "";
        }

        private bool initializing = true;
        private bool uiaProbeRunning = false;
        private bool? uiaSelfTestPassed = null;

        public LockScreenSettingsPage()
        {
            InitializeComponent();
            LoadConfigIntoUi();
            initializing = false;
            ListBoxSections.SelectedIndex = 0;
            Loaded += LockScreenSettingsPage_Loaded;
        }

        private void ListBoxSections_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ListBoxSections == null) return;
            StackPanel[] panels = new StackPanel[]
            {
                SectionOverview, SectionPassword, SectionKeyboard, SectionTotp, SectionRecovery,
                SectionQr, SectionFingerprint, SectionUsb, SectionSerial, SectionProtection
            };
            int selected = ListBoxSections.SelectedIndex;
            for (int i = 0; i < panels.Length; i++)
            {
                if (panels[i] == null) continue;
                panels[i].Visibility = i == selected ? Visibility.Visible : Visibility.Collapsed;
            }
            if (ScrollViewerSection != null)
            {
                ScrollViewerSection.ScrollToTop();
                ScrollViewerSection.ScrollToLeftEnd();
            }
        }

        private void LoadConfigIntoUi()
        {
            LockConfig config = LockScreenHelper.Load();
            ToggleQrOtp.IsOn = config.QrOtpEnabled;
            ToggleFingerprint.IsOn = config.FingerprintEnabled;
            ToggleAutoLockExam.IsOn = config.AutoLockOnExam;
            ToggleUsbBindDisk.IsOn = config.UsbBindDisk;
            ToggleUsbBindDirectory.IsOn = config.UsbBindDirectory;
            ToggleSerialKey.IsOn = config.SerialKeyEnabled;
            ToggleBlockWinL.IsOn = config.BlockWinL;
            ToggleBlockTaskManager.IsOn = config.BlockTaskManager;
            ToggleUIAccess.IsOn = config.UseUIAccess;
            TextBoxQrSeconds.Text = config.QrOtpSeconds.ToString();
            TextBlockFingerprintStatus.Text = config.FingerprintEnabled
                ? (FingerprintHelper.IsAvailable() ? "当前设备检测到指纹传感器，将使用 Windows 已录入的指纹。" : "当前设备未检测到可用指纹传感器，开启后锁屏会隐藏指纹入口。")
                : "指纹解锁已关闭。";
            TextBlockStatus.Text = BuildStatusText();
            LoadKeyboardUi(config);
            UpdateUIAccessStatusFromAvailability();
            RefreshAdminStatus();
            RefreshTotpList();
            RefreshDrives();
            RefreshUsbKeyList();
            RefreshSerialPorts();
            RefreshRecoveryInfo();
        }

        private string BuildStatusText()
        {
            LockConfig config = LockScreenHelper.Load();
            string ui;
            if (!config.UseUIAccess) ui = "锁屏 UIAccess 已关闭";
            else if (UIAccessHelper.IsCurrentProcessUIAccess()) ui = "当前进程带 UIAccess";
            else if (uiaSelfTestPassed == true) ui = "锁屏 UIAccess 已验证通过";
            else if (uiaSelfTestPassed == false) ui = "锁屏 UIAccess 自检未通过";
            else ui = "锁屏 UIAccess 待检查（启动锁屏时自动启用）";
            string active = LockScreenHelper.IsLockScreenActive() ? "锁屏运行中" : "锁屏未运行";
            string method = LockScreenHelper.HasConfiguredUnlockMethod(config) ? "已设置解锁方式" : "尚未设置解锁方式（不会显示锁屏）";
            return ui + "；" + active + "；" + method;
        }

        private void RefreshAdminStatus()
        {
            if (TextBlockAdminStatus == null) return;
            bool admin = AdminHelper.IsAdministrator();
            bool uac = AdminHelper.IsUacEnabled();
            bool autoStart = AdminHelper.IsAutoStartEnabled("ZongziTEK_Blackboard_Sticker");
            TextBlockAdminStatus.Text = admin ? "当前权限：管理员（应用启动时会自动请求管理员权限）" : "当前权限：普通权限（应用启动时会尝试自动以管理员权限重新启动）";
            TextBlockUacStatus.Text = uac ? "UAC：已开启（如需开机无提示自动以管理员运行，请按下方步骤关闭 UAC）" : "UAC：已关闭（应用启动和开机自启可直接以管理员权限运行）";
            TextBlockAdminAutoStartStatus.Text = autoStart ? "开机自启：已开启" : "开机自启：未开启";
            if (ButtonToggleAdminAutoStart != null)
            {
                ButtonToggleAdminAutoStart.Content = autoStart ? "关闭管理员开机自启" : "开启管理员开机自启";
            }
        }

        private void ButtonRestartAsAdmin_Click(object sender, RoutedEventArgs e)
        {
            if (AdminHelper.IsAdministrator())
            {
                MessageBox.Show("当前已经以管理员身份运行", "管理员权限");
                return;
            }
            if (AdminHelper.StartElevatedForRestart())
            {
                Application.Current.Shutdown();
            }
            else
            {
                MessageBox.Show("未能以管理员身份启动，可能取消了 UAC 确认", "管理员权限");
            }
        }

        private void ButtonOpenUacSettings_Click(object sender, RoutedEventArgs e)
        {
            if (!AdminHelper.OpenUacSettings())
            {
                MessageBox.Show("无法打开 UAC 设置窗口，请手动在系统设置中搜索“用户账户控制”", "UAC 设置");
            }
        }

        private void ButtonToggleAdminAutoStart_Click(object sender, RoutedEventArgs e)
        {
            string taskName = "ZongziTEK_Blackboard_Sticker";
            bool enabled = AdminHelper.IsAutoStartEnabled(taskName);
            if (enabled)
            {
                MainWindow.StartAutomaticallyDel(taskName);
                RefreshAdminStatus();
                return;
            }
            if (!AdminHelper.IsAdministrator())
            {
                MessageBox.Show("请先点击“以管理员身份重启”，再开启管理员开机自启", "开机自启");
                return;
            }
            bool ok = AdminHelper.EnableAutoStartTask(taskName);
            if (ok)
            {
                try
                {
                    string shortcutPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), taskName + ".lnk");
                    if (File.Exists(shortcutPath)) File.Delete(shortcutPath);
                }
                catch { }
            }
            else
            {
                MessageBox.Show("创建管理员开机自启任务失败，请确认当前以管理员身份运行", "开机自启");
            }
            RefreshAdminStatus();
        }

        private void UpdateUIAccessStatusFromAvailability()
        {
            if (TextBlockUIAccessStatus == null || TextBlockUIAccessDetail == null) return;
            LockConfig config = LockScreenHelper.Load();
            if (!config.UseUIAccess)
            {
                TextBlockUIAccessStatus.Text = "锁屏 UIAccess：已关闭";
                TextBlockUIAccessDetail.Text = "打开下方开关后会启用独立 UIAccess 锁屏进程。";
                return;
            }
            string detail;
            bool available = UIAccessHelper.HasSystemUIAccessTokenSource(out detail);
            TextBlockUIAccessStatus.Text = available ? "锁屏 UIAccess：已就绪（正在验证）" : "锁屏 UIAccess：未就绪";
            TextBlockUIAccessDetail.Text = detail;
        }

        private async void LockScreenSettingsPage_Loaded(object sender, RoutedEventArgs e)
        {
            RefreshKeyboardPreview();
            if (ToggleUIAccess.IsOn) await RunUIAccessSelfTestAsync();
            else UpdateUIAccessStatusFromAvailability();
        }

        private void LoadKeyboardUi(LockConfig config)
        {
            if (ComboBoxKeyboardSizeMode == null) return;
            string mode = LockScreenKeyboardLayout.NormalizeMode(config.KeyboardSizeMode);
            foreach (ComboBoxItem item in ComboBoxKeyboardSizeMode.Items)
            {
                if (string.Equals(item.Tag as string, mode, StringComparison.OrdinalIgnoreCase))
                {
                    ComboBoxKeyboardSizeMode.SelectedItem = item;
                    break;
                }
            }
            if (ComboBoxKeyboardSizeMode.SelectedItem == null) ComboBoxKeyboardSizeMode.SelectedIndex = 0;
            if (SliderKeyboardWidth != null) SliderKeyboardWidth.Value = Math.Max(SliderKeyboardWidth.Minimum, Math.Min(SliderKeyboardWidth.Maximum, config.KeyboardWidth));
            if (SliderKeyboardHeight != null) SliderKeyboardHeight.Value = Math.Max(SliderKeyboardHeight.Minimum, Math.Min(SliderKeyboardHeight.Maximum, config.KeyboardHeight));
            if (PanelKeyboardCustom != null) PanelKeyboardCustom.Visibility = mode == LockScreenKeyboardLayout.ModeCustom ? Visibility.Visible : Visibility.Collapsed;
            UpdateKeyboardSizeLabels();
            RefreshKeyboardPreview();
        }

        private void UpdateKeyboardSizeLabels()
        {
            if (TextBlockKeyboardWidth == null || TextBlockKeyboardHeight == null) return;
            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            TextBlockKeyboardWidth.Text = SliderKeyboardWidth.Value.ToString("0") + "（约 " + LockScreenKeyboardLayout.DipToCm(SliderKeyboardWidth.Value, dpi).ToString("0.0") + " 厘米）";
            TextBlockKeyboardHeight.Text = SliderKeyboardHeight.Value.ToString("0") + "（约 " + LockScreenKeyboardLayout.DipToCm(SliderKeyboardHeight.Value, dpi).ToString("0.0") + " 厘米）";
        }

        private LockConfig BuildKeyboardPreviewConfig()
        {
            LockConfig config = LockScreenHelper.Load();
            string mode = (ComboBoxKeyboardSizeMode?.SelectedItem as ComboBoxItem)?.Tag as string ?? LockScreenKeyboardLayout.ModeDefault;
            config.KeyboardSizeMode = LockScreenKeyboardLayout.NormalizeMode(mode);
            if (SliderKeyboardWidth != null) config.KeyboardWidth = SliderKeyboardWidth.Value;
            if (SliderKeyboardHeight != null) config.KeyboardHeight = SliderKeyboardHeight.Value;
            return config;
        }

        private void RefreshKeyboardPreview()
        {
            if (PreviewKeyboardGrid == null || TextBlockKeyboardPreviewInfo == null) return;
            LockConfig config = BuildKeyboardPreviewConfig();
            string layout = config.PinConfigured && config.PinUsesLetters
                ? LockScreenKeyboardLayout.LayoutLetters
                : LockScreenKeyboardLayout.LayoutNumeric;
            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            double screenWidth = SystemParameters.WorkArea.Width;
            double screenHeight = SystemParameters.WorkArea.Height;
            Size size = LockScreenKeyboardLayout.ComputeSize(screenWidth, screenHeight, dpi, config, layout);
            PreviewKeyboardGrid.Width = size.Width;
            PreviewKeyboardGrid.Height = size.Height;
            BuildPreviewKeyboard(layout, config.PinConfigured && config.PinUsesLetters, config.PinConfigured && config.PinUsesSymbols);
            double widthCm = LockScreenKeyboardLayout.DipToCm(size.Width, dpi);
            double heightCm = LockScreenKeyboardLayout.DipToCm(size.Height, dpi);
            string layoutName = layout == LockScreenKeyboardLayout.LayoutLetters ? "字母" : "数字";
            TextBlockKeyboardPreviewInfo.Text = layoutName + "键盘预览 · 约 " + widthCm.ToString("0.0") + " × " + heightCm.ToString("0.0") + " 厘米（" + size.Width.ToString("0") + " × " + size.Height.ToString("0") + "）";
        }

        private void BuildPreviewKeyboard(string layout, bool hasLetters, bool hasSymbols)
        {
            PreviewKeyboardGrid.Children.Clear();
            PreviewKeyboardGrid.RowDefinitions.Clear();
            PreviewKeyboardGrid.ColumnDefinitions.Clear();
            int columns = layout == LockScreenKeyboardLayout.LayoutNumeric ? 4 : 10;
            for (int i = 0; i < columns; i++) PreviewKeyboardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < 4; i++) PreviewKeyboardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            if (layout == LockScreenKeyboardLayout.LayoutNumeric)
            {
                AddPreviewKey("1", 0, 0, 1, columns);
                AddPreviewKey("2", 0, 1, 1, columns);
                AddPreviewKey("3", 0, 2, 1, columns);
                AddPreviewKey("⌫", 0, 3, 1, columns);
                AddPreviewKey("4", 1, 0, 1, columns);
                AddPreviewKey("5", 1, 1, 1, columns);
                AddPreviewKey("6", 1, 2, 1, columns);
                AddPreviewKey("清空", 1, 3, 1, columns);
                AddPreviewKey("7", 2, 0, 1, columns);
                AddPreviewKey("8", 2, 1, 1, columns);
                AddPreviewKey("9", 2, 2, 1, columns);
                if (hasLetters)
                {
                    AddPreviewKey("ABC", 2, 3, 1, columns);
                    AddPreviewKey("#+=", 3, 0, 1, columns);
                    AddPreviewKey("0", 3, 1, 1, columns);
                    AddPreviewKey("解锁", 3, 2, 2, columns);
                }
                else if (hasSymbols)
                {
                    AddPreviewKey("#+=", 2, 3, 1, columns);
                    AddPreviewKey("0", 3, 0, 2, columns);
                    AddPreviewKey("解锁", 3, 2, 2, columns);
                }
                else
                {
                    AddPreviewKey("0", 3, 0, 2, columns);
                    AddPreviewKey("解锁", 3, 2, 2, columns);
                }
            }
            else
            {
                string[] row0 = { "q", "w", "e", "r", "t", "y", "u", "i", "o", "p" };
                for (int i = 0; i < row0.Length; i++) AddPreviewKey(row0[i], 0, i, 1, columns);
                string[] row1 = { "a", "s", "d", "f", "g", "h", "j", "k", "l" };
                for (int i = 0; i < row1.Length; i++) AddPreviewKey(row1[i], 1, i, 1, columns);
                AddPreviewKey("⌫", 1, 9, 1, columns);
                string[] row2 = { "z", "x", "c", "v", "b", "n", "m" };
                for (int i = 0; i < row2.Length; i++) AddPreviewKey(row2[i], 2, i, 1, columns);
                AddPreviewKey("123", 2, 7, 1, columns);
                AddPreviewKey("#+=", 2, 8, 1, columns);
                AddPreviewKey("清空", 2, 9, 1, columns);
                AddPreviewKey("解锁", 3, 0, 10, columns);
            }
        }

        private void AddPreviewKey(string text, int row, int column, int columnSpan, int totalColumns)
        {
            Border key = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x23, 0x2C, 0x3A)),
                CornerRadius = new CornerRadius(10),
                Margin = new Thickness(3)
            };
            key.Child = new TextBlock
            {
                Text = text,
                Foreground = Brushes.White,
                FontSize = totalColumns <= 4 ? 54 : 42,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(key, row);
            Grid.SetColumn(key, column);
            if (columnSpan > 1) Grid.SetColumnSpan(key, columnSpan);
            PreviewKeyboardGrid.Children.Add(key);
        }

        private void ComboBoxKeyboardSizeMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (initializing || ComboBoxKeyboardSizeMode == null) return;
            string mode = (ComboBoxKeyboardSizeMode.SelectedItem as ComboBoxItem)?.Tag as string ?? LockScreenKeyboardLayout.ModeDefault;
            if (PanelKeyboardCustom != null) PanelKeyboardCustom.Visibility = mode == LockScreenKeyboardLayout.ModeCustom ? Visibility.Visible : Visibility.Collapsed;
            PatchConfig(c => c.KeyboardSizeMode = LockScreenKeyboardLayout.NormalizeMode(mode));
            RefreshKeyboardPreview();
        }

        private void SliderKeyboardSize_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (initializing) return;
            UpdateKeyboardSizeLabels();
            if (TextBlockKeyboardMessage != null)
            {
                TextBlockKeyboardMessage.Foreground = Brushes.IndianRed;
                TextBlockKeyboardMessage.Text = "修改后点击“保存自定义尺寸”生效";
            }
            RefreshKeyboardPreview();
        }

        private void ButtonSaveKeyboardSettings_Click(object sender, RoutedEventArgs e)
        {
            string mode = (ComboBoxKeyboardSizeMode.SelectedItem as ComboBoxItem)?.Tag as string ?? LockScreenKeyboardLayout.ModeDefault;
            double width = SliderKeyboardWidth.Value;
            double height = SliderKeyboardHeight.Value;
            PatchConfig(c =>
            {
                c.KeyboardSizeMode = LockScreenKeyboardLayout.NormalizeMode(mode);
                c.KeyboardWidth = width;
                c.KeyboardHeight = height;
            });
            if (TextBlockKeyboardMessage != null)
            {
                TextBlockKeyboardMessage.Foreground = Brushes.SeaGreen;
                TextBlockKeyboardMessage.Text = "键盘尺寸已保存，下次打开锁屏生效";
            }
            RefreshKeyboardPreview();
        }

        private async void ButtonCheckUIAccess_Click(object sender, RoutedEventArgs e)
        {
            if (!ToggleUIAccess.IsOn)
            {
                ToggleUIAccess.IsOn = true;
                PatchConfig(c => c.UseUIAccess = true);
            }
            await RunUIAccessSelfTestAsync();
        }

        private async Task RunUIAccessSelfTestAsync()
        {
            if (ButtonCheckUIAccess == null || TextBlockUIAccessStatus == null || TextBlockUIAccessDetail == null) return;
            if (uiaProbeRunning) return;
            uiaProbeRunning = true;
            ButtonCheckUIAccess.IsEnabled = false;
            TextBlockUIAccessStatus.Text = "锁屏 UIAccess：正在检查…";
            TextBlockUIAccessDetail.Text = "正在实际启动一个 UIAccess 测试子进程进行验证，请稍候";
            UIAccessHelper.UIAccessSelfTestResult result = await Task.Run(() => UIAccessHelper.RunSelfTest());
            uiaProbeRunning = false;
            uiaSelfTestPassed = result.Success;
            ButtonCheckUIAccess.IsEnabled = true;
            if (ToggleUIAccess.IsOn)
            {
                if (result.Success)
                {
                    TextBlockUIAccessStatus.Text = "锁屏 UIAccess：已启用并验证通过";
                    TextBlockUIAccessDetail.Text = result.Detail + "；锁屏将自动使用 UIAccess 独立进程。";
                }
                else
                {
                    TextBlockUIAccessStatus.Text = "锁屏 UIAccess：验证未通过";
                    TextBlockUIAccessDetail.Text = result.Detail + "；请确认 C:\\Windows\\System32\\osk.exe 可以启动，或以管理员身份运行本程序后点击“检查并启用 UIAccess”重试。";
                }
            }
            else
            {
                UpdateUIAccessStatusFromAvailability();
            }
            TextBlockStatus.Text = BuildStatusText();
        }

        private void RefreshTotpList()
        {
            LockConfig config = LockScreenHelper.Load();
            ListBoxTotp.ItemsSource = config.TotpSecrets.Select(x => x.Id).ToList();
        }

        private void RefreshDrives()
        {
            List<DriveItem> items = new List<DriveItem>();
            try
            {
                foreach (DriveInfo drive in DriveInfo.GetDrives())
                {
                    if (drive.DriveType != DriveType.Removable || !drive.IsReady) continue;
                    string label = "";
                    try { label = drive.VolumeLabel; } catch { }
                    string display = drive.Name + (string.IsNullOrWhiteSpace(label) ? "" : " (" + label + ")");
                    items.Add(new DriveItem { Display = display, Root = drive.RootDirectory.FullName });
                }
            }
            catch { }
            ComboBoxDrives.ItemsSource = items;
            ComboBoxDrives.DisplayMemberPath = "Display";
            ComboBoxDrives.SelectedValuePath = "Root";
            if (items.Count > 0) ComboBoxDrives.SelectedIndex = 0;
        }

        private void RefreshUsbKeyList()
        {
            LockConfig config = LockScreenHelper.Load();
            List<UsbKeyView> views = new List<UsbKeyView>();
            foreach (UsbKeyEntry entry in config.UsbKeys)
            {
                string diskText = entry.BoundDisk
                    ? (string.IsNullOrWhiteSpace(entry.DiskModel) ? "磁盘绑定" : "已绑定 " + entry.DiskModel)
                    : "未绑定磁盘";
                views.Add(new UsbKeyView
                {
                    Id = entry.Id,
                    Display = entry.Id + "  ·  " + diskText + "  ·  目录哈希 " + (string.IsNullOrEmpty(entry.DirectoryHash) ? "无" : "已记录")
                });
            }
            ListBoxUsbKeys.ItemsSource = views;
            if (TextBlockUsbRevokedInfo != null)
            {
                TextBlockUsbRevokedInfo.Text = "已吊销：" + config.RevokedUsbKeyIds.Count;
            }
        }

        private void RefreshSerialPorts()
        {
            LockConfig config = LockScreenHelper.Load();
            List<SerialPortItem> items = new List<SerialPortItem>
            {
                new SerialPortItem { Display = "自动扫描全部串口", Port = "" }
            };
            string[] ports;
            try { ports = SerialKeyHelper.GetAvailablePorts(); }
            catch { ports = Array.Empty<string>(); }
            foreach (string port in ports)
            {
                items.Add(new SerialPortItem { Display = port + "（串口设备）", Port = port });
            }
            ComboBoxSerialPorts.ItemsSource = items;
            ComboBoxSerialPorts.DisplayMemberPath = "Display";
            ComboBoxSerialPorts.SelectedValuePath = "Port";
            SerialPortItem selected = items.FirstOrDefault(x => string.Equals(x.Port, config.SerialPortName ?? "", StringComparison.OrdinalIgnoreCase));
            ComboBoxSerialPorts.SelectedItem = selected ?? items[0];

            int[] baudRates = { 9600, 19200, 38400, 57600, 115200, 230400, 460800, 921600 };
            ComboBoxSerialBaud.ItemsSource = baudRates;
            if (baudRates.Contains(config.SerialBaudRate)) ComboBoxSerialBaud.SelectedItem = config.SerialBaudRate;
            else ComboBoxSerialBaud.SelectedItem = 115200;

            string detected = ports.Length == 0 ? "无" : string.Join(", ", ports);
            TextBlockSerialStatus.Text = "协议：" + config.SerialProtocol + "；当前检测到串口：" + detected + "；已绑定串口密钥：" + config.SerialKeys.Count + " 个（预留接口，接入主控板固件后生效）";
        }

        private void ButtonRefreshSerial_Click(object sender, RoutedEventArgs e)
        {
            RefreshSerialPorts();
        }

        private void ButtonSaveSerial_Click(object sender, RoutedEventArgs e)
        {
            SerialPortItem item = ComboBoxSerialPorts.SelectedItem as SerialPortItem;
            string port = item != null ? item.Port : "";
            int baud = ComboBoxSerialBaud.SelectedItem is int value ? value : 115200;
            PatchConfig(c =>
            {
                c.SerialPortName = port;
                c.SerialBaudRate = baud;
                c.SerialProtocol = "zsk-text-v1";
            });
            RefreshSerialPorts();
            TextBlockSerialStatus.Text = "串口设置已保存；" + TextBlockSerialStatus.Text;
        }

        private void RefreshRecoveryInfo()
        {
            LockConfig config = LockScreenHelper.Load();
            TextBlockRecoveryInfo.Text = "当前可用恢复码：" + config.RecoveryHashes.Count + " 个";
        }

        private void PatchConfig(Action<LockConfig> action)
        {
            LockConfig config = LockScreenHelper.Load();
            action(config);
            LockScreenHelper.Save(config);
        }

        private void ButtonLockNow_Click(object sender, RoutedEventArgs e)
        {
            if (!LockScreenHelper.ShowLockScreen())
            {
                MessageBox.Show("还没有设置任何解锁方式，请先在 PIN、动态码、恢复码、U 盘密钥、指纹或二维码中选择并完成一种解锁方式", "锁屏");
            }
            TextBlockStatus.Text = BuildStatusText();
        }

        private void ButtonOpenAudit_Click(object sender, RoutedEventArgs e)
        {
            string path = MainWindow.GetDataPath() + "LockAudit.log";
            if (!File.Exists(path))
            {
                MessageBox.Show("还没有解锁审计日志", "锁屏");
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo { FileName = "notepad.exe", Arguments = "\"" + path + "\"", UseShellExecute = true });
            }
            catch { }
        }

        private void ButtonSavePin_Click(object sender, RoutedEventArgs e)
        {
            string oldPin = PasswordBoxOldPin.Password.Trim();
            string newPin = PasswordBoxNewPin.Password.Trim();
            string confirmPin = PasswordBoxConfirmPin.Password.Trim();
            TextBlockPinMessage.Foreground = System.Windows.Media.Brushes.IndianRed;
            TextBlockPinMessage.Text = "";
            LockConfig currentConfig = LockScreenHelper.Load();
            if (currentConfig.PinConfigured && !LockScreenHelper.VerifyPin(oldPin))
            {
                TextBlockPinMessage.Text = "当前密码不正确";
                return;
            }
            if (!LockScreenHelper.IsValidPin(newPin))
            {
                TextBlockPinMessage.Text = "新密码需为 4–64 位，只能包含字母、数字和常用符号（字母按小写保存）";
                return;
            }
            if (LockScreenHelper.NormalizePin(newPin) != LockScreenHelper.NormalizePin(confirmPin))
            {
                TextBlockPinMessage.Text = "两次输入的新密码不一致";
                return;
            }
            LockScreenHelper.SetPin(newPin);
            PasswordBoxOldPin.Password = "";
            PasswordBoxNewPin.Password = "";
            PasswordBoxConfirmPin.Password = "";
            TextBlockPinMessage.Foreground = System.Windows.Media.Brushes.SeaGreen;
            TextBlockPinMessage.Text = "密码已保存，锁屏将使用新的密码和对应键盘布局";
            TextBlockStatus.Text = BuildStatusText();
            RefreshKeyboardPreview();
        }

        private void ButtonGenerateTotpSecret_Click(object sender, RoutedEventArgs e)
        {
            TextBoxTotpSecret.Text = LockScreenHelper.GenerateTotpSecret();
            if (string.IsNullOrWhiteSpace(TextBoxTotpId.Text)) TextBoxTotpId.Text = "phone";
            TextBlockTotpMessage.Text = "";
        }

        private void ButtonAddTotp_Click(object sender, RoutedEventArgs e)
        {
            string id = TextBoxTotpId.Text.Trim();
            string secret = TextBoxTotpSecret.Text.Trim();
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(secret))
            {
                TextBlockTotpMessage.Text = "请填写名称和 Base32 密钥";
                return;
            }
            if (!LockScreenHelper.AddTotpSecret(id, secret))
            {
                TextBlockTotpMessage.Text = "密钥格式无效";
                return;
            }
            TextBlockTotpMessage.Text = "";
            TextBoxTotpId.Text = "";
            TextBoxTotpSecret.Text = "";
            RefreshTotpList();
        }

        private void ButtonRemoveTotp_Click(object sender, RoutedEventArgs e)
        {
            string id = ListBoxTotp.SelectedItem as string;
            if (string.IsNullOrEmpty(id)) return;
            LockScreenHelper.RemoveTotpSecret(id);
            RefreshTotpList();
        }

        private void ButtonRefreshDrives_Click(object sender, RoutedEventArgs e)
        {
            RefreshDrives();
        }

        private void ButtonEnrollUsb_Click(object sender, RoutedEventArgs e)
        {
            string root = ComboBoxDrives.SelectedValue as string;
            if (string.IsNullOrEmpty(root))
            {
                TextBlockUsbMessage.Text = "未选择可移动磁盘";
                return;
            }
            bool hasExisting = File.Exists(Path.Combine(root, UsbKeyHelper.Layer1FileName)) ||
                               File.Exists(Path.Combine(root, UsbKeyHelper.Layer2FileName)) ||
                               File.Exists(Path.Combine(root, UsbKeyHelper.Layer3FileName));
            if (hasExisting)
            {
                MessageBoxResult result = MessageBox.Show("磁盘根目录已有安全密钥文件，是否覆盖？", "安全密钥", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result != MessageBoxResult.Yes) return;
            }
            if (!LockScreenHelper.EnrollUsbKey(root, out string keyId, out string error))
            {
                TextBlockUsbMessage.Text = "写入安全密钥失败：" + error;
                return;
            }
            TextBlockUsbMessage.Text = "已绑定安全密钥 " + keyId + "（写入三层密钥文件）";
            RefreshUsbKeyList();
        }

        private void ButtonRemoveUsbKey_Click(object sender, RoutedEventArgs e)
        {
            UsbKeyView view = ListBoxUsbKeys.SelectedItem as UsbKeyView;
            if (view == null || string.IsNullOrEmpty(view.Id))
            {
                TextBlockUsbMessage.Text = "请先选择要吊销的密钥";
                return;
            }
            if (LockScreenHelper.RevokeUsbKey(view.Id))
            {
                TextBlockUsbMessage.Text = "已吊销安全密钥 " + view.Id + "，该密钥再次插入也无法解锁";
                RefreshUsbKeyList();
            }
        }

        private void ButtonGenerateRecovery_Click(object sender, RoutedEventArgs e)
        {
            MessageBoxResult result = MessageBox.Show("将作废现有恢复码并重新生成 8 个一次性恢复码，是否继续？", "恢复码", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;
            List<string> codes = LockScreenHelper.GenerateRecoveryCodes(8, 12);
            RefreshRecoveryInfo();
            ShowRecoveryCodes(codes);
        }

        private void ShowRecoveryCodes(List<string> codes)
        {
            Window dialog = new Window
            {
                Title = "恢复码（仅显示一次）",
                Width = 440,
                Height = 430,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = Window.GetWindow(this),
                ResizeMode = ResizeMode.NoResize
            };
            Grid grid = new Grid { Margin = new Thickness(16) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock tip = new TextBlock
            {
                Text = "请抄写或打印后密封保存；关闭窗口后无法再次查看。",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10),
                Opacity = 0.75
            };
            Grid.SetRow(tip, 0);
            grid.Children.Add(tip);

            TextBox box = new TextBox
            {
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                FontSize = 16,
                Padding = new Thickness(8)
            };
            box.Text = string.Join(Environment.NewLine, codes.Select((code, index) =>
                (index + 1).ToString("D2") + ". " + code.Substring(0, 4) + "-" + code.Substring(4, 4) + "-" + code.Substring(8, 4)));
            Grid.SetRow(box, 1);
            grid.Children.Add(box);

            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0)
            };
            Button copyButton = new Button { Content = "复制全部", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0) };
            copyButton.Click += (s, args) =>
            {
                try { Clipboard.SetText(box.Text); } catch { }
            };
            Button closeButton = new Button { Content = "我已保存", Padding = new Thickness(14, 6, 14, 6) };
            closeButton.Click += (s, args) => dialog.Close();
            buttons.Children.Add(copyButton);
            buttons.Children.Add(closeButton);
            Grid.SetRow(buttons, 2);
            grid.Children.Add(buttons);

            dialog.Content = grid;
            dialog.ShowDialog();
        }

        private void ButtonSaveQrSeconds_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(TextBoxQrSeconds.Text.Trim(), out int seconds)) return;
            if (seconds < 30) seconds = 30;
            if (seconds > 300) seconds = 300;
            TextBoxQrSeconds.Text = seconds.ToString();
            PatchConfig(c => c.QrOtpSeconds = seconds);
        }

        private void ToggleQrOtp_Toggled(object sender, RoutedEventArgs e)
        {
            if (initializing) return;
            bool value = ToggleQrOtp.IsOn;
            PatchConfig(c => c.QrOtpEnabled = value);
        }

        private void ToggleFingerprint_Toggled(object sender, RoutedEventArgs e)
        {
            if (initializing) return;
            bool value = ToggleFingerprint.IsOn;
            PatchConfig(c => c.FingerprintEnabled = value);
            TextBlockFingerprintStatus.Text = value
                ? (FingerprintHelper.IsAvailable() ? "当前设备检测到指纹传感器，将使用 Windows 已录入的指纹。" : "当前设备未检测到可用指纹传感器，开启后锁屏会隐藏指纹入口。")
                : "指纹解锁已关闭。";
        }

        private void ToggleAutoLockExam_Toggled(object sender, RoutedEventArgs e)
        {
            if (initializing) return;
            bool value = ToggleAutoLockExam.IsOn;
            PatchConfig(c => c.AutoLockOnExam = value);
        }

        private void ToggleBlockWinL_Toggled(object sender, RoutedEventArgs e)
        {
            if (initializing) return;
            bool value = ToggleBlockWinL.IsOn;
            PatchConfig(c => c.BlockWinL = value);
        }

        private void ToggleBlockTaskManager_Toggled(object sender, RoutedEventArgs e)
        {
            if (initializing) return;
            bool value = ToggleBlockTaskManager.IsOn;
            PatchConfig(c => c.BlockTaskManager = value);
        }

        private void ToggleUsbBindDisk_Toggled(object sender, RoutedEventArgs e)
        {
            if (initializing) return;
            bool value = ToggleUsbBindDisk.IsOn;
            PatchConfig(c => c.UsbBindDisk = value);
        }

        private void ToggleUsbBindDirectory_Toggled(object sender, RoutedEventArgs e)
        {
            if (initializing) return;
            bool value = ToggleUsbBindDirectory.IsOn;
            PatchConfig(c => c.UsbBindDirectory = value);
        }

        private void ToggleSerialKey_Toggled(object sender, RoutedEventArgs e)
        {
            if (initializing) return;
            bool value = ToggleSerialKey.IsOn;
            PatchConfig(c => c.SerialKeyEnabled = value);
        }

        private void ToggleUIAccess_Toggled(object sender, RoutedEventArgs e)
        {
            if (initializing) return;
            bool value = ToggleUIAccess.IsOn;
            PatchConfig(c => c.UseUIAccess = value);
            TextBlockStatus.Text = BuildStatusText();
            if (value) _ = RunUIAccessSelfTestAsync();
            else UpdateUIAccessStatusFromAvailability();
        }
    }
}