using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Ports;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using ZongziTEK_Blackboard_Sticker.Models;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public class SerialKeyResponse
    {
        public string KeyId { get; set; } = "";
        public byte[] Proof { get; set; } = Array.Empty<byte>();
    }

    public interface ISerialKeyTransport : IDisposable
    {
        string PortName { get; }
        bool IsOpen { get; }
        void Open(string portName, int baudRate);
        void Close();
        void DiscardBuffers();
        void WriteLine(string line);
        string ReadLine(int timeoutMs);
    }

    public interface ISerialKeyProtocol
    {
        string Name { get; }
        bool TryExchange(ISerialKeyTransport transport, byte[] challenge, out SerialKeyResponse response, out string error);
    }

    public interface ISerialKeyProofVerifier
    {
        string AuthType { get; }
        bool Verify(SerialKeyEntry entry, byte[] challenge, byte[] proof);
    }

    public class SerialPortTransport : ISerialKeyTransport
    {
        private SerialPort port;

        public string PortName => port?.PortName ?? "";

        public bool IsOpen => port != null && port.IsOpen;

        public void Open(string portName, int baudRate)
        {
            Close();
            SerialPort p = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One);
            p.Handshake = Handshake.None;
            p.DtrEnable = false;
            p.RtsEnable = false;
            p.Encoding = Encoding.ASCII;
            p.NewLine = "\n";
            p.ReadTimeout = 50;
            p.WriteTimeout = 500;
            p.Open();
            port = p;
            Thread.Sleep(80);
        }

        public void Close()
        {
            if (port == null) return;
            try { if (port.IsOpen) port.Close(); }
            catch { }
            try { port.Dispose(); }
            catch { }
            port = null;
        }

        public void DiscardBuffers()
        {
            if (port == null || !port.IsOpen) return;
            try { port.DiscardInBuffer(); }
            catch { }
            try { port.DiscardOutBuffer(); }
            catch { }
        }

        public void WriteLine(string line)
        {
            if (port == null || !port.IsOpen) throw new InvalidOperationException("serial port is not open");
            port.Write(line + "\n");
        }

        public string ReadLine(int timeoutMs)
        {
            if (port == null || !port.IsOpen) return null;
            StringBuilder builder = new StringBuilder();
            Stopwatch watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < timeoutMs)
            {
                try
                {
                    char c = (char)port.ReadChar();
                    if (c == '\n') return builder.ToString();
                    if (c != '\r') builder.Append(c);
                    if (builder.Length > 512) break;
                }
                catch (TimeoutException)
                {
                }
                catch
                {
                    break;
                }
            }
            return builder.Length > 0 ? builder.ToString() : null;
        }

        public void Dispose()
        {
            Close();
        }
    }

    public class ZskTextProtocolV1 : ISerialKeyProtocol
    {
        public string Name => "zsk-text-v1";

        public bool TryExchange(ISerialKeyTransport transport, byte[] challenge, out SerialKeyResponse response, out string error)
        {
            response = null;
            error = "";
            try
            {
                transport.DiscardBuffers();
                transport.WriteLine("ZSK1 C " + SerialKeyHelper.ToHex(challenge));
                Stopwatch watch = Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds < 2200)
                {
                    int remaining = 2200 - (int)watch.ElapsedMilliseconds;
                    if (remaining <= 0) break;
                    string line = transport.ReadLine(remaining);
                    if (line == null) continue;
                    line = line.Trim();
                    if (!line.StartsWith("ZSK1 R ", StringComparison.Ordinal)) continue;
                    string[] parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 4)
                    {
                        error = "malformed response";
                        return false;
                    }
                    byte[] proof = SerialKeyHelper.TryHexDecode(parts[3]);
                    if (proof == null || proof.Length == 0)
                    {
                        error = "invalid proof hex";
                        return false;
                    }
                    response = new SerialKeyResponse { KeyId = parts[2], Proof = proof };
                    return true;
                }
                error = "timeout";
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }

    public class HmacSha256ProofVerifier : ISerialKeyProofVerifier
    {
        public string AuthType => "hmac-sha256";

        public bool Verify(SerialKeyEntry entry, byte[] challenge, byte[] proof)
        {
            if (entry == null || string.IsNullOrEmpty(entry.ProtectedSecret) || proof == null) return false;
            try
            {
                byte[] encrypted = Convert.FromBase64String(entry.ProtectedSecret);
                byte[] secret = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
                using (HMACSHA256 hmac = new HMACSHA256(secret))
                {
                    byte[] expected = hmac.ComputeHash(challenge);
                    return SerialKeyHelper.FixedTimeEquals(expected, proof);
                }
            }
            catch
            {
                return false;
            }
        }
    }

    public class RsaSha256ProofVerifier : ISerialKeyProofVerifier
    {
        public string AuthType => "rsa-sha256";

        public bool Verify(SerialKeyEntry entry, byte[] challenge, byte[] proof)
        {
            if (entry == null || string.IsNullOrEmpty(entry.PublicKeyXml) || proof == null) return false;
            try
            {
                CspParameters csp = new CspParameters();
                csp.Flags = CspProviderFlags.CreateEphemeralKey | CspProviderFlags.NoPrompt;
                using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider(2048, csp))
                {
                    rsa.FromXmlString(entry.PublicKeyXml);
                    return rsa.VerifyData(challenge, CryptoConfig.MapNameToOID("SHA256"), proof);
                }
            }
            catch
            {
                return false;
            }
        }
    }

    public static class SerialKeyHelper
    {
        private static readonly object SyncRoot = new object();
        private static readonly List<ISerialKeyProtocol> Protocols = new List<ISerialKeyProtocol>();
        private static readonly List<ISerialKeyProofVerifier> Verifiers = new List<ISerialKeyProofVerifier>();

        public static Func<ISerialKeyTransport> TransportFactory { get; set; } = () => new SerialPortTransport();

        static SerialKeyHelper()
        {
            RegisterProtocol(new ZskTextProtocolV1());
            RegisterVerifier(new HmacSha256ProofVerifier());
            RegisterVerifier(new RsaSha256ProofVerifier());
        }

        public static void RegisterProtocol(ISerialKeyProtocol protocol)
        {
            if (protocol == null) return;
            lock (SyncRoot)
            {
                Protocols.RemoveAll(x => string.Equals(x.Name, protocol.Name, StringComparison.OrdinalIgnoreCase));
                Protocols.Add(protocol);
            }
        }

        public static void RegisterVerifier(ISerialKeyProofVerifier verifier)
        {
            if (verifier == null) return;
            lock (SyncRoot)
            {
                Verifiers.RemoveAll(x => string.Equals(x.AuthType, verifier.AuthType, StringComparison.OrdinalIgnoreCase));
                Verifiers.Add(verifier);
            }
        }

        public static string[] GetAvailablePorts()
        {
            try
            {
                return SerialPort.GetPortNames().Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        public static SerialKeyEntry CreateHmacEntry(string id, byte[] secret, string deviceName = "")
        {
            if (string.IsNullOrWhiteSpace(id) || secret == null || secret.Length == 0) return null;
            byte[] encrypted = ProtectedData.Protect(secret, null, DataProtectionScope.CurrentUser);
            return new SerialKeyEntry
            {
                Id = id.Trim(),
                Protocol = "zsk-text-v1",
                AuthType = "hmac-sha256",
                ProtectedSecret = Convert.ToBase64String(encrypted),
                DeviceName = deviceName ?? ""
            };
        }

        public static SerialKeyEntry CreateRsaEntry(string id, string publicKeyXml, string deviceName = "")
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(publicKeyXml)) return null;
            return new SerialKeyEntry
            {
                Id = id.Trim(),
                Protocol = "zsk-text-v1",
                AuthType = "rsa-sha256",
                PublicKeyXml = publicKeyXml,
                DeviceName = deviceName ?? ""
            };
        }

        public static bool VerifySerialKey(out string keyId)
        {
            keyId = "";
            LockConfig config = LockScreenHelper.Load();
            if (!config.SerialKeyEnabled || config.SerialKeys == null || config.SerialKeys.Count == 0) return false;
            List<string> ports = new List<string>();
            if (!string.IsNullOrWhiteSpace(config.SerialPortName))
            {
                ports.Add(config.SerialPortName.Trim());
            }
            else
            {
                ports.AddRange(GetAvailablePorts());
            }
            if (ports.Count == 0) return false;

            List<ISerialKeyProtocol> protocolSnapshot;
            List<ISerialKeyProofVerifier> verifierSnapshot;
            lock (SyncRoot)
            {
                protocolSnapshot = Protocols.Where(x => string.IsNullOrEmpty(config.SerialProtocol) || string.Equals(x.Name, config.SerialProtocol, StringComparison.OrdinalIgnoreCase)).ToList();
                verifierSnapshot = Verifiers.ToList();
            }
            if (protocolSnapshot.Count == 0) return false;

            foreach (string portName in ports)
            {
                foreach (ISerialKeyProtocol protocol in protocolSnapshot)
                {
                    ISerialKeyTransport transport = null;
                    try
                    {
                        transport = TransportFactory();
                        if (transport == null) continue;
                        transport.Open(portName, config.SerialBaudRate);
                        byte[] challenge = RandomBytes(32);
                        SerialKeyResponse response;
                        string exchangeError;
                        if (!protocol.TryExchange(transport, challenge, out response, out exchangeError)) continue;
                        if (response == null || string.IsNullOrWhiteSpace(response.KeyId) || response.Proof == null || response.Proof.Length == 0) continue;
                        SerialKeyEntry entry = config.SerialKeys.FirstOrDefault(x =>
                            string.Equals(x.Id, response.KeyId, StringComparison.OrdinalIgnoreCase) &&
                            (string.IsNullOrEmpty(x.Protocol) || string.Equals(x.Protocol, protocol.Name, StringComparison.OrdinalIgnoreCase)));
                        if (entry == null) continue;
                        ISerialKeyProofVerifier verifier = verifierSnapshot.FirstOrDefault(x => string.Equals(x.AuthType, entry.AuthType, StringComparison.OrdinalIgnoreCase));
                        if (verifier == null) continue;
                        if (!verifier.Verify(entry, challenge, response.Proof)) continue;
                        keyId = entry.Id;
                        return true;
                    }
                    catch
                    {
                    }
                    finally
                    {
                        if (transport != null)
                        {
                            try { transport.Close(); }
                            catch { }
                            try { transport.Dispose(); }
                            catch { }
                        }
                    }
                }
            }
            return false;
        }

        public static string ToHex(byte[] data)
        {
            if (data == null) return "";
            StringBuilder builder = new StringBuilder(data.Length * 2);
            foreach (byte b in data) builder.Append(b.ToString("x2"));
            return builder.ToString();
        }

        public static byte[] TryHexDecode(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex) || (hex.Length & 1) != 0) return null;
            try
            {
                byte[] result = new byte[hex.Length / 2];
                for (int i = 0; i < result.Length; i++)
                {
                    result[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
                }
                return result;
            }
            catch
            {
                return null;
            }
        }

        public static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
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
    }
}