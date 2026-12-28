using System;
using System.ComponentModel;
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
        private const int VK_ESCAPE = 0x1B;
        private const int VK_DELETE = 0x2E;
        private const int VK_TAB = 0x09;
        private const int VK_F4 = 0x73;
        private const int VK_L = 0x4C;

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

        public LockScreenWindow()
        {
            InitializeComponent();
            Current = this;
            config = LockScreenHelper.Load();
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

        private void ApplyResponsiveLayout()
        {
            double w = ActualWidth > 0 ? ActualWidth : SystemParameters.WorkArea.Width;
            double h = ActualHeight > 0 ? ActualHeight : SystemParameters.WorkArea.Height;
            if (w <= 0 || h <= 0) return;

            double keypadWidth = Math.Max(280, Math.Min(520, h * 0.42));
            double keypadHeight = Math.Max(196, Math.Min(312, h * 0.29));
            KeypadGrid.Width = keypadWidth;
            KeypadGrid.Height = keypadHeight;

            double keyFont = Math.Max(16, Math.Min(28, keypadHeight / 4 * 0.40));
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

        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (msg == WM_KEYDOWN || msg == WM_KEYUP || msg == WM_SYSKEYDOWN || msg == WM_SYSKEYUP)
                {
                    KBDLLHOOKSTRUCT info = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                    int vk = (int)info.vkCode;
                    bool ctrl = IsAsyncKeyDown(VK_CONTROL);
                    bool alt = IsAsyncKeyDown(VK_MENU);
                    bool shift = IsAsyncKeyDown(VK_SHIFT);
                    bool win = IsAsyncKeyDown(VK_LWIN) || IsAsyncKeyDown(VK_RWIN);

                    if (vk == VK_LWIN || vk == VK_RWIN)
                    {
                        if (hookBlockWinL) return new IntPtr(1);
                        return CallNextHookEx(keyboardHook, nCode, wParam, lParam);
                    }
                    if (vk == VK_L && win && hookBlockWinL) return new IntPtr(1);
                    if (vk == VK_ESCAPE && ctrl && shift)
                    {
                        if (hookBlockTaskManager) return new IntPtr(1);
                        return CallNextHookEx(keyboardHook, nCode, wParam, lParam);
                    }
                    if (vk == VK_DELETE && ctrl && alt) return new IntPtr(1);
                    if (vk == VK_TAB && alt) return new IntPtr(1);
                    if (vk == VK_ESCAPE && (ctrl || alt)) return new IntPtr(1);
                    if (vk == VK_F4 && alt) return new IntPtr(1);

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
                TextBlockStatus.Text = "可以继续输入解锁码";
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
            int targetLength = inputMode == "recovery" ? 12 : 6;
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < targetLength; i++)
            {
                if (i > 0) builder.Append(i % 4 == 0 && targetLength > 6 ? "  " : " ");
                builder.Append(i < input.Length ? "●" : "○");
            }
            TextBlockDots.Text = builder.ToString();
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
                TextBlockInputHint.Text = "6 位 PIN 或动态码";
                ButtonRecovery.Content = "恢复码";
            }
        }

        private void SetInputMode(string mode)
        {
            inputMode = mode;
            input = "";
            UpdateInputHint();
            UpdateDots();
        }

        private void ButtonRecovery_Click(object sender, RoutedEventArgs e)
        {
            if (inputMode == "recovery")
            {
                SetInputMode("code");
                TextBlockStatus.Text = "请输入解锁码";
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
                WriteableBitmap bitmap = new WriteableBitmap(size, size, 96, 96, PixelFormats.Pbgra32, null);
                int[] pixels = new int[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        pixels[y * size + x] = matrix[y, x] ? unchecked((int)0xFF000000) : unchecked((int)0xFFFFFFFF);
                    }
                }
                bitmap.WritePixels(new Int32Rect(0, 0, size, size), pixels, size * 4, 0);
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

        private void DigitButton_Click(object sender, RoutedEventArgs e)
        {
            if (cooldownUntil > DateTime.Now) return;
            string tag = (sender as Button)?.Tag as string ?? "";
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
            int maxLength = inputMode == "recovery" ? 12 : 6;
            if (input.Length >= maxLength) return;
            input += tag;
            if (!TextBlockStatus.Text.StartsWith("尝试过于频繁"))
            {
                TextBlockStatus.Text = inputMode == "recovery" ? "输入 12 位一次性恢复码" : "请输入解锁码";
            }
            UpdateDots();
            if (input.Length == maxLength)
            {
                string code = input;
                input = "";
                UpdateDots();
                if (inputMode == "recovery") TryUnlockWithRecovery(code);
                else TryUnlockWithCode(code);
            }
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
                    : (failCount >= 3 ? "解锁码错误，请换其他方式" : "解锁码错误");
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