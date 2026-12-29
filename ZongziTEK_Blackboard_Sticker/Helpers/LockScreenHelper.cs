using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using ZongziTEK_Blackboard_Sticker.Models;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class LockScreenHelper
    {
        public const string FileName = "LockScreen.json";
        public const string LockMutexName = "Local\\ZongziTEK_LockScreen_Active";

        public static string DefaultPin => "123456";
        public const string AllowedSymbols = "!@#$%^&*()-_=+[]{};:,.?/|~";
        private static readonly object launchSync = new object();
        private static DateTime lastLaunchUtc = DateTime.MinValue;

        public static string NormalizePin(string pin)
        {
            return (pin ?? "").Trim().ToLowerInvariant();
        }

        public static bool IsAllowedPinChar(char c)
        {
            if (c >= '0' && c <= '9') return true;
            if (c >= 'a' && c <= 'z') return true;
            return AllowedSymbols.IndexOf(c) >= 0;
        }

        public static bool IsValidPin(string pin)
        {
            string normalized = NormalizePin(pin);
            if (normalized.Length < 4 || normalized.Length > 64) return false;
            foreach (char c in normalized)
            {
                if (!IsAllowedPinChar(c)) return false;
            }
            return true;
        }

        public static bool IsLockScreenActive()
        {
            try
            {
                Mutex mutex;
                if (Mutex.TryOpenExisting(LockMutexName, out mutex))
                {
                    mutex.Dispose();
                    return true;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        public static bool HasConfiguredUnlockMethod()
        {
            return HasConfiguredUnlockMethod(Load());
        }

        public static bool HasConfiguredUnlockMethod(LockConfig config)
        {
            if (config == null) return false;
            if (config.PinConfigured) return true;
            if (config.TotpSecrets != null && config.TotpSecrets.Count > 0) return true;
            if (config.UsbKeys != null && config.UsbKeys.Count > 0) return true;
            if (config.SerialKeyEnabled && config.SerialKeys != null && config.SerialKeys.Count > 0) return true;
            if (config.RecoveryHashes != null && config.RecoveryHashes.Count > 0) return true;
            if (config.QrOtpEnabled) return true;
            if (config.FingerprintEnabled && FingerprintHelper.IsAvailable()) return true;
            return false;
        }

        public static bool ShowLockScreen()
        {
            if (IsLockScreenActive()) return true;
            LockConfig currentConfig = Load();
            if (!HasConfiguredUnlockMethod(currentConfig))
            {
                Log("LOCK_SKIP no_configured_unlock_method");
                return false;
            }
            lock (launchSync)
            {
                if (IsLockScreenActive()) return true;
                if ((DateTime.UtcNow - lastLaunchUtc).TotalMilliseconds < 2500) return true;
                lastLaunchUtc = DateTime.UtcNow;
            }
            if (!UIAccessHelper.IsCurrentProcessUIAccess() && currentConfig.UseUIAccess)
            {
                int processId;
                if (UIAccessHelper.LaunchWithUIAccess("--lockscreen", out processId))
                {
                    Log("LOCK_LAUNCH uiaccess=1 pid=" + processId + " " + UIAccessHelper.LastDiagnostic);
                    Task.Run(() =>
                    {
                        try
                        {
                            using (Process process = Process.GetProcessById(processId))
                            {
                                process.WaitForExit();
                            }
                        }
                        catch { }
                    });
                    return true;
                }
                Log("LOCK_LAUNCH uiaccess=0 fallback " + UIAccessHelper.LastDiagnostic);
            }
            Application.Current.Dispatcher.Invoke(() =>
            {
                if (LockScreenWindow.Current != null) return;
                LockScreenWindow window = new LockScreenWindow();
                window.Show();
            });
            return true;
        }

        public static string Sha256Hex(string text)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? ""));
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) builder.Append(b.ToString("x2"));
                return builder.ToString();
            }
        }

        public static string Sha256Hex(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data ?? Array.Empty<byte>());
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) builder.Append(b.ToString("x2"));
                return builder.ToString();
            }
        }

        public static LockConfig Load()
        {
            string path = MainWindow.GetDataPath() + FileName;
            LockConfig config = null;
            if (File.Exists(path))
            {
                try { config = JsonConvert.DeserializeObject<LockConfig>(File.ReadAllText(path)); } catch { }
            }
            config ??= new LockConfig();
            config.Normalize();
            string defaultPinHash = Sha256Hex(DefaultPin);
            if (string.IsNullOrEmpty(config.PinHash))
            {
                config.PinHash = defaultPinHash;
            }
            else if (!config.PinConfigured && !string.Equals(config.PinHash, defaultPinHash, StringComparison.OrdinalIgnoreCase))
            {
                config.PinConfigured = true;
            }
            return config;
        }

        public static void Save(LockConfig config)
        {
            if (config == null) return;
            config.Normalize();
            try
            {
                File.WriteAllText(MainWindow.GetDataPath() + FileName, JsonConvert.SerializeObject(config, Formatting.Indented));
            }
            catch { }
        }

        public static void SetPin(string pin)
        {
            string normalized = NormalizePin(pin);
            LockConfig config = Load();
            config.PinHash = Sha256Hex(normalized);
            config.PinConfigured = true;
            config.PinUsesLetters = false;
            config.PinUsesSymbols = false;
            foreach (char c in normalized)
            {
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'))
                {
                    config.PinUsesLetters = true;
                }
                else if (c < '0' || c > '9')
                {
                    config.PinUsesSymbols = true;
                }
            }
            Save(config);
        }

        public static bool VerifyPin(string pin)
        {
            if (string.IsNullOrEmpty(pin)) return false;
            LockConfig config = Load();
            if (!config.PinConfigured) return false;
            return string.Equals(config.PinHash, Sha256Hex(NormalizePin(pin)), StringComparison.OrdinalIgnoreCase);
        }

        public static bool VerifyTotp(string code, out string secretId)
        {
            secretId = "";
            LockConfig config = Load();
            if (config.TotpSecrets == null || config.TotpSecrets.Count == 0) return false;
            long currentStep = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
            foreach (TotpSecret secret in config.TotpSecrets)
            {
                byte[] key;
                try { key = DecodeBase32(secret.Secret); }
                catch { continue; }
                if (key == null || key.Length == 0) continue;
                for (long offset = -1; offset <= 1; offset++)
                {
                    long step = currentStep + offset;
                    if (step <= 0 || step == secret.LastStep) continue;
                    string expected = ComputeTotp(key, step);
                    if (string.Equals(expected, code, StringComparison.Ordinal))
                    {
                        secret.LastStep = step;
                        Save(config);
                        secretId = secret.Id;
                        return true;
                    }
                }
            }
            return false;
        }

        public static string ComputeTotp(byte[] key, long step)
        {
            byte[] counter = BitConverter.GetBytes(step);
            if (BitConverter.IsLittleEndian) Array.Reverse(counter);
            using (HMACSHA1 hmac = new HMACSHA1(key))
            {
                byte[] hash = hmac.ComputeHash(counter);
                int index = hash[hash.Length - 1] & 0x0F;
                int binary = ((hash[index] & 0x7F) << 24) | ((hash[index + 1] & 0xFF) << 16) | ((hash[index + 2] & 0xFF) << 8) | (hash[index + 3] & 0xFF);
                int otp = binary % 1000000;
                return otp.ToString("D6");
            }
        }

        public static byte[] DecodeBase32(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return Array.Empty<byte>();
            string clean = input.Trim().Replace(" ", "").Replace("-", "").ToUpperInvariant().TrimEnd('=');
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
            var output = new List<byte>();
            int buffer = 0;
            int bitsLeft = 0;
            foreach (char c in clean)
            {
                int value = alphabet.IndexOf(c);
                if (value < 0) throw new FormatException("Invalid Base32 character");
                buffer = (buffer << 5) | value;
                bitsLeft += 5;
                if (bitsLeft >= 8)
                {
                    output.Add((byte)((buffer >> (bitsLeft - 8)) & 0xFF));
                    bitsLeft -= 8;
                }
            }
            return output.ToArray();
        }

        public static string EncodeBase32(byte[] data)
        {
            if (data == null || data.Length == 0) return "";
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
            StringBuilder builder = new StringBuilder();
            int buffer = 0;
            int bitsLeft = 0;
            foreach (byte b in data)
            {
                buffer = (buffer << 8) | b;
                bitsLeft += 8;
                while (bitsLeft >= 5)
                {
                    builder.Append(alphabet[(buffer >> (bitsLeft - 5)) & 31]);
                    bitsLeft -= 5;
                }
            }
            if (bitsLeft > 0) builder.Append(alphabet[(buffer << (5 - bitsLeft)) & 31]);
            return builder.ToString();
        }

        public static string GenerateTotpSecret()
        {
            byte[] bytes = new byte[20];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(bytes);
            }
            return EncodeBase32(bytes);
        }

        public static bool AddTotpSecret(string id, string secret)
        {
            id = (id ?? "").Trim();
            if (string.IsNullOrEmpty(id)) return false;
            byte[] key;
            try { key = DecodeBase32(secret); }
            catch { return false; }
            if (key == null || key.Length < 10) return false;
            LockConfig config = Load();
            TotpSecret existing = config.TotpSecrets.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                existing.Secret = secret.Trim().Replace(" ", "").Replace("-", "").ToUpperInvariant();
                existing.LastStep = 0;
            }
            else
            {
                config.TotpSecrets.Add(new TotpSecret
                {
                    Id = id,
                    Secret = secret.Trim().Replace(" ", "").Replace("-", "").ToUpperInvariant()
                });
            }
            Save(config);
            return true;
        }

        public static void RemoveTotpSecret(string id)
        {
            LockConfig config = Load();
            config.TotpSecrets.RemoveAll(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            Save(config);
        }

        public static bool VerifyUsbKey(out string keyId)
        {
            return UsbKeyHelper.VerifyUsbKey(out keyId);
        }

        public static bool VerifySerialKey(out string keyId)
        {
            return SerialKeyHelper.VerifySerialKey(out keyId);
        }

        public static bool EnrollUsbKey(string driveRoot, out string keyId, out string error)
        {
            return UsbKeyHelper.EnrollUsbKey(driveRoot, out keyId, out error);
        }

        public static bool RevokeUsbKey(string keyId)
        {
            return UsbKeyHelper.RevokeUsbKey(keyId);
        }

        public static List<string> GenerateRecoveryCodes(int count, int digits)
        {
            if (count <= 0) count = 8;
            if (digits <= 0) digits = 12;
            LockConfig config = Load();
            config.RecoveryHashes = new List<string>();
            List<string> codes = new List<string>();
            HashSet<string> seen = new HashSet<string>();
            while (codes.Count < count)
            {
                StringBuilder builder = new StringBuilder(digits);
                for (int i = 0; i < digits; i++)
                {
                    int digit = RandomInt(10);
                    if (i == 0 && digit == 0) digit = RandomInt(9) + 1;
                    builder.Append(digit);
                }
                string code = builder.ToString();
                if (!seen.Add(code)) continue;
                codes.Add(code);
                config.RecoveryHashes.Add(Sha256Hex(code));
            }
            Save(config);
            Log("RECOVERY_GENERATE count=" + count);
            return codes;
        }

        public static bool VerifyRecoveryCode(string code, out string codeId)
        {
            codeId = "";
            if (string.IsNullOrWhiteSpace(code)) return false;
            string digits = new string(code.Where(char.IsDigit).ToArray());
            if (digits.Length != 12) return false;
            string hash = Sha256Hex(digits);
            LockConfig config = Load();
            int index = config.RecoveryHashes.FindIndex(x => string.Equals(x, hash, StringComparison.OrdinalIgnoreCase));
            if (index < 0) return false;
            config.RecoveryHashes.RemoveAt(index);
            Save(config);
            codeId = "sealed-" + (index + 1);
            return true;
        }

        public static string GenerateSixDigitCode()
        {
            int value = RandomInt(1000000);
            return value.ToString("D6");
        }

        private static int RandomInt(int max)
        {
            if (max <= 1) return 0;
            byte[] bytes = new byte[4];
            uint limit = (uint)(uint.MaxValue - (uint.MaxValue % (uint)max));
            uint value;
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                do
                {
                    rng.GetBytes(bytes);
                    value = BitConverter.ToUInt32(bytes, 0);
                } while (value >= limit);
            }
            return (int)(value % (uint)max);
        }

        public static void Log(string message)
        {
            try
            {
                string line = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz") + " " + message + Environment.NewLine;
                File.AppendAllText(MainWindow.GetDataPath() + "LockAudit.log", line, Encoding.UTF8);
            }
            catch { }
        }
    }
}