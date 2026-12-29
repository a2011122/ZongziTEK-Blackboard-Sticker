using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using NAudio.Wave;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class IFlytekOfflineTts
    {
        private const int MspSuccess = 0;
        private const int MspTtsFlagDataEnd = 2;
        private const int SampleRate = 16000;

        private static readonly object SyncRoot = new object();
        private static IntPtr _module = IntPtr.Zero;
        private static MSPLoginDelegate _mspLogin;
        private static MSPLogoutDelegate _mspLogout;
        private static MSPGetErrorInfoDelegate _mspGetErrorInfo;
        private static QTTSSessionBeginDelegate _qttsSessionBegin;
        private static QTTSTextPutDelegate _qttsTextPut;
        private static QTTSAudioGetDelegate _qttsAudioGet;
        private static QTTSSessionEndDelegate _qttsSessionEnd;
        private static bool _loggedIn;
        private static string _loginError;

        public static string FolderPath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Speech", "IFlytekOffline");

        public static bool IsAvailable(out string message)
        {
            if (!TryResolveFiles(out _, out _, out _, out _, out string error))
            {
                message = "未就绪：" + error;
                return false;
            }
            message = "已找到旧版讯飞离线资源：xiaoyan.jet";
            return true;
        }

        public static bool Speak(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return true;
            lock (SyncRoot)
            {
                if (!EnsureLoaded(out string error))
                {
                    LogHelper.WriteLogToFile("讯飞离线语音不可用：" + error, LogHelper.LogType.Error);
                    return false;
                }
                return SynthesizeAndPlay(text, out error);
            }
        }

        private static bool TryResolveFiles(out string dllPath, out string workDir, out string appId, out string xiaoyanPath, out string error)
        {
            dllPath = null;
            workDir = null;
            appId = null;
            xiaoyanPath = null;
            error = null;

            string root = FolderPath;
            if (!Directory.Exists(root))
            {
                error = "未找到目录 " + root;
                return false;
            }

            string[] allFiles;
            try
            {
                allFiles = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
            }
            catch (Exception ex)
            {
                error = "读取资源目录失败：" + ex.Message;
                return false;
            }

            string preferredDll = Environment.Is64BitProcess ? "msc_x64.dll" : "msc.dll";
            string commonPath = null;
            foreach (string file in allFiles)
            {
                string name = Path.GetFileName(file);
                if (string.Equals(name, preferredDll, StringComparison.OrdinalIgnoreCase))
                {
                    dllPath = file;
                }
                else if (dllPath == null && string.Equals(name, "msc_x64.dll", StringComparison.OrdinalIgnoreCase) && Environment.Is64BitProcess)
                {
                    dllPath = file;
                }
                else if (dllPath == null && string.Equals(name, "msc.dll", StringComparison.OrdinalIgnoreCase) && !Environment.Is64BitProcess)
                {
                    dllPath = file;
                }
                if (string.Equals(name, "common.jet", StringComparison.OrdinalIgnoreCase))
                {
                    commonPath = file;
                }
                if (string.Equals(name, "xiaoyan.jet", StringComparison.OrdinalIgnoreCase))
                {
                    xiaoyanPath = file;
                }
            }

            if (string.IsNullOrEmpty(dllPath))
            {
                error = "未找到 " + preferredDll + "（请把旧版讯飞 Windows 离线 SDK 的 bin 内容放入该目录）";
                return false;
            }
            if (string.IsNullOrEmpty(commonPath) || string.IsNullOrEmpty(xiaoyanPath))
            {
                error = "未找到 res\\tts\\common.jet 或 res\\tts\\xiaoyan.jet";
                return false;
            }

            string appIdFile = Path.Combine(root, "appid.txt");
            if (!File.Exists(appIdFile))
            {
                error = "未找到 appid.txt（请写入与旧版资源包对应的讯飞 AppId）";
                return false;
            }
            try
            {
                appId = File.ReadAllText(appIdFile).Trim();
            }
            catch (Exception ex)
            {
                error = "读取 appid.txt 失败：" + ex.Message;
                return false;
            }
            if (string.IsNullOrWhiteSpace(appId) || appId.Contains(",") || appId.Contains("="))
            {
                error = "appid.txt 内容为空或包含逗号、等号";
                return false;
            }

            workDir = Path.GetDirectoryName(dllPath);
            _xiaoyanPath = xiaoyanPath;
            _commonPath = commonPath;
            return true;
        }

        private static string _xiaoyanPath;
        private static string _commonPath;

        private static bool EnsureLoaded(out string error)
        {
            error = null;
            if (_loggedIn) return true;
            if (_loginError != null)
            {
                error = _loginError;
                return false;
            }

            if (!TryResolveFiles(out string dllPath, out string workDir, out string appId, out _, out error))
            {
                _loginError = error;
                return false;
            }

            try
            {
                SetDllDirectory(workDir);
                _module = LoadLibrary(dllPath);
                if (_module == IntPtr.Zero)
                {
                    int win32Error = Marshal.GetLastWin32Error();
                    error = "加载 " + Path.GetFileName(dllPath) + " 失败（Win32=" + win32Error + "，请确认 DLL 位数与程序一致）";
                    _loginError = error;
                    return false;
                }

                _mspLogin = GetDelegate<MSPLoginDelegate>("MSPLogin");
                _mspLogout = GetDelegate<MSPLogoutDelegate>("MSPLogout");
                _mspGetErrorInfo = GetDelegateOrNull<MSPGetErrorInfoDelegate>("MSPGetErrorInfo");
                _qttsSessionBegin = GetDelegate<QTTSSessionBeginDelegate>("QTTSSessionBegin");
                _qttsTextPut = GetDelegate<QTTSTextPutDelegate>("QTTSTextPut");
                _qttsAudioGet = GetDelegate<QTTSAudioGetDelegate>("QTTSAudioGet");
                _qttsSessionEnd = GetDelegate<QTTSSessionEndDelegate>("QTTSSessionEnd");

                string loginParams = "appid=" + appId + ",work_dir=" + workDir;
                int ret = _mspLogin(IntPtr.Zero, IntPtr.Zero, loginParams);
                if (ret != MspSuccess)
                {
                    error = "MSPLogin 失败：" + GetErrorText(ret) + "（AppId 与 SDK/资源包不匹配或资源未授权）";
                    _loginError = error;
                    return false;
                }
                _loggedIn = true;
                return true;
            }
            catch (Exception ex)
            {
                error = "初始化讯飞离线语音失败：" + ex.Message;
                _loginError = error;
                return false;
            }
        }

        private static bool SynthesizeAndPlay(string text, out string error)
        {
            error = null;
            IntPtr sessionId = IntPtr.Zero;
            try
            {
                string resPath = "fo|" + _xiaoyanPath + ";fo|" + _commonPath;
                string sessionParams = "engine_type=local,voice_name=xiaoyan,tts_res_path=" + resPath +
                                       ",sample_rate=" + SampleRate + ",text_encoding=UTF8,speed=50,volume=50,rdn=0";
                sessionId = _qttsSessionBegin(sessionParams, out int err);
                if (sessionId == IntPtr.Zero || err != MspSuccess)
                {
                    error = "QTTSSessionBegin 失败：" + GetErrorText(err);
                    LogHelper.WriteLogToFile(error, LogHelper.LogType.Error);
                    return false;
                }

                byte[] textBytes = Encoding.UTF8.GetBytes(text);
                int putResult = _qttsTextPut(sessionId, textBytes, (uint)textBytes.Length, IntPtr.Zero);
                if (putResult != MspSuccess)
                {
                    error = "QTTSTextPut 失败：" + GetErrorText(putResult);
                    LogHelper.WriteLogToFile(error, LogHelper.LogType.Error);
                    return false;
                }

                using (var pcmStream = new MemoryStream())
                {
                    int guard = 0;
                    while (guard++ < 100000)
                    {
                        IntPtr data = _qttsAudioGet(sessionId, out uint audioLen, out int synthStatus, out int audioError);
                        if (audioError != MspSuccess)
                        {
                            error = "QTTSAudioGet 失败：" + GetErrorText(audioError);
                            LogHelper.WriteLogToFile(error, LogHelper.LogType.Error);
                            return false;
                        }

                        if (data != IntPtr.Zero && audioLen > 0)
                        {
                            byte[] buffer = new byte[audioLen];
                            Marshal.Copy(data, buffer, 0, (int)audioLen);
                            pcmStream.Write(buffer, 0, buffer.Length);
                        }

                        if (synthStatus == MspTtsFlagDataEnd)
                        {
                            break;
                        }
                    }

                    byte[] pcm = pcmStream.ToArray();
                    if (pcm.Length == 0)
                    {
                        error = "讯飞离线语音没有返回音频数据";
                        LogHelper.WriteLogToFile(error, LogHelper.LogType.Error);
                        return false;
                    }

                    using (var raw = new RawSourceWaveStream(new MemoryStream(pcm), new WaveFormat(SampleRate, 16, 1)))
                    using (var output = new WaveOutEvent())
                    {
                        output.Init(raw);
                        using (var finished = new ManualResetEventSlim(false))
                        {
                            output.PlaybackStopped += (s, e) => finished.Set();
                            output.Play();
                            int timeoutMs = Math.Max(5000, pcm.Length / 32 + 5000);
                            finished.Wait(timeoutMs);
                            output.Stop();
                        }
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = "讯飞离线语音播放失败：" + ex.Message;
                LogHelper.WriteLogToFile(error, LogHelper.LogType.Error);
                return false;
            }
            finally
            {
                if (sessionId != IntPtr.Zero)
                {
                    try { _qttsSessionEnd(sessionId, "normal"); } catch { }
                }
            }
        }

        private static T GetDelegate<T>(string name) where T : class
        {
            T del = GetDelegateOrNull<T>(name);
            if (del == null)
            {
                throw new EntryPointNotFoundException("msc 接口缺失：" + name);
            }
            return del;
        }

        private static T GetDelegateOrNull<T>(string name) where T : class
        {
            IntPtr ptr = GetProcAddress(_module, name);
            if (ptr == IntPtr.Zero)
            {
                return null;
            }
            return (T)(object)Marshal.GetDelegateForFunctionPointer(ptr, typeof(T));
        }

        private static string GetErrorText(int code)
        {
            try
            {
                if (_mspGetErrorInfo != null)
                {
                    IntPtr ptr = _mspGetErrorInfo(code);
                    if (ptr != IntPtr.Zero)
                    {
                        string desc = Marshal.PtrToStringAnsi(ptr);
                        if (!string.IsNullOrWhiteSpace(desc)) return desc + "（错误码 " + code + "）";
                    }
                }
            }
            catch { }
            return "错误码 " + code;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool SetDllDirectory(string lpPathName);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi, ExactSpelling = true, BestFitMapping = false)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        private delegate int MSPLoginDelegate(IntPtr usr, IntPtr pwd, [MarshalAs(UnmanagedType.LPStr)] string param);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int MSPLogoutDelegate();

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate IntPtr MSPGetErrorInfoDelegate(int errorCode);

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        private delegate IntPtr QTTSSessionBeginDelegate([MarshalAs(UnmanagedType.LPStr)] string param, out int errorCode);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int QTTSTextPutDelegate(IntPtr sessionId, byte[] text, uint textLen, IntPtr param);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate IntPtr QTTSAudioGetDelegate(IntPtr sessionId, out uint audioLen, out int synthStatus, out int errorCode);

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        private delegate int QTTSSessionEndDelegate(IntPtr sessionId, [MarshalAs(UnmanagedType.LPStr)] string hints);
    }
}