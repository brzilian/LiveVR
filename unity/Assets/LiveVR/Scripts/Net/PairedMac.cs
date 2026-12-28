using System.Globalization;
using System.Net;
using UnityEngine;

namespace LiveVR.Net
{
    /// <summary>A Mac that answered the search.</summary>
    public sealed class FoundMac
    {
        /// <summary>The bridge's own id. Empty: a bridge from before pairing, which has to be updated first.</summary>
        public string Id;
        public string Name;
        public IPEndPoint Notes;
        public int OscPort;
        public float SeenAt;
        public bool CanPair => Id.Length > 0;
    }

    /// <summary>The Mac this headset is paired with, remembered between starts.</summary>
    public sealed class PairedMac
    {
        const string Prefix = "LiveVR.Mac.";

        public string Id, Name, Address;
        public int NotesPort, OscPort;
        /// <summary>The secret from pairing, in hex, as the Remote Script takes it.</summary>
        public string Key;

        public byte[] KeyBytes()
        {
            var b = new byte[BridgeProtocol.KeySize];
            for (int i = 0; i < b.Length; i++) b[i] = byte.Parse(Key.Substring(2 * i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return b;
        }

        public static string Hex(byte[] key)
        {
            var s = new System.Text.StringBuilder();
            foreach (byte b in key) s.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return s.ToString();
        }

        /// <summary>The remembered Mac, or null.</summary>
        public static PairedMac Load()
        {
            string Read(string name) => PlayerPrefs.GetString(Prefix + name, "");
            var mac = new PairedMac { Id = Read("Id"), Name = Read("Name"), Address = Read("Address"), Key = Read("Key") };
            bool whole = mac.Id.Length > 0 && mac.Key.Length == 2 * BridgeProtocol.KeySize && IPAddress.TryParse(mac.Address, out _) &&
                int.TryParse(Read("NotesPort"), NumberStyles.Integer, CultureInfo.InvariantCulture, out mac.NotesPort) &&
                int.TryParse(Read("OscPort"), NumberStyles.Integer, CultureInfo.InvariantCulture, out mac.OscPort);
            return whole ? mac : null;
        }

        public void Save()
        {
            void Write(string name, string value) => PlayerPrefs.SetString(Prefix + name, value);
            Write("Id", Id);
            Write("Name", Name);
            Write("Address", Address);
            Write("Key", Key);
            Write("NotesPort", NotesPort.ToString(CultureInfo.InvariantCulture));
            Write("OscPort", OscPort.ToString(CultureInfo.InvariantCulture));
            PlayerPrefs.Save();
        }
    }
}
