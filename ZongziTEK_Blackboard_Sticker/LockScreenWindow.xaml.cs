using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using ZongziTEK_Blackboard_Sticker.Helpers;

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
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
        private static LowLevelKeyboardProc keyboardProc;
        private static IntPtr keyboardHook = IntPtr.Zero;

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

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;

        private readonly DispatcherTimer topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        private readonly DispatcherTimer usbTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private string input = "";
        private bool isUnlocked = false;
        private int failCount = 0;
        private DateTime cooldownUntil = DateTime.MinValue;
        private int tickCount = 0;

        public LockScreenWindow()
        {
            InitializeComponent();
            Current = this;
            LockScreenHelper.Log("LOCK");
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
                }
                catch { }
            }
            InstallKeyboardHook();
            topmostTimer.Tick += TopmostTimer_Tick;
            topmostTimer.Start();
            usbTimer.Tick += UsbTimer_Tick;
            usbTimer.Start();
            UpdateClock();
            UpdateDots();
        }

        private void InstallKeyboardHook()
        {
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
                keyboardHook = IntPtr.Zero;
            }
        }

        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (msg == WM_KEYDOWN || msg == WM_KEYUP || msg == WM_SYSKEYDOWN || msg == WM_SYSKEYUP)
                {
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
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
                }
                if (keyboardHook == IntPtr.Zero) InstallKeyboardHook();
            }
            catch { }
            if (cooldownUntil > DateTime.Now)
            {
                int left = (int)Math.Ceiling((cooldownUntil - DateTime.Now).TotalSeconds);
                TextBlockStatus.Text = "尝试过于频繁，请 " + left + " 秒后再试";
            }
            else if (TextBlockStatus.Text.StartsWith("尝试过于频繁"))
            {
                TextBlockStatus.Text = "也可以插入安全密钥";
            }
        }

        private void UsbTimer_Tick(object sender, EventArgs e)
        {
            if (cooldownUntil > DateTime.Now) return;
            if (tickCount % 3 != 0) return;
            if (LockScreenHelper.VerifyUsbKey(out string keyId))
            {
                Unlock("usb", keyId);
            }
        }

        private void UpdateClock()
        {
            TextBlockClock.Text = DateTime.Now.ToString("HH:mm:ss");
        }

        private void UpdateDots()
        {
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < 6; i++)
            {
                if (i > 0) builder.Append(" ");
                builder.Append(i < input.Length ? "●" : "○");
            }
            TextBlockDots.Text = builder.ToString();
        }

        private void KeypadButton_Click(object sender, RoutedEventArgs e)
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
            if (input.Length >= 6) return;
            input += tag;
            UpdateDots();
            if (input.Length == 6)
            {
                string code = input;
                input = "";
                UpdateDots();
                TryUnlockWithCode(code);
            }
        }

        private void TryUnlockWithCode(string code)
        {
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
            OnFail();
        }

        private void OnFail()
        {
            failCount++;
            LockScreenHelper.Log("FAIL method=code");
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
                TextBlockStatus.Text = failCount >= 3 ? "解锁码错误，请换其他方式" : "解锁码错误";
            }
        }

        private void Unlock(string method, string id)
        {
            if (isUnlocked) return;
            isUnlocked = true;
            LockScreenHelper.Log("UNLOCK method=" + method + " id=" + id);
            topmostTimer.Stop();
            usbTimer.Stop();
            UninstallKeyboardHook();
            Close();
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!isUnlocked)
            {
                e.Cancel = true;
                return;
            }
            topmostTimer.Stop();
            usbTimer.Stop();
            UninstallKeyboardHook();
            if (Current == this) Current = null;
        }
    }
}