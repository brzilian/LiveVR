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
        public const byte FlagOffsetValid = 0x01;
        /// <summary>Two more bytes follow the note: its own pitch bend.</summary>
        public const byte FlagBend = 0x02;

        public const int NoteSize = 28, PingSize = 16, PongSize = 32, HeaderSize = 4, HelloSize = 8;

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

        /// <summary>A note with a pitch bend of its own, in cents. The bridge sends the bend just before the note.</summary>
        public static byte[] PackBentNote(uint seq, long tPressUs, long clockOffsetUs, byte channel, byte note, byte velocity, byte flags, short cents)
        {
            var b = PackNote(seq, tPressUs, clockOffsetUs, channel, note, velocity, (byte)(flags | FlagBend));
            Array.Resize(ref b, NoteSize + 2);
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(NoteSize), cents);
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

        public static bool TryReadHello(byte[] data, int length, out int notesPort, out int oscPort, out string name)
        {
            notesPort = oscPort = 0;
            name = "";
            if (length < HelloSize) return false;
            var s = new ReadOnlySpan<byte>(data, 0, length);
            notesPort = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(4));
            oscPort = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(6));
            name = Encoding.UTF8.GetString(data, HelloSize, length - HelloSize);
            return true;
        }
    }
}
