using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using ZongziTEK_Blackboard_Sticker.Models;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class LockScreenHelper
    {
        public const string FileName = "LockScreen.json";

        public static string DefaultPin => "123456";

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
            if (string.IsNullOrEmpty(config.PinHash))
            {
                config.PinHash = Sha256Hex(DefaultPin);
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
            LockConfig config = Load();
            config.PinHash = Sha256Hex(pin);
            Save(config);
        }

        public static bool VerifyPin(string pin)
        {
            if (string.IsNullOrEmpty(pin)) return false;
            LockConfig config = Load();
            return string.Equals(config.PinHash, Sha256Hex(pin), StringComparison.OrdinalIgnoreCase);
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

        public static bool VerifyUsbKey(out string keyId)
        {
            keyId = "";
            LockConfig config = Load();
            if (config.UsbKeys == null || config.UsbKeys.Count == 0) return false;
            try
            {
                foreach (DriveInfo drive in DriveInfo.GetDrives())
                {
                    if (drive.DriveType != DriveType.Removable || !drive.IsReady) continue;
                    string path = Path.Combine(drive.RootDirectory.FullName, "key.bin");
                    if (!File.Exists(path)) continue;
                    byte[] bytes = File.ReadAllBytes(path);
                    if (bytes.Length < 48) continue;
                    byte[] idBytes = new byte[16];
                    byte[] secretBytes = new byte[32];
                    Array.Copy(bytes, 0, idBytes, 0, 16);
                    Array.Copy(bytes, 16, secretBytes, 0, 32);
                    string hash = Sha256Hex(secretBytes);
                    foreach (UsbKeyEntry entry in config.UsbKeys)
                    {
                        if (string.Equals(entry.SecretHash, hash, StringComparison.OrdinalIgnoreCase))
                        {
                            keyId = entry.Id;
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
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