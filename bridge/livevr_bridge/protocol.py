"""Wire format between the headset and the bridge (UDP, little-endian).

Every packet starts with a 4-byte header: the magic b"LV", a version byte and a
type byte. Times are microseconds on the sender's own monotonic clock. The
headset works out the offset between its clock and the bridge's from PING/PONG
and sends that offset with each note, so the bridge can log a one-way latency
for every note in its own clock.

Keep this file in step with unity/Assets/LiveVR/Scripts/Net/BridgeProtocol.cs.
"""

from __future__ import annotations

import struct
from dataclasses import dataclass
from typing import Union

MAGIC = b"LV"
VERSION = 1

NOTE = 1
PING = 2
PONG = 3
NOTE_ACK = 4
DISCOVER = 5
HELLO = 6
BYE = 7

# Bit 0 of Note.flags: clock_offset_us holds a real estimate.
FLAG_OFFSET_VALID = 0x01
# Bit 1: two more bytes follow, the note's own pitch bend (Note.bend_cents).
FLAG_BEND = 0x02

_HEADER = struct.Struct("<2sBB")
_NOTE = struct.Struct("<2sBBIqqBBBB")       # 28 bytes
_BEND = struct.Struct("<h")                 # after a NOTE with FLAG_BEND: 30 bytes
_PING = struct.Struct("<2sBBIq")            # 16 bytes
_PONG = struct.Struct("<2sBBIqqq")          # 32 bytes (also NOTE_ACK)
_HELLO = struct.Struct("<2sBBHH")           # 8 bytes + UTF-8 name

DEFAULT_NOTES_PORT = 9000
DEFAULT_DISCOVERY_PORT = 9002
DEFAULT_OSC_PORT = 9010


class ProtocolError(ValueError):
    pass


@dataclass
class Note:
    seq: int
    t_press_us: int          # headset clock, when the press was detected
    clock_offset_us: int     # bridge clock minus headset clock, as estimated by the headset
    channel: int             # 0-15
    note: int                # 0-127
    velocity: int            # 0 means note off
    flags: int = 0
    bend_cents: int | None = None  # pitch bend for this note alone, 100 = a semitone up; None: leave the bend be

    @property
    def offset_valid(self) -> bool:
        return bool(self.flags & FLAG_OFFSET_VALID)

    def pack(self) -> bytes:
        bend = self.bend_cents is not None
        flags = self.flags & ~FLAG_BEND | (FLAG_BEND if bend else 0)
        packet = _NOTE.pack(MAGIC, VERSION, NOTE, self.seq, self.t_press_us,
                            self.clock_offset_us, self.channel, self.note,
                            self.velocity, flags)
        return packet + _BEND.pack(self.bend_cents) if bend else packet


@dataclass
class Ping:
    seq: int
    t0_us: int  # headset send time

    def pack(self) -> bytes:
        return _PING.pack(MAGIC, VERSION, PING, self.seq, self.t0_us)


@dataclass
class Pong:
    seq: int
    t0_us: int  # echoed headset send time
    t1_us: int  # bridge receive time
    t2_us: int  # bridge send time

    def pack(self) -> bytes:
        return _PONG.pack(MAGIC, VERSION, PONG, self.seq, self.t0_us, self.t1_us, self.t2_us)


@dataclass
class NoteAck:
    seq: int
    t_press_us: int  # echoed headset press time
    t_rx_us: int     # bridge receive time
    t_midi_us: int   # bridge time right after the MIDI message was handed to CoreMIDI

    def pack(self) -> bytes:
        return _PONG.pack(MAGIC, VERSION, NOTE_ACK, self.seq, self.t_press_us, self.t_rx_us, self.t_midi_us)


@dataclass
class Discover:
    def pack(self) -> bytes:
        return _HEADER.pack(MAGIC, VERSION, DISCOVER)


@dataclass
class Hello:
    notes_port: int
    osc_port: int
    name: str

    def pack(self) -> bytes:
        return _HELLO.pack(MAGIC, VERSION, HELLO, self.notes_port, self.osc_port) + self.name.encode("utf-8")[:64]


@dataclass
class Bye:
    def pack(self) -> bytes:
        return _HEADER.pack(MAGIC, VERSION, BYE)


Packet = Union[Note, Ping, Pong, NoteAck, Discover, Hello, Bye]


def unpack(data: bytes) -> Packet:
    if len(data) < _HEADER.size:
        raise ProtocolError("packet too short")
    magic, version, ptype = _HEADER.unpack_from(data)
    if magic != MAGIC:
        raise ProtocolError("bad magic")
    if version != VERSION:
        raise ProtocolError(f"unsupported version {version}")
    try:
        if ptype == NOTE:
            _, _, _, seq, t, off, ch, note, vel, flags = _NOTE.unpack_from(data)
            if ch > 15 or note > 127 or vel > 127:
                raise ProtocolError("note values out of range")
            bend = _BEND.unpack_from(data, _NOTE.size)[0] if flags & FLAG_BEND else None
            return Note(seq, t, off, ch, note, vel, flags & ~FLAG_BEND, bend)
        if ptype == PING:
            _, _, _, seq, t0 = _PING.unpack_from(data)
            return Ping(seq, t0)
        if ptype in (PONG, NOTE_ACK):
            _, _, _, seq, a, b, c = _PONG.unpack_from(data)
            return Pong(seq, a, b, c) if ptype == PONG else NoteAck(seq, a, b, c)
        if ptype == DISCOVER:
            return Discover()
        if ptype == HELLO:
            _, _, _, np_, op = _HELLO.unpack_from(data)
            return Hello(np_, op, data[_HELLO.size:].decode("utf-8", "replace"))
        if ptype == BYE:
            return Bye()
    except struct.error as exc:
        raise ProtocolError(f"truncated packet of type {ptype}") from exc
    raise ProtocolError(f"unknown packet type {ptype}")
