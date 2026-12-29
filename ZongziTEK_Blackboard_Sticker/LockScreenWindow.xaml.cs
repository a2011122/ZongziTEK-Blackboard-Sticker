using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ZongziTEK_Blackboard_Sticker.Helpers;
using ZongziTEK_Blackboard_Sticker.Models;

namespace ZongziTEK_Blackboard_Sticker
{
    public partial class LockScreenWindow : Window
    {
        public static LockScreenWindow Current { get; private set; }

        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;
        private const int WM_QUERYENDSESSION = 0x0011;
        private const int WM_ENDSESSION = 0x0016;
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
        private static LowLevelKeyboardProc keyboardProc;
        private static IntPtr keyboardHook = IntPtr.Zero;
        private static bool hookBlockWinL = true;
        private static bool hookBlockTaskManager = true;
        private const int VK_LWIN = 0x5B;
        private const int VK_RWIN = 0x5C;
        private const int VK_SHIFT = 0x10;
        private const int VK_CONTROL = 0x11;
        private const int VK_MENU = 0x12;
        private const int VK_RETURN = 0x0D;

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;

        private readonly DispatcherTimer topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        private readonly DispatcherTimer usbTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private readonly DispatcherTimer qrTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private readonly LockConfig config;
        private HwndSource hwndSource;
        private string input = "";
        private string inputMode = "code";
        private string qrCode = "";
        private DateTime qrExpiresAt = DateTime.MinValue;
        private bool isUnlocked = false;
        private int failCount = 0;
        private DateTime cooldownUntil = DateTime.MinValue;
        private int tickCount = 0;
        private bool usbChecking = false;
        private DateTime nextUsbCheck = DateTime.MinValue;
        private CancellationTokenSource fingerprintCts;
        private string pendingFingerprintId = "";
        private bool hasPhysicalKeyboard = false;
        private string keyboardLayout = LockScreenKeyboardLayout.LayoutNumeric;
        private string preferredKeyboardLayout = LockScreenKeyboardLayout.LayoutNumeric;

        public LockScreenWindow()
        {
            InitializeComponent();
            Current = this;
            config = LockScreenHelper.Load();
            preferredKeyboardLayout = config.PinConfigured && config.PinUsesLetters
                ? LockScreenKeyboardLayout.LayoutLetters
                : LockScreenKeyboardLayout.LayoutNumeric;
            keyboardLayout = preferredKeyboardLayout;
            LockScreenHelper.Log("LOCK uiaccess=" + (UIAccessHelper.IsCurrentProcessUIAccess() ? "1" : "0"));
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Maximized;
            Topmost = true;
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                try
                {
                    int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
                    SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);
                    hwndSource = HwndSource.FromHwnd(hwnd);
                    hwndSource?.AddHook(WndProc);
                }
                catch { }
            }
            hasPhysicalKeyboard = PhysicalKeyboardHelper.HasPhysicalKeyboard();
            LockScreenHelper.Log("LOCK physical_keyboard=" + (hasPhysicalKeyboard ? "1" : "0"));
            BuildKeyboard();
            ApplyResponsiveLayout();
            InstallKeyboardHook();
            topmostTimer.Tick += TopmostTimer_Tick;
            topmostTimer.Start();
            usbTimer.Tick += UsbTimer_Tick;
            usbTimer.Start();
            qrTimer.Tick += QrTimer_Tick;
            UpdateClock();
            UpdateDots();
            UpdateInputHint();
            ConfigureMethods();
            StartFingerprintWatcher();
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_QUERYENDSESSION || msg == WM_ENDSESSION)
            {
                handled = true;
                return new IntPtr(0);
            }
            return IntPtr.Zero;
        }

        private void ConfigureMethods()
        {
            ButtonQr.Visibility = config.QrOtpEnabled ? Visibility.Visible : Visibility.Collapsed;
            ButtonFingerprint.Visibility = Visibility.Collapsed;
            if (config.FingerprintEnabled && FingerprintHelper.IsAvailable())
            {
                ButtonFingerprint.Visibility = Visibility.Visible;
            }
            if (ButtonFingerprint.Visibility != Visibility.Visible && config.FingerprintEnabled)
            {
                TextBlockFingerprint.Text = "当前设备未检测到可用指纹传感器";
            }
        }

        private void BuildKeyboard()
        {
            if (KeypadGrid == null) return;
            KeypadGrid.Children.Clear();
            KeypadGrid.RowDefinitions.Clear();
            KeypadGrid.ColumnDefinitions.Clear();

            int columns = keyboardLayout == LockScreenKeyboardLayout.LayoutNumeric ? 4 : 10;
            for (int i = 0; i < columns; i++) KeypadGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < 4; i++) KeypadGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            if (keyboardLayout == LockScreenKeyboardLayout.LayoutNumeric)
            {
                AddKey("1", "1", 0, 0);
                AddKey("2", "2", 0, 1);
                AddKey("3", "3", 0, 2);
                AddKey("⌫", "back", 0, 3);
                AddKey("4", "4", 1, 0);
                AddKey("5", "5", 1, 1);
                AddKey("6", "6", 1, 2);
                AddKey("清空", "clear", 1, 3);
                AddKey("7", "7", 2, 0);
                AddKey("8", "8", 2, 1);
                AddKey("9", "9", 2, 2);
                if (config.PinUsesLetters)
                {
                    AddKey("ABC", "mode:abc", 2, 3);
                    AddKey("#+=", "mode:sym", 3, 0);
                    AddKey("0", "0", 3, 1);
                    AddKey("解锁", "enter", 3, 2, 2);
                }
                else if (config.PinUsesSymbols)
                {
                    AddKey("#+=", "mode:sym", 2, 3);
                    AddKey("0", "0", 3, 0, 2);
                    AddKey("解锁", "enter", 3, 2, 2);
                }
                else
                {
                    AddKey("0", "0", 3, 0, 2);
                    AddKey("解锁", "enter", 3, 2, 2);
                }
            }
            else if (keyboardLayout == LockScreenKeyboardLayout.LayoutLetters)
            {
                string[] row0 = { "q", "w", "e", "r", "t", "y", "u", "i", "o", "p" };
                for (int i = 0; i < row0.Length; i++) AddKey(row0[i], row0[i], 0, i);
                string[] row1 = { "a", "s", "d", "f", "g", "h", "j", "k", "l" };
                for (int i = 0; i < row1.Length; i++) AddKey(row1[i], row1[i], 1, i);
                AddKey("⌫", "back", 1, 9);
                string[] row2 = { "z", "x", "c", "v", "b", "n", "m" };
                for (int i = 0; i < row2.Length; i++) AddKey(row2[i], row2[i], 2, i);
                AddKey("123", "mode:num", 2, 7);
                AddKey("#+=", "mode:sym", 2, 8);
                AddKey("清空", "clear", 2, 9);
                AddKey("解锁", "enter", 3, 0, 10);
            }
            else
            {
                string[] row0 = { "!", "@", "#", "$", "%", "^", "&", "*", "(", ")" };
                for (int i = 0; i < row0.Length; i++) AddKey(row0[i], row0[i], 0, i);
                string[] row1 = { "-", "_", "=", "+", "[", "]", "{", "}", ";", ":" };
                for (int i = 0; i < row1.Length; i++) AddKey(row1[i], row1[i], 1, i);
                string[] row2 = { ",", ".", "?", "/", "|", "~" };
                for (int i = 0; i < row2.Length; i++) AddKey(row2[i], row2[i], 2, i);
                if (config.PinUsesLetters)
                {
                    AddKey("123", "mode:num", 2, 6);
                    AddKey("ABC", "mode:abc", 2, 7);
                }
                else
                {
                    AddKey("123", "mode:num", 2, 7);
                }
                AddKey("清空", "clear", 2, 8);
                AddKey("⌫", "back", 2, 9);
                AddKey("解锁", "enter", 3, 0, 10);
            }
        }

        private void AddKey(string content, string tag, int row, int column, int columnSpan = 1)
        {
            Button button = new Button
            {
                Content = content,
                Tag = tag,
                Style = (Style)FindResource("KeypadButtonStyle"),
                Focusable = false
            };
            button.Click += KeyButton_Click;
            Grid.SetRow(button, row);
            Grid.SetColumn(button, column);
            if (columnSpan > 1) Grid.SetColumnSpan(button, columnSpan);
            KeypadGrid.Children.Add(button);
        }

        private void SetKeyboardLayout(string layout)
        {
            if (!config.PinUsesLetters && layout == LockScreenKeyboardLayout.LayoutLetters)
            {
                layout = LockScreenKeyboardLayout.LayoutNumeric;
            }
            if (string.IsNullOrEmpty(layout) || keyboardLayout == layout) return;
            keyboardLayout = layout;
            BuildKeyboard();
            ApplyResponsiveLayout();
        }

        private void ApplyResponsiveLayout()
        {
            double w = ActualWidth > 0 ? ActualWidth : SystemParameters.WorkArea.Width;
            double h = ActualHeight > 0 ? ActualHeight : SystemParameters.WorkArea.Height;
            if (w <= 0 || h <= 0) return;

            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            Size keypadSize = LockScreenKeyboardLayout.ComputeSize(w, h, dpi, config, keyboardLayout);
            KeypadGrid.Width = keypadSize.Width;
            KeypadGrid.Height = keypadSize.Height;

            int columns = keyboardLayout == LockScreenKeyboardLayout.LayoutNumeric ? 4 : 10;
            double keyFontByWidth = (keypadSize.Width / columns) * 0.40;
            double keyFontByHeight = (keypadSize.Height / 4.0) * 0.38;
            double keyFont = Math.Max(10, Math.Min(26, Math.Min(keyFontByWidth, keyFontByHeight)));
            foreach (UIElement element in KeypadGrid.Children)
            {
                if (element is Button button) button.FontSize = keyFont;
            }
            TextBlockClock.FontSize = Math.Max(56, Math.Min(140, h * 0.115));
            TextBlockDate.FontSize = Math.Max(15, Math.Min(26, h * 0.020));
            TextBlockStatus.FontSize = Math.Max(14, Math.Min(22, h * 0.018));
            TextBlockInputHint.FontSize = Math.Max(12, Math.Min(17, h * 0.013));
            TextBlockDots.FontSize = Math.Max(18, Math.Min(32, h * 0.024));
            TextBlockFingerprint.FontSize = Math.Max(13, Math.Min(18, h * 0.015));
            double auxFont = Math.Max(12, Math.Min(17, h * 0.013));
            ButtonQr.FontSize = auxFont;
            ButtonRecovery.FontSize = auxFont;
            ButtonFingerprint.FontSize = auxFont;
            TextBlockQrCountdown.FontSize = Math.Max(13, Math.Min(18, h * 0.014));
            double qrSize = Math.Max(160, Math.Min(260, Math.Min(w, h) * 0.22));
            ImageQr.Width = qrSize;
            ImageQr.Height = qrSize;
            BottomPanel.Margin = new Thickness(0, 0, 0, Math.Max(10, Math.Min(30, h * 0.018)));
        }

        private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            ApplyResponsiveLayout();
        }

        private void InstallKeyboardHook()
        {
            hookBlockWinL = config.BlockWinL;
            hookBlockTaskManager = config.BlockTaskManager;
            if (keyboardHook != IntPtr.Zero) return;
            keyboardProc = HookCallback;
            IntPtr module = GetModuleHandle(null);
            keyboardHook = SetWindowsHookEx(WH_KEYBOARD_LL, keyboardProc, module, 0);
        }

        private void UninstallKeyboardHook()
        {
            if (keyboardHook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(keyboardHook);
                hookBlockWinL = false;
                hookBlockTaskManager = false;
                keyboardHook = IntPtr.Zero;
            }
        }

        private static bool IsAsyncKeyDown(int vk)
        {
            return (GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        private static char MapPhysicalKey(int vk)
        {
            if (vk >= 0x30 && vk <= 0x39) return (char)vk;
            if (vk >= 0x41 && vk <= 0x5A) return char.ToLowerInvariant((char)vk);
            if (vk >= 0x60 && vk <= 0x69) return (char)('0' + (vk - 0x60));
            return '\0';
        }

        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (msg == WM_KEYDOWN || msg == WM_KEYUP || msg == WM_SYSKEYDOWN || msg == WM_SYSKEYUP)
                {
                    bool isKeyDown = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
                    if (!isKeyDown) return new IntPtr(1);
                    LockScreenWindow current = Current;
                    if (current == null || !current.hasPhysicalKeyboard) return new IntPtr(1);
                    KBDLLHOOKSTRUCT info = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                    int vk = (int)info.vkCode;
                    bool ctrl = IsAsyncKeyDown(VK_CONTROL);
                    bool alt = IsAsyncKeyDown(VK_MENU);
                    bool shift = IsAsyncKeyDown(VK_SHIFT);
                    bool win = IsAsyncKeyDown(VK_LWIN) || IsAsyncKeyDown(VK_RWIN);
                    if (ctrl || alt || shift || win) return new IntPtr(1);
                    if (vk == VK_RETURN)
                    {
                        current.Dispatcher.BeginInvoke(new Action(current.SubmitInput));
                        return new IntPtr(1);
                    }
                    char c = MapPhysicalKey(vk);
                    if (c != '\0')
                    {
                        current.Dispatcher.BeginInvoke(new Action(() => current.HandleChar(c)));
                    }
                    return new IntPtr(1);
                }
            }
            return CallNextHookEx(keyboardHook, nCode, wParam, lParam);
        }

        private void TopmostTimer_Tick(object sender, EventArgs e)
        {
            tickCount++;
            UpdateClock();
            if (WindowState != WindowState.Maximized) WindowState = WindowState.Maximized;
            if (!IsVisible) Show();
            if (!Topmost) Topmost = true;
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
                    if (GetForegroundWindow() != hwnd) SetForegroundWindow(hwnd);
                }
                if (keyboardHook == IntPtr.Zero) InstallKeyboardHook();
            }
            catch { }

            if (pendingFingerprintId.Length > 0 && cooldownUntil <= DateTime.Now)
            {
                string id = pendingFingerprintId;
                pendingFingerprintId = "";
                Unlock("fingerprint", id);
                return;
            }

            if (cooldownUntil > DateTime.Now)
            {
                int left = (int)Math.Ceiling((cooldownUntil - DateTime.Now).TotalSeconds);
                TextBlockStatus.Text = "尝试过于频繁，请 " + left + " 秒后再试";
            }
            else if (TextBlockStatus.Text.StartsWith("尝试过于频繁"))
            {
                TextBlockStatus.Text = "可以继续输入密码";
            }
        }

        private async void UsbTimer_Tick(object sender, EventArgs e)
        {
            if (usbChecking) return;
            if (cooldownUntil > DateTime.Now) return;
            if (DateTime.Now < nextUsbCheck) return;
            nextUsbCheck = DateTime.Now.AddSeconds(3);
            usbChecking = true;
            try
            {
                string foundId = "";
                bool ok = await Task.Run(() =>
                {
                    string id;
                    bool result = LockScreenHelper.VerifyUsbKey(out id);
                    if (result) foundId = id;
                    return result;
                });
                if (ok && !isUnlocked && cooldownUntil <= DateTime.Now)
                {
                    Unlock("usb", foundId);
                }
                else if (!isUnlocked && cooldownUntil <= DateTime.Now)
                {
                    string serialId = "";
                    bool serialOk = await Task.Run(() =>
                    {
                        string id;
                        bool result = LockScreenHelper.VerifySerialKey(out id);
                        if (result) serialId = id;
                        return result;
                    });
                    if (serialOk && !isUnlocked && cooldownUntil <= DateTime.Now)
                    {
                        Unlock("serial", serialId);
                    }
                }
            }
            catch { }
            finally
            {
                usbChecking = false;
            }
        }

        private async void StartFingerprintWatcher()
        {
            if (!config.FingerprintEnabled) return;
            if (!FingerprintHelper.IsAvailable()) return;
            if (fingerprintCts != null)
            {
                fingerprintCts.Cancel();
                fingerprintCts.Dispose();
            }
            fingerprintCts = new CancellationTokenSource();
            CancellationToken token = fingerprintCts.Token;
            TextBlockFingerprint.Text = "请按指纹解锁";
            while (!token.IsCancellationRequested && !isUnlocked)
            {
                string id = await FingerprintHelper.IdentifyAsync(token);
                if (token.IsCancellationRequested || isUnlocked) return;
                if (id == null)
                {
                    TextBlockFingerprint.Text = "指纹识别不可用";
                    return;
                }
                if (cooldownUntil > DateTime.Now)
                {
                    pendingFingerprintId = id;
                    return;
                }
                Unlock("fingerprint", id);
                return;
            }
        }

        private void ButtonFingerprint_Click(object sender, RoutedEventArgs e)
        {
            if (cooldownUntil > DateTime.Now) return;
            if (!config.FingerprintEnabled)
            {
                TextBlockStatus.Text = "指纹解锁未启用";
                return;
            }
            if (!FingerprintHelper.IsAvailable())
            {
                TextBlockStatus.Text = "当前设备未检测到可用指纹传感器";
                return;
            }
            TextBlockStatus.Text = "请将手指放在指纹传感器上";
            StartFingerprintWatcher();
        }

        private void UpdateClock()
        {
            DateTime now = DateTime.Now;
            TextBlockClock.Text = now.ToString("HH:mm:ss");
            TextBlockDate.Text = now.ToString("yyyy年M月d日 dddd");
        }

        private void UpdateDots()
        {
            if (inputMode == "recovery")
            {
                int targetLength = 12;
                StringBuilder builder = new StringBuilder();
                for (int i = 0; i < targetLength; i++)
                {
                    if (i > 0) builder.Append(i % 4 == 0 ? "  " : " ");
                    builder.Append(i < input.Length ? "●" : "○");
                }
                TextBlockDots.Text = builder.ToString();
                return;
            }
            if (input.Length == 0)
            {
                TextBlockDots.Text = "○";
                return;
            }
            int shown = Math.Min(input.Length, 24);
            string bullets = new string('●', shown);
            TextBlockDots.Text = input.Length > 24 ? "… " + bullets : bullets;
        }

        private void UpdateInputHint()
        {
            if (inputMode == "recovery")
            {
                TextBlockInputHint.Text = "输入 12 位一次性恢复码";
                ButtonRecovery.Content = "返回解锁码";
            }
            else
            {
                TextBlockInputHint.Text = "输入正确密码后自动解锁，也可按回车或点击“解锁”";
                ButtonRecovery.Content = "恢复码";
            }
        }

        private void SetInputMode(string mode)
        {
            inputMode = mode;
            input = "";
            UpdateInputHint();
            UpdateDots();
            if (mode == "recovery") SetKeyboardLayout(LockScreenKeyboardLayout.LayoutNumeric);
            else SetKeyboardLayout(preferredKeyboardLayout);
        }

        private void ButtonRecovery_Click(object sender, RoutedEventArgs e)
        {
            if (inputMode == "recovery")
            {
                SetInputMode("code");
                TextBlockStatus.Text = "请输入密码";
                return;
            }
            LockConfig currentConfig = LockScreenHelper.Load();
            if (currentConfig.RecoveryHashes == null || currentConfig.RecoveryHashes.Count == 0)
            {
                TextBlockStatus.Text = "尚未生成恢复码，请在设置 > 锁屏中生成";
                return;
            }
            SetInputMode("recovery");
            TextBlockStatus.Text = "输入 12 位一次性恢复码";
        }

        private void ButtonQr_Click(object sender, RoutedEventArgs e)
        {
            if (!config.QrOtpEnabled) return;
            if (inputMode != "code") SetInputMode("code");
            GenerateQrOtp();
            ClockPanel.Visibility = Visibility.Collapsed;
            QrOverlay.Visibility = Visibility.Visible;
            qrTimer.Start();
            UpdateQrCountdown();
            TextBlockStatus.Text = "扫描二维码获取一次性码，然后在下方输入";
        }

        private void ButtonCloseQr_Click(object sender, RoutedEventArgs e)
        {
            QrOverlay.Visibility = Visibility.Collapsed;
            ClockPanel.Visibility = Visibility.Visible;
            qrTimer.Stop();
            TextBlockStatus.Text = "输入扫码得到的 6 位一次性码";
        }

        private void GenerateQrOtp()
        {
            qrCode = LockScreenHelper.GenerateSixDigitCode();
            qrExpiresAt = DateTime.Now.AddSeconds(config.QrOtpSeconds);
            try
            {
                bool[,] matrix = QrCodeHelper.Encode("OTP:" + qrCode);
                int size = matrix.GetLength(0);
                int quietZone = 4;
                int totalSize = size + quietZone * 2;
                WriteableBitmap bitmap = new WriteableBitmap(totalSize, totalSize, 96, 96, PixelFormats.Pbgra32, null);
                int[] pixels = new int[totalSize * totalSize];
                for (int y = 0; y < totalSize; y++)
                {
                    for (int x = 0; x < totalSize; x++)
                    {
                        int mx = x - quietZone;
                        int my = y - quietZone;
                        bool dark = mx >= 0 && mx < size && my >= 0 && my < size && matrix[my, mx];
                        pixels[y * totalSize + x] = dark ? unchecked((int)0xFF000000) : unchecked((int)0xFFFFFFFF);
                    }
                }
                bitmap.WritePixels(new Int32Rect(0, 0, totalSize, totalSize), pixels, totalSize * 4, 0);
                ImageQr.Source = bitmap;
            }
            catch
            {
                ImageQr.Source = null;
                TextBlockQrCountdown.Text = "二维码生成失败";
            }
        }

        private void QrTimer_Tick(object sender, EventArgs e)
        {
            if (QrOverlay.Visibility != Visibility.Visible) return;
            if (DateTime.Now >= qrExpiresAt)
            {
                GenerateQrOtp();
            }
            UpdateQrCountdown();
        }

        private void UpdateQrCountdown()
        {
            int left = Math.Max(0, (int)Math.Ceiling((qrExpiresAt - DateTime.Now).TotalSeconds));
            if (ImageQr.Source != null) TextBlockQrCountdown.Text = "有效期剩余 " + left + " 秒，过期自动刷新";
        }

        private void KeyButton_Click(object sender, RoutedEventArgs e)
        {
            if (isUnlocked || cooldownUntil > DateTime.Now) return;
            string tag = (sender as Button)?.Tag as string ?? "";
            if (tag.StartsWith("mode:", StringComparison.Ordinal))
            {
                SetKeyboardLayout(tag.Substring(5));
                return;
            }
            if (tag == "clear")
            {
                input = "";
                UpdateDots();
                return;
            }
            if (tag == "back")
            {
                if (input.Length > 0) input = input.Substring(0, input.Length - 1);
                UpdateDots();
                return;
            }
            if (tag == "enter")
            {
                SubmitInput();
                return;
            }
            if (tag.Length > 0) HandleChar(tag[0]);
        }

        private void HandleChar(char c)
        {
            if (isUnlocked || cooldownUntil > DateTime.Now) return;
            char lower = char.ToLowerInvariant(c);
            if (inputMode == "recovery")
            {
                if (lower < '0' || lower > '9') return;
                if (input.Length >= 12) return;
                input += lower;
                UpdateDots();
                if (input.Length == 12)
                {
                    string code = input;
                    input = "";
                    UpdateDots();
                    TryUnlockWithRecovery(code);
                }
                return;
            }
            if (!LockScreenHelper.IsAllowedPinChar(lower)) return;
            if (input.Length >= 64) return;
            input += lower;
            UpdateDots();
            if (TryAutoUnlock(input)) return;
            if (!TextBlockStatus.Text.StartsWith("尝试过于频繁"))
            {
                TextBlockStatus.Text = "输入正确密码后自动解锁，也可按回车或点击“解锁”";
            }
        }

        private void SubmitInput()
        {
            if (isUnlocked || cooldownUntil > DateTime.Now) return;
            if (input.Length == 0)
            {
                TextBlockStatus.Text = inputMode == "recovery" ? "请输入 12 位一次性恢复码" : "请输入密码";
                return;
            }
            string code = input;
            input = "";
            UpdateDots();
            if (inputMode == "recovery") TryUnlockWithRecovery(code);
            else TryUnlockWithCode(code);
        }

        private bool TryAutoUnlock(string code)
        {
            if (string.IsNullOrEmpty(code)) return false;
            if (LockScreenHelper.VerifyPin(code))
            {
                input = "";
                UpdateDots();
                Unlock("pin", "default");
                return true;
            }
            if (code.Length == 6 && LockScreenHelper.VerifyTotp(code, out string secretId))
            {
                input = "";
                UpdateDots();
                Unlock("totp", secretId);
                return true;
            }
            if (code.Length == 6 && config.QrOtpEnabled && qrCode.Length == 6 && DateTime.Now < qrExpiresAt && code == qrCode)
            {
                qrCode = "";
                qrTimer.Stop();
                QrOverlay.Visibility = Visibility.Collapsed;
                input = "";
                UpdateDots();
                Unlock("qrotp", "qr");
                return true;
            }
            return false;
        }

        private void TryUnlockWithCode(string code)
        {
            if (cooldownUntil > DateTime.Now) return;
            if (LockScreenHelper.VerifyPin(code))
            {
                Unlock("pin", "default");
                return;
            }
            if (LockScreenHelper.VerifyTotp(code, out string secretId))
            {
                Unlock("totp", secretId);
                return;
            }
            if (config.QrOtpEnabled && qrCode.Length == 6 && DateTime.Now < qrExpiresAt && code == qrCode)
            {
                qrCode = "";
                qrTimer.Stop();
                QrOverlay.Visibility = Visibility.Collapsed;
                Unlock("qrotp", "qr");
                return;
            }
            OnFail("code");
        }

        private void TryUnlockWithRecovery(string code)
        {
            if (cooldownUntil > DateTime.Now) return;
            if (LockScreenHelper.VerifyRecoveryCode(code, out string codeId))
            {
                Unlock("recovery", codeId);
                return;
            }
            LockScreenHelper.Log("FAIL method=recovery");
            OnFail("recovery", false);
        }

        private void OnFail(string method)
        {
            OnFail(method, true);
        }

        private void OnFail(string method, bool writeLog)
        {
            failCount++;
            if (writeLog) LockScreenHelper.Log("FAIL method=" + method);
            if (failCount >= 10)
            {
                cooldownUntil = DateTime.Now.AddMinutes(5);
                TextBlockStatus.Text = "尝试过于频繁，请 300 秒后再试";
            }
            else if (failCount >= 5)
            {
                cooldownUntil = DateTime.Now.AddSeconds(30);
                TextBlockStatus.Text = "尝试过于频繁，请 30 秒后再试";
            }
            else
            {
                TextBlockStatus.Text = String.Equals(method, "recovery", StringComparison.OrdinalIgnoreCase)
                    ? "恢复码无效或已使用"
                    : (failCount >= 3 ? "密码错误，请换其他方式" : "密码错误");
            }
        }

        private void Unlock(string method, string id)
        {
            if (isUnlocked) return;
            isUnlocked = true;
            LockScreenHelper.Log("UNLOCK method=" + method + " id=" + id);
            Cleanup();
            Close();
        }

        private void Cleanup()
        {
            topmostTimer.Stop();
            usbTimer.Stop();
            qrTimer.Stop();
            if (fingerprintCts != null)
            {
                try { fingerprintCts.Cancel(); }
                catch { }
                fingerprintCts.Dispose();
                fingerprintCts = null;
            }
            UninstallKeyboardHook();
            if (hwndSource != null)
            {
                hwndSource.RemoveHook(WndProc);
                hwndSource = null;
            }
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (!isUnlocked)
            {
                e.Cancel = true;
                return;
            }
            Cleanup();
            if (Current == this) Current = null;
        }
    }
}