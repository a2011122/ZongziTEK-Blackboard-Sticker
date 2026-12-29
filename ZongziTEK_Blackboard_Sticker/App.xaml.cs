using Newtonsoft.Json;
using Sentry;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Data;
using ZongziTEK_Blackboard_Sticker.Helpers;
using ZongziTEK_Blackboard_Sticker.Models;
using ZongziTEK_Blackboard_Sticker.Services;
using MessageBox = iNKORE.UI.WPF.Modern.Controls.MessageBox;

namespace ZongziTEK_Blackboard_Sticker
{
    /// <summary>
    /// App.xaml 的交互逻辑
    /// </summary>
    public partial class App : Application
    {
        Mutex mutex;
        Mutex lockMutex;
        private ServiceManager? _serviceManager;

        public static ServiceManager? ServiceManager => ((App)Current)._serviceManager;

        public App()
        {
            ConsoleHelper.WriteZongziTEK();

            string[] args = Environment.GetCommandLineArgs();
            if (!args.Contains("--lockscreen") && !args.Contains("--uia-probe") && !args.Contains("--uia-selftest"))
            {
                SentrySdk.Init(o =>
                {
                    // Tells which project in Sentry to send events to:
                    o.Dsn = "https://be9e01f3b4459566b40b8bbc1ce7f8be@o4508149744140288.ingest.de.sentry.io/4508149746040912";
                    // When configuring for the first time, to see what the SDK is doing:
                    o.Debug = false;
                    // Set TracesSampleRate to 1.0 to capture 100% of transactions for tracing.
                    // We recommend adjusting this value in production.
                    o.TracesSampleRate = 1.0;
                });
            }
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            string[] rawArgs = Environment.GetCommandLineArgs().Skip(1).ToArray();
            if (!AdminHelper.IsSpecialMode(e.Args) && !AdminHelper.IsAdministrator())
            {
                if (AdminHelper.StartElevated(rawArgs))
                {
                    Shutdown();
                    return;
                }
            }

            if (e.Args.Contains("--uia-probe"))
            {
                string probePath = GetArgumentValue(e.Args, "--uia-probe");
                bool ok = UIAccessHelper.IsCurrentProcessUIAccess();
                if (!string.IsNullOrWhiteSpace(probePath))
                {
                    try
                    {
                        string content = "uiaccess=" + (ok ? "1" : "0") + Environment.NewLine +
                                         "pid=" + Process.GetCurrentProcess().Id + Environment.NewLine +
                                         "session=" + Process.GetCurrentProcess().SessionId;
                        File.WriteAllText(probePath, content, Encoding.UTF8);
                    }
                    catch { }
                }
                Shutdown(ok ? 0 : 1);
                return;
            }

            if (e.Args.Contains("--uia-selftest"))
            {
                string resultPath = GetArgumentValue(e.Args, "--uia-selftest");
                UIAccessHelper.UIAccessSelfTestResult result = UIAccessHelper.RunSelfTest();
                if (!string.IsNullOrWhiteSpace(resultPath))
                {
                    try
                    {
                        File.WriteAllText(resultPath, (result.Success ? "1" : "0") + Environment.NewLine + result.Detail, Encoding.UTF8);
                    }
                    catch { }
                }
                Shutdown(result.Success ? 0 : 1);
                return;
            }

            if (e.Args.Contains("--lockscreen"))
            {
                if (!LockScreenHelper.HasConfiguredUnlockMethod())
                {
                    LockScreenHelper.Log("LOCK_SKIP no_configured_unlock_method child");
                    Shutdown();
                    return;
                }
                bool lockCreated;
                lockMutex = new Mutex(true, LockScreenHelper.LockMutexName, out lockCreated);
                if (!lockCreated)
                {
                    Shutdown();
                    return;
                }
                ShutdownMode = ShutdownMode.OnMainWindowClose;
                LoadSettingsForLockScreen();
                LockScreenWindow window = new LockScreenWindow();
                MainWindow = window;
                window.Show();
                return;
            }

            bool ret;
            mutex = new(true, "ZongziTEK_Blackboard_Sticker", out ret);

            if (!ret && !e.Args.Contains("-m"))
            {
                MessageBox.Show("已有一个黑板贴正在运行", "ZongziTEK 黑板贴", MessageBoxButton.OK, MessageBoxImage.Warning);
                Shutdown();
                return;
            }

            _serviceManager = new ServiceManager();

            MainWindow mainWindow = new MainWindow();
            MainWindow = mainWindow;
            mainWindow.Show();
            AppWatchdog.Start();
            if (LockScreenHelper.Load().UseUIAccess)
            {
                System.Threading.Tasks.Task.Run(() => UIAccessHelper.Prewarm());
            }
        }

        private static string GetArgumentValue(string[] args, string name)
        {
            if (args == null) return "";
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            }
            return "";
        }

        private static void LoadSettingsForLockScreen()
        {
            try
            {
                string path = AppDomain.CurrentDomain.BaseDirectory + ZongziTEK_Blackboard_Sticker.MainWindow.settingsFileName;
                if (File.Exists(path))
                {
                    Settings settings = JsonConvert.DeserializeObject<Settings>(File.ReadAllText(path));
                    if (settings != null) ZongziTEK_Blackboard_Sticker.MainWindow.Settings = settings;
                }
            }
            catch { }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            AppWatchdog.Stop();

            // Service Manager
            if (_serviceManager != null)
            {
                _serviceManager?.RemoveAllServicesAsync().GetAwaiter().GetResult();
            }

            base.OnExit(e);
        }

        private void Application_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            try
            {
                e.Handled = true;
                SentrySdk.CaptureException(e.Exception);
                LogHelper.WriteLogToFile(e.Exception.Message, LogHelper.LogType.Error);

                string details = e.Exception?.ToString() ?? "";
                if (details.IndexOf("UCEERR_RENDERTHREADFAILURE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    details.IndexOf("0x88980406", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    AppWatchdog.ReportFatal("捕获到界面渲染线程异常：" + e.Exception.Message);
                }
            }
            catch
            {
                Process.Start(System.Windows.Forms.Application.ExecutablePath, "-m");
                Shutdown();
            }
        }
    }

    #region Converters
    [ValueConversion(typeof(bool), typeof(bool))]
    public class InverseBooleanConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if (targetType != typeof(bool)) throw new InvalidOperationException("The target must be a boolean");
            return !(bool)value;
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    [ValueConversion(typeof(string), typeof(Visibility))]
    public class TextEmptyToCollapsedConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string text = value as string;
            return string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    [ValueConversion(typeof(bool), typeof(Visibility))]
    public class BoolToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is bool))
                return DependencyProperty.UnsetValue;

            bool boolValue = (bool)value;

            return boolValue ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    [ValueConversion(typeof(bool), typeof(Visibility))]
    public class InverseBoolToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is bool))
                return DependencyProperty.UnsetValue;

            bool boolValue = (bool)value;

            return boolValue ? Visibility.Collapsed : Visibility.Visible;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
    #endregion
}
