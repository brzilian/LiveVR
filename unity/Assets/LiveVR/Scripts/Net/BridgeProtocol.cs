using System;
using System.Buffers.Binary;
using System.Text;

namespace LiveVR.Net
{
    /// <summary>
    /// Wire format between the headset and the Mac bridge (UDP, little-endian).
    /// Keep in step with bridge/livevr_bridge/protocol.py.
    /// </summary>
    public static class BridgeProtocol
    {
        public const byte Version = 1;
        public const byte Note = 1, Ping = 2, Pong = 3, NoteAck = 4, Discover = 5, Hello = 6, Bye = 7;
        public const byte Connect = 8, ConnectAck = 9, PairAsk = 10, PairCode = 11, PairReply = 12;
        /// <summary>What a PAIR_REPLY says.</summary>
        public const byte PairTypeCode = 1, PairWrong = 2, PairNewCode = 3, PairOk = 4;
        public const byte FlagOffsetValid = 0x01;

        public const int NoteSize = 28, PingSize = 16, PongSize = 32, HeaderSize = 4, HelloSize = 8;
        public const int KeySize = 16, ConnectSize = HeaderSize + KeySize, ConnectAckSize = 5, PairAskSize = 8, CodeDigits = 6,
            PairCodeSize = 8 + CodeDigits, PairReplySize = 9 + KeySize;

        public const int DefaultNotesPort = 9000;
        public const int DefaultDiscoveryPort = 9002;
        public const int DefaultOscPort = 9010;

        static void Header(Span<byte> b, byte type)
        {
            b[0] = (byte)'L';
            b[1] = (byte)'V';
            b[2] = Version;
            b[3] = type;
        }

        public static byte[] PackNote(uint seq, long tPressUs, long clockOffsetUs, byte channel, byte note, byte velocity, byte flags)
        {
            var b = new byte[NoteSize];
            var s = b.AsSpan();
            Header(s, Note);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(4), seq);
            BinaryPrimitives.WriteInt64LittleEndian(s.Slice(8), tPressUs);
            BinaryPrimitives.WriteInt64LittleEndian(s.Slice(16), clockOffsetUs);
            b[24] = channel;
            b[25] = note;
            b[26] = velocity;
            b[27] = flags;
            return b;
        }

        public static byte[] PackPing(uint seq, long t0Us)
        {
            var b = new byte[PingSize];
            var s = b.AsSpan();
            Header(s, Ping);
            BinaryPrimitives.WriteUInt32LittleEndian(s.Slice(4), seq);
            BinaryPrimitives.WriteInt64LittleEndian(s.Slice(8), t0Us);
            return b;
        }

        public static byte[] PackHeaderOnly(byte type)
        {
            var b = new byte[HeaderSize];
            Header(b, type);
            return b;
        }

        /// <summary>"It is me": the key from pairing. The bridge ignores notes and pings until it has accepted one.</summary>
        public static byte[] PackConnect(byte[] key)
        {
            var b = new byte[ConnectSize];
            Header(b, Connect);
            Buffer.BlockCopy(key, 0, b, HeaderSize, KeySize);
            return b;
        }

        /// <summary>Asks the bridge to show a pairing code. A packet sent again keeps its seq.</summary>
        public static byte[] PackPairAsk(uint seq, string device)
        {
            var name = Encoding.UTF8.GetBytes(device);
            var b = new byte[PairAskSize + Math.Min(64, name.Length)];
            Header(b, PairAsk);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), seq);
            Buffer.BlockCopy(name, 0, b, PairAskSize, b.Length - PairAskSize);
            return b;
        }

        public static byte[] PackPairCode(uint seq, string code)
        {
            var b = new byte[PairCodeSize];
            Header(b, PairCode);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), seq);
            for (int i = 0; i < CodeDigits; i++) b[PairAskSize + i] = (byte)code[i];
            return b;
        }

        public static bool TryReadPairReply(byte[] data, int length, out uint seq, out byte status, out byte[] key)
        {
            seq = 0;
            status = 0;
            key = null;
            if (length < PairReplySize) return false;
            seq = BinaryPrimitives.ReadUInt32LittleEndian(new ReadOnlySpan<byte>(data, 4, 4));
            status = data[8];
            key = new byte[KeySize];
            Buffer.BlockCopy(data, 9, key, 0, KeySize);
            return true;
        }

        /// <summary>Returns the packet type, or 0 if the bytes are not a valid packet.</summary>
        public static byte PeekType(byte[] data, int length)
        {
            if (length < HeaderSize || data[0] != 'L' || data[1] != 'V' || data[2] != Version) return 0;
            return data[3];
        }

        /// <summary>PONG and NOTE_ACK share a layout: seq, then three i64 times.</summary>
        public static bool TryReadTimes(byte[] data, int length, out uint seq, out long a, out long b, out long c)
        {
            seq = 0; a = b = c = 0;
            if (length < PongSize) return false;
            var s = new ReadOnlySpan<byte>(data, 0, length);
            seq = BinaryPrimitives.ReadUInt32LittleEndian(s.Slice(4));
            a = BinaryPrimitives.ReadInt64LittleEndian(s.Slice(8));
            b = BinaryPrimitives.ReadInt64LittleEndian(s.Slice(16));
            c = BinaryPrimitives.ReadInt64LittleEndian(s.Slice(24));
            return true;
        }

        public static bool TryReadHello(byte[] data, int length, out int notesPort, out int oscPort, out string name, out string bridgeId)
        {
            notesPort = oscPort = 0;
            name = bridgeId = "";
            if (length < HelloSize) return false;
            var s = new ReadOnlySpan<byte>(data, 0, length);
            notesPort = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(4));
            oscPort = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(6));
            // The name, a zero byte, the bridge's id. A bridge from before pairing sends the name alone.
            var words = Encoding.UTF8.GetString(data, HelloSize, length - HelloSize).Split('\0');
            name = words[0];
            if (words.Length > 1) bridgeId = words[1];
            return true;
        }
    }
}
