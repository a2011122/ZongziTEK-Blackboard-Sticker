using System.Collections.Generic;

namespace ZongziTEK_Blackboard_Sticker.Models
{
    public class TotpSecret
    {
        public string Id { get; set; } = "";
        public string Secret { get; set; } = "";
        public long LastStep { get; set; } = 0;
    }

    public class UsbKeyEntry
    {
        public string Id { get; set; } = "";
        public string PublicKeyXml { get; set; } = "";
        public string DiskModel { get; set; } = "";
        public string DiskSerialHash { get; set; } = "";
        public string DiskModelHash { get; set; } = "";
        public string DirectoryHash { get; set; } = "";
        public bool BoundDisk { get; set; } = false;
        public string CreatedAt { get; set; } = "";
    }

    public class SerialKeyEntry
    {
        public string Id { get; set; } = "";
        public string Protocol { get; set; } = "zsk-text-v1";
        public string AuthType { get; set; } = "hmac-sha256";
        public string PublicKeyXml { get; set; } = "";
        public string ProtectedSecret { get; set; } = "";
        public string DeviceName { get; set; } = "";
    }

    public class LockConfig
    {
        public string PinHash { get; set; } = "";
        public bool PinConfigured { get; set; } = false;
        public bool PinUsesLetters { get; set; } = false;
        public bool PinUsesSymbols { get; set; } = false;
        public string KeyboardSizeMode { get; set; } = "default";
        public double KeyboardWidth { get; set; } = 480;
        public double KeyboardHeight { get; set; } = 300;
        public List<TotpSecret> TotpSecrets { get; set; } = new List<TotpSecret>();
        public List<UsbKeyEntry> UsbKeys { get; set; } = new List<UsbKeyEntry>();
        public List<string> RevokedUsbKeyIds { get; set; } = new List<string>();
        public List<SerialKeyEntry> SerialKeys { get; set; } = new List<SerialKeyEntry>();
        public List<string> RecoveryHashes { get; set; } = new List<string>();
        public bool UsbBindDisk { get; set; } = true;
        public bool UsbBindDirectory { get; set; } = true;
        public bool SerialKeyEnabled { get; set; } = false;
        public string SerialPortName { get; set; } = "";
        public int SerialBaudRate { get; set; } = 115200;
        public string SerialProtocol { get; set; } = "zsk-text-v1";
        public bool FingerprintEnabled { get; set; } = false;
        public bool QrOtpEnabled { get; set; } = false;
        public int QrOtpSeconds { get; set; } = 60;
        public bool AutoLockOnExam { get; set; } = false;
        public bool BlockWinL { get; set; } = true;
        public bool BlockTaskManager { get; set; } = true;
        public bool UseUIAccess { get; set; } = true;

        public void Normalize()
        {
            TotpSecrets ??= new List<TotpSecret>();
            UsbKeys ??= new List<UsbKeyEntry>();
            RevokedUsbKeyIds ??= new List<string>();
            SerialKeys ??= new List<SerialKeyEntry>();
            RecoveryHashes ??= new List<string>();
            if (SerialBaudRate < 1200) SerialBaudRate = 115200;
            if (string.IsNullOrEmpty(SerialProtocol)) SerialProtocol = "zsk-text-v1";
            if (QrOtpSeconds < 30) QrOtpSeconds = 30;
            if (QrOtpSeconds > 300) QrOtpSeconds = 300;
            if (KeyboardSizeMode != "adaptive" && KeyboardSizeMode != "custom") KeyboardSizeMode = "default";
            if (double.IsNaN(KeyboardWidth) || double.IsInfinity(KeyboardWidth) || KeyboardWidth < 220) KeyboardWidth = 480;
            if (double.IsNaN(KeyboardHeight) || double.IsInfinity(KeyboardHeight) || KeyboardHeight < 150) KeyboardHeight = 300;
            if (KeyboardWidth > 1200) KeyboardWidth = 1200;
            if (KeyboardHeight > 800) KeyboardHeight = 800;
        }
    }
}