using System;
using System.Collections.Generic;
using System.Text;

namespace LiveVR.Net
{
    /// <summary>
    /// Just enough OSC 1.0 for LiveVR: int32, float32 and string arguments, no bundles.
    /// Matches remote_script/LiveVR/osc.py.
    /// </summary>
    public static class Osc
    {
        public static byte[] Encode(string address, params object[] args)
        {
            var bytes = new List<byte>(64);
            WriteString(bytes, address);
            var tags = new StringBuilder(",");
            var payload = new List<byte>(32);
            foreach (var a in args)
            {
                switch (a)
                {
                    case int i:
                        tags.Append('i');
                        WriteBigEndian(payload, BitConverter.GetBytes(i));
                        break;
                    case float f:
                        tags.Append('f');
                        WriteBigEndian(payload, BitConverter.GetBytes(f));
                        break;
                    case string s:
                        tags.Append('s');
                        WriteString(payload, s);
                        break;
                    default:
                        throw new ArgumentException($"Unsupported OSC argument {a?.GetType()}");
                }
            }
            WriteString(bytes, tags.ToString());
            bytes.AddRange(payload);
            return bytes.ToArray();
        }

        public static bool TryDecode(byte[] data, int length, out string address, out List<object> args)
        {
            args = new List<object>();
            address = null;
            try
            {
                int pos = 0;
                address = ReadString(data, length, ref pos);
                if (!address.StartsWith("/")) return false;
                if (pos >= length) return true;
                string tags = ReadString(data, length, ref pos);
                for (int t = 1; t < tags.Length; t++)
                {
                    switch (tags[t])
                    {
                        case 'i':
                            args.Add(BitConverter.ToInt32(ReadBigEndian(data, length, ref pos), 0));
                            break;
                        case 'f':
                            args.Add(BitConverter.ToSingle(ReadBigEndian(data, length, ref pos), 0));
                            break;
                        case 's':
                            args.Add(ReadString(data, length, ref pos));
                            break;
                        case 'T': args.Add(1); break;
                        case 'F': args.Add(0); break;
                        default: return false;
                    }
                }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static int Int(List<object> args, int i, int fallback = 0) =>
            i < args.Count ? args[i] switch { int v => v, float f => (int)f, _ => fallback } : fallback;

        public static float Float(List<object> args, int i, float fallback = 0f) =>
            i < args.Count ? args[i] switch { float f => f, int v => v, _ => fallback } : fallback;

        public static string Str(List<object> args, int i) => i < args.Count ? args[i] as string ?? "" : "";

        static void WriteString(List<byte> into, string s)
        {
            var b = Encoding.UTF8.GetBytes(s);
            into.AddRange(b);
            int pad = 4 - b.Length % 4;
            for (int i = 0; i < pad; i++) into.Add(0);
        }

        static void WriteBigEndian(List<byte> into, byte[] b)
        {
            if (BitConverter.IsLittleEndian) Array.Reverse(b);
            into.AddRange(b);
        }

        static string ReadString(byte[] data, int length, ref int pos)
        {
            int end = Array.IndexOf(data, (byte)0, pos, length - pos);
            if (end < 0) throw new FormatException("unterminated OSC string");
            string s = Encoding.UTF8.GetString(data, pos, end - pos);
            pos = end + 1;
            pos += (4 - pos % 4) % 4;
            return s;
        }

        static byte[] ReadBigEndian(byte[] data, int length, ref int pos)
        {
            if (pos + 4 > length) throw new FormatException("truncated OSC argument");
            var b = new byte[4];
            Array.Copy(data, pos, b, 0, 4);
            pos += 4;
            if (BitConverter.IsLittleEndian) Array.Reverse(b);
            return b;
        }
    }
}
