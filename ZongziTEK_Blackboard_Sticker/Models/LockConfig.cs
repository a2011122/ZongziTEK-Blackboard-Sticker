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
        public string SecretHash { get; set; } = "";
    }

    public class LockConfig
    {
        public string PinHash { get; set; } = "";
        public List<TotpSecret> TotpSecrets { get; set; } = new List<TotpSecret>();
        public List<UsbKeyEntry> UsbKeys { get; set; } = new List<UsbKeyEntry>();
        public bool AutoLockOnExam { get; set; } = false;

        public void Normalize()
        {
            TotpSecrets ??= new List<TotpSecret>();
            UsbKeys ??= new List<UsbKeyEntry>();
        }
    }
}