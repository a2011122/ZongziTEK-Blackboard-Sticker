using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Cryptography;
using System.Text;
using ZongziTEK_Blackboard_Sticker.Models;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class UsbKeyHelper
    {
        public const string Layer1FileName = "zsk_layer1.dat";
        public const string Layer2FileName = "zsk_layer2.dat";
        public const string Layer3FileName = "zsk_layer3.dat";

        private const int LayerFileSize = 1024 * 1024;
        private const int LayerHeaderLimit = 16384;
        private const int LayerPayloadLimit = 65536;
        private const int HeaderLengthOffset = 8;
        private const int PayloadLengthOffset = 12;
        private const int HeaderOffset = 16;

        private static readonly byte[] Magic1 = Encoding.ASCII.GetBytes("ZSK1V2!!");
        private static readonly byte[] Magic2 = Encoding.ASCII.GetBytes("ZSK2V2!!");
        private static readonly byte[] Magic3 = Encoding.ASCII.GetBytes("ZSK3V2!!");

        private class LayerHeader
        {
            public int Version { get; set; } = 2;
            public int Layer { get; set; } = 0;
            public string KeyId { get; set; } = "";
            public string CreatedAt { get; set; } = "";
        }

        public static bool EnrollUsbKey(string driveRoot, out string keyId, out string error)
        {
            return EnrollUsbKeyCore(driveRoot, out keyId, out error, true);
        }

        private static bool EnrollUsbKeyCore(string driveRoot, out string keyId, out string error, bool enforceRemovable)
        {
            keyId = "";
            error = "";
            LockConfig config = LockScreenHelper.Load();
            try
            {
                string root = NormalizeRoot(driveRoot);
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                {
                    error = "目录不存在";
                    return false;
                }
                if (enforceRemovable)
                {
                    DriveInfo drive = new DriveInfo(Path.GetPathRoot(root));
                    if (drive.DriveType != DriveType.Removable)
                    {
                        error = "只能绑定可移动磁盘";
                        return false;
                    }
                    if (!drive.IsReady)
                    {
                        error = "磁盘未就绪";
                        return false;
                    }
                }

                string serial;
                string model;
                string diskError;
                bool hasDisk = TryGetDiskIdentity(root, out serial, out model, out diskError);
                if (config.UsbBindDisk && !hasDisk)
                {
                    error = "无法读取磁盘序列号或型号：" + diskError;
                    return false;
                }

                byte[] share = RandomBytes(32);
                byte[] salt = RandomBytes(16);
                byte[] iv = RandomBytes(16);
                string publicXml;
                string privateXml;
                using (RSACryptoServiceProvider rsa = CreateRsa(2048))
                {
                    publicXml = rsa.ToXmlString(false);
                    privateXml = rsa.ToXmlString(true);
                }
                byte[] cipher = EncryptPrivateKey(privateXml, share, salt, iv);
                byte[] payload1 = Encoding.UTF8.GetBytes(publicXml);
                byte[] payload2 = Combine(salt, iv, cipher);
                byte[] payload3 = share;
                if (payload1.Length > LayerPayloadLimit || payload2.Length > LayerPayloadLimit)
                {
                    error = "密钥数据超出限制";
                    return false;
                }

                string newId = "USB-" + BitConverter.ToString(RandomBytes(8)).Replace("-", "");
                string createdAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                string path1 = Path.Combine(root, Layer1FileName);
                string path2 = Path.Combine(root, Layer2FileName);
                string path3 = Path.Combine(root, Layer3FileName);
                LayerHeader h1 = new LayerHeader { Layer = 1, KeyId = newId, CreatedAt = createdAt };
                LayerHeader h2 = new LayerHeader { Layer = 2, KeyId = newId, CreatedAt = createdAt };
                LayerHeader h3 = new LayerHeader { Layer = 3, KeyId = newId, CreatedAt = createdAt };

                try
                {
                    WriteLayer(path1, Magic1, h1, payload1);
                    WriteLayer(path2, Magic2, h2, payload2);
                    WriteLayer(path3, Magic3, h3, payload3);
                }
                catch
                {
                    TryDelete(path1, path2, path3);
                    error = "写入密钥文件失败";
                    return false;
                }

                string dirHash = ComputeDirectoryHash(root);
                string serialHash = hasDisk ? LockScreenHelper.Sha256Hex(NormalizeDiskValue(serial)) : "";
                string modelHash = hasDisk ? LockScreenHelper.Sha256Hex(NormalizeDiskValue(model)) : "";
                config.UsbKeys.RemoveAll(x => string.Equals(x.Id, newId, StringComparison.OrdinalIgnoreCase));
                config.UsbKeys.Add(new UsbKeyEntry
                {
                    Id = newId,
                    PublicKeyXml = publicXml,
                    DiskModel = hasDisk ? model.Trim() : "",
                    DiskSerialHash = serialHash,
                    DiskModelHash = modelHash,
                    DirectoryHash = dirHash,
                    BoundDisk = hasDisk,
                    CreatedAt = createdAt
                });
                LockScreenHelper.Save(config);
                LockScreenHelper.Log("USB_ENROLL id=" + newId + " disk=" + (hasDisk ? "1" : "0"));
                keyId = newId;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool VerifyUsbKey(out string keyId)
        {
            keyId = "";
            LockConfig config = LockScreenHelper.Load();
            if (config.UsbKeys == null || config.UsbKeys.Count == 0) return false;
            try
            {
                foreach (DriveInfo drive in DriveInfo.GetDrives())
                {
                    if (drive.DriveType != DriveType.Removable || !drive.IsReady) continue;
                    string id;
                    if (TryVerifyUsbKeyAtRoot(drive.RootDirectory.FullName, config, out id))
                    {
                        keyId = id;
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool TryVerifyUsbKeyAtRoot(string root, LockConfig config, out string keyId)
        {
            keyId = "";
            try
            {
                string path1 = Path.Combine(root, Layer1FileName);
                string path2 = Path.Combine(root, Layer2FileName);
                string path3 = Path.Combine(root, Layer3FileName);
                if (!File.Exists(path1) || !File.Exists(path2) || !File.Exists(path3)) return false;

                LayerHeader h1;
                LayerHeader h2;
                LayerHeader h3;
                byte[] payload1;
                byte[] payload2;
                byte[] payload3;
                if (!TryReadLayer(path1, Magic1, out h1, out payload1)) return false;
                if (!TryReadLayer(path2, Magic2, out h2, out payload2)) return false;
                if (!TryReadLayer(path3, Magic3, out h3, out payload3)) return false;
                if (h1.Layer != 1 || h2.Layer != 2 || h3.Layer != 3) return false;
                if (string.IsNullOrEmpty(h1.KeyId)) return false;
                if (!string.Equals(h1.KeyId, h2.KeyId, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(h1.KeyId, h3.KeyId, StringComparison.OrdinalIgnoreCase)) return false;

                string id = h1.KeyId;
                if (config.RevokedUsbKeyIds != null && config.RevokedUsbKeyIds.Any(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase))) return false;
                UsbKeyEntry entry = config.UsbKeys.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
                if (entry == null || string.IsNullOrEmpty(entry.PublicKeyXml)) return false;

                string serial;
                string model;
                string diskError;
                bool hasDisk = TryGetDiskIdentity(root, out serial, out model, out diskError);
                if (config.UsbBindDisk)
                {
                    if (!hasDisk || string.IsNullOrEmpty(entry.DiskSerialHash) || string.IsNullOrEmpty(entry.DiskModelHash)) return false;
                    string serialHash = LockScreenHelper.Sha256Hex(NormalizeDiskValue(serial));
                    string modelHash = LockScreenHelper.Sha256Hex(NormalizeDiskValue(model));
                    if (!FixedTimeEquals(serialHash, entry.DiskSerialHash)) return false;
                    if (!FixedTimeEquals(modelHash, entry.DiskModelHash)) return false;
                }

                if (config.UsbBindDirectory)
                {
                    if (string.IsNullOrEmpty(entry.DirectoryHash)) return false;
                    string dirHash = ComputeDirectoryHash(root);
                    if (!FixedTimeEquals(dirHash, entry.DirectoryHash)) return false;
                }

                if (payload3.Length != 32 || payload2.Length < 48) return false;
                byte[] salt = new byte[16];
                byte[] iv = new byte[16];
                byte[] cipher = new byte[payload2.Length - 32];
                Buffer.BlockCopy(payload2, 0, salt, 0, 16);
                Buffer.BlockCopy(payload2, 16, iv, 0, 16);
                Buffer.BlockCopy(payload2, 32, cipher, 0, cipher.Length);

                string privateXml;
                try
                {
                    privateXml = DecryptPrivateKey(cipher, payload3, salt, iv);
                }
                catch
                {
                    return false;
                }

                byte[] challenge = RandomBytes(32);
                byte[] signature;
                using (RSACryptoServiceProvider signRsa = CreateRsa(2048))
                {
                    signRsa.FromXmlString(privateXml);
                    signature = signRsa.SignData(challenge, CryptoConfig.MapNameToOID("SHA256"));
                }
                bool verified;
                using (RSACryptoServiceProvider verifyRsa = CreateRsa(2048))
                {
                    verifyRsa.FromXmlString(entry.PublicKeyXml);
                    verified = verifyRsa.VerifyData(challenge, CryptoConfig.MapNameToOID("SHA256"), signature);
                }
                if (!verified) return false;

                keyId = entry.Id;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool RevokeUsbKey(string keyId)
        {
            if (string.IsNullOrWhiteSpace(keyId)) return false;
            LockConfig config = LockScreenHelper.Load();
            int removed = config.UsbKeys.RemoveAll(x => string.Equals(x.Id, keyId, StringComparison.OrdinalIgnoreCase));
            if (removed == 0) return false;
            if (!config.RevokedUsbKeyIds.Any(x => string.Equals(x, keyId, StringComparison.OrdinalIgnoreCase)))
            {
                config.RevokedUsbKeyIds.Add(keyId);
            }
            LockScreenHelper.Save(config);
            LockScreenHelper.Log("USB_REVOKE id=" + keyId);
            return true;
        }

        public static bool TryGetDiskIdentity(string driveRoot, out string serial, out string model, out string error)
        {
            serial = "";
            model = "";
            error = "";
            try
            {
                string root = NormalizeRoot(driveRoot);
                string letter = Path.GetPathRoot(root).TrimEnd('\\');
                if (string.IsNullOrEmpty(letter)) letter = root.TrimEnd('\\');
                serial = "";
                model = "";
                string partitionQuery = "ASSOCIATORS OF {Win32_LogicalDisk.DeviceID='" + letter.Replace("'", "''") + "'} WHERE AssocClass=Win32_LogicalDiskToPartition";
                using (ManagementObjectSearcher partitionSearcher = new ManagementObjectSearcher(partitionQuery))
                using (ManagementObjectCollection partitions = partitionSearcher.Get())
                {
                    foreach (ManagementObject partition in partitions)
                    {
                        using (partition)
                        {
                            string partitionId = Convert.ToString(partition["DeviceID"]);
                            if (string.IsNullOrEmpty(partitionId)) continue;
                            string driveQuery = "ASSOCIATORS OF {Win32_DiskPartition.DeviceID='" + partitionId.Replace("'", "''") + "'} WHERE AssocClass=Win32_DiskDriveToDiskPartition";
                            using (ManagementObjectSearcher driveSearcher = new ManagementObjectSearcher(driveQuery))
                            using (ManagementObjectCollection disks = driveSearcher.Get())
                            {
                                foreach (ManagementObject disk in disks)
                                {
                                    using (disk)
                                    {
                                        string s = Convert.ToString(disk["SerialNumber"]).Trim();
                                        string m = Convert.ToString(disk["Model"]).Trim();
                                        if (string.IsNullOrEmpty(m)) m = Convert.ToString(disk["Caption"]).Trim();
                                        if (string.IsNullOrEmpty(s))
                                        {
                                            string tag = Convert.ToString(disk["Tag"]).Trim();
                                            if (!string.IsNullOrEmpty(tag))
                                            {
                                                string mediaQuery = "SELECT SerialNumber FROM Win32_PhysicalMedia WHERE Tag='" + tag.Replace("'", "''") + "'";
                                                using (ManagementObjectSearcher mediaSearcher = new ManagementObjectSearcher(mediaQuery))
                                                using (ManagementObjectCollection medias = mediaSearcher.Get())
                                                {
                                                    foreach (ManagementObject media in medias)
                                                    {
                                                        using (media)
                                                        {
                                                            string mediaSerial = Convert.ToString(media["SerialNumber"]).Trim();
                                                            if (!string.IsNullOrEmpty(mediaSerial)) { s = mediaSerial; break; }
                                                        }
                                                    }
                                                }
                                            }
                                        }
                                        if (string.IsNullOrEmpty(s)) s = Convert.ToString(disk["PNPDeviceID"]).Trim();
                                        if (!string.IsNullOrEmpty(s) || !string.IsNullOrEmpty(m))
                                        {
                                            serial = s;
                                            model = m;
                                        }
                                    }
                                    if (!string.IsNullOrEmpty(serial) && !string.IsNullOrEmpty(model)) break;
                                }
                            }
                        }
                        if (!string.IsNullOrEmpty(serial) && !string.IsNullOrEmpty(model)) break;
                    }
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            if (string.IsNullOrEmpty(serial) || string.IsNullOrEmpty(model))
            {
                if (string.IsNullOrEmpty(error)) error = "磁盘信息不完整";
                return false;
            }
            return true;
        }

        public static string ComputeDirectoryHash(string driveRoot)
        {
            string root = NormalizeRoot(driveRoot);
            string rootPrefix = root.EndsWith("\\") ? root : root + "\\";
            List<string> items = new List<string>();
            Stack<string> stack = new Stack<string>();
            stack.Push(rootPrefix);
            while (stack.Count > 0)
            {
                string dir = stack.Pop();
                try
                {
                    foreach (string sub in Directory.GetDirectories(dir))
                    {
                        try
                        {
                            FileAttributes attrs = File.GetAttributes(sub);
                            if ((attrs & FileAttributes.ReparsePoint) != 0) continue;
                            items.Add("D|" + RelativePath(rootPrefix, sub));
                            stack.Push(sub);
                        }
                        catch { }
                    }
                }
                catch { }
                try
                {
                    foreach (string file in Directory.GetFiles(dir))
                    {
                        long length = -1;
                        try { length = new FileInfo(file).Length; } catch { }
                        items.Add("F|" + RelativePath(rootPrefix, file) + "|" + length);
                    }
                }
                catch { }
            }
            items.Sort(StringComparer.Ordinal);
            using (MemoryStream stream = new MemoryStream())
            {
                foreach (string item in items)
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(item);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.WriteByte(0x0A);
                }
                stream.Position = 0;
                using (SHA256 sha = SHA256.Create())
                {
                    return ToHex(sha.ComputeHash(stream));
                }
            }
        }

        private static string RelativePath(string rootPrefix, string path)
        {
            string relative = path.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) ? path.Substring(rootPrefix.Length) : path;
            return relative.TrimStart('\\', '/').Replace('/', '\\').ToUpperInvariant();
        }

        private static string NormalizeRoot(string driveRoot)
        {
            if (string.IsNullOrWhiteSpace(driveRoot)) return "";
            string root = Path.GetPathRoot(driveRoot);
            if (string.IsNullOrEmpty(root)) return "";
            if (root.Length == 2 && root[1] == ':') root += "\\";
            return root;
        }

        private static string NormalizeDiskValue(string value)
        {
            return (value ?? "").Trim().ToUpperInvariant();
        }

        private static byte[] RandomBytes(int length)
        {
            byte[] bytes = new byte[length];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(bytes);
            }
            return bytes;
        }

        private static RSACryptoServiceProvider CreateRsa(int bits)
        {
            CspParameters csp = new CspParameters();
            csp.Flags = CspProviderFlags.CreateEphemeralKey | CspProviderFlags.NoPrompt;
            return new RSACryptoServiceProvider(bits, csp);
        }

        private static byte[] DeriveAesKey(byte[] share, byte[] salt)
        {
            using (HMACSHA256 hmac = new HMACSHA256(share))
            {
                byte[] label = Encoding.UTF8.GetBytes("ZongziTEK-UsbKey-V2");
                byte[] data = new byte[salt.Length + label.Length];
                Buffer.BlockCopy(salt, 0, data, 0, salt.Length);
                Buffer.BlockCopy(label, 0, data, salt.Length, label.Length);
                return hmac.ComputeHash(data);
            }
        }

        private static byte[] EncryptPrivateKey(string privateXml, byte[] share, byte[] salt, byte[] iv)
        {
            using (Aes aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = DeriveAesKey(share, salt);
                aes.IV = iv;
                using (ICryptoTransform encryptor = aes.CreateEncryptor())
                {
                    byte[] plain = Encoding.UTF8.GetBytes(privateXml);
                    return encryptor.TransformFinalBlock(plain, 0, plain.Length);
                }
            }
        }

        private static string DecryptPrivateKey(byte[] cipher, byte[] share, byte[] salt, byte[] iv)
        {
            using (Aes aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = DeriveAesKey(share, salt);
                aes.IV = iv;
                using (ICryptoTransform decryptor = aes.CreateDecryptor())
                {
                    byte[] plain = decryptor.TransformFinalBlock(cipher, 0, cipher.Length);
                    return Encoding.UTF8.GetString(plain);
                }
            }
        }

        private static byte[] Combine(byte[] a, byte[] b, byte[] c)
        {
            byte[] result = new byte[a.Length + b.Length + c.Length];
            Buffer.BlockCopy(a, 0, result, 0, a.Length);
            Buffer.BlockCopy(b, 0, result, a.Length, b.Length);
            Buffer.BlockCopy(c, 0, result, a.Length + b.Length, c.Length);
            return result;
        }

        private static void WriteLayer(string path, byte[] magic, LayerHeader header, byte[] payload)
        {
            byte[] headerBytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(header));
            if (headerBytes.Length > LayerHeaderLimit || payload.Length > LayerPayloadLimit) throw new InvalidOperationException("layer too large");
            byte[] buffer = RandomBytes(LayerFileSize);
            Buffer.BlockCopy(magic, 0, buffer, 0, 8);
            WriteInt32(buffer, HeaderLengthOffset, headerBytes.Length);
            WriteInt32(buffer, PayloadLengthOffset, payload.Length);
            Buffer.BlockCopy(headerBytes, 0, buffer, HeaderOffset, headerBytes.Length);
            int payloadOffset = HeaderOffset + headerBytes.Length;
            Buffer.BlockCopy(payload, 0, buffer, payloadOffset, payload.Length);
            int checksumOffset = payloadOffset + payload.Length;
            if (checksumOffset + 32 > buffer.Length) throw new InvalidOperationException("layer layout overflow");
            using (SHA256 sha = SHA256.Create())
            {
                byte[] checksum = sha.ComputeHash(buffer, 0, checksumOffset);
                Buffer.BlockCopy(checksum, 0, buffer, checksumOffset, 32);
            }
            File.WriteAllBytes(path, buffer);
        }

        private static bool TryReadLayer(string path, byte[] magic, out LayerHeader header, out byte[] payload)
        {
            header = null;
            payload = null;
            try
            {
                byte[] buffer = File.ReadAllBytes(path);
                if (buffer.Length != LayerFileSize) return false;
                for (int i = 0; i < 8; i++)
                {
                    if (buffer[i] != magic[i]) return false;
                }
                int headerLength = ReadInt32(buffer, HeaderLengthOffset);
                int payloadLength = ReadInt32(buffer, PayloadLengthOffset);
                if (headerLength <= 0 || headerLength > LayerHeaderLimit) return false;
                if (payloadLength <= 0 || payloadLength > LayerPayloadLimit) return false;
                int payloadOffset = HeaderOffset + headerLength;
                int checksumOffset = payloadOffset + payloadLength;
                if (checksumOffset + 32 > buffer.Length) return false;
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] actual = sha.ComputeHash(buffer, 0, checksumOffset);
                    for (int i = 0; i < 32; i++)
                    {
                        if (actual[i] != buffer[checksumOffset + i]) return false;
                    }
                }
                string json = Encoding.UTF8.GetString(buffer, HeaderOffset, headerLength);
                header = JsonConvert.DeserializeObject<LayerHeader>(json);
                if (header == null || header.Version != 2) return false;
                payload = new byte[payloadLength];
                Buffer.BlockCopy(buffer, payloadOffset, payload, 0, payloadLength);
                return true;
            }
            catch
            {
                header = null;
                payload = null;
                return false;
            }
        }

        private static bool FixedTimeEquals(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                diff |= char.ToUpperInvariant(a[i]) ^ char.ToUpperInvariant(b[i]);
            }
            return diff == 0;
        }

        private static int ReadInt32(byte[] buffer, int offset)
        {
            return buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16) | (buffer[offset + 3] << 24);
        }

        private static void WriteInt32(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)(value & 0xFF);
            buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
            buffer[offset + 2] = (byte)((value >> 16) & 0xFF);
            buffer[offset + 3] = (byte)((value >> 24) & 0xFF);
        }

        private static string ToHex(byte[] data)
        {
            StringBuilder builder = new StringBuilder(data.Length * 2);
            foreach (byte b in data) builder.Append(b.ToString("x2"));
            return builder.ToString();
        }

        private static void TryDelete(params string[] paths)
        {
            foreach (string path in paths)
            {
                try { if (File.Exists(path)) File.Delete(path); }
                catch { }
            }
        }
    }
}