"""MIDI output: an IAC Driver bus (default), a virtual port, or a dry-run sink."""

from __future__ import annotations

import logging

log = logging.getLogger(__name__)

ALL_NOTES_OFF_CC = 123
ALL_SOUND_OFF_CC = 120


class MidiSink:
    name = "sink"

    def send(self, message: list[int]) -> None:  # pragma: no cover - interface
        raise NotImplementedError

    def close(self) -> None:
        pass


class DryRunSink(MidiSink):
    """Keeps messages in memory. Used by --dry-run and the tests."""

    name = "dry-run"

    def __init__(self) -> None:
        self.sent: list[list[int]] = []

    def send(self, message: list[int]) -> None:
        self.sent.append(list(message))


class RtMidiSink(MidiSink):
    def __init__(self, port_substring: str | None = "IAC", virtual_name: str | None = None) -> None:
        import rtmidi  # python-rtmidi; imported here so tests run without it

        self._out = rtmidi.MidiOut()
        if virtual_name:
            self._out.open_virtual_port(virtual_name)
            self.name = f"virtual port '{virtual_name}'"
            return
        ports = self._out.get_ports()
        match = next((i for i, p in enumerate(ports) if port_substring and port_substring.lower() in p.lower()), None)
        if match is None:
            listing = "\n  ".join(ports) or "(none)"
            raise SystemExit(
                f"No MIDI output port matching '{port_substring}'. Ports found:\n  {listing}\n"
                "Enable the IAC Driver in Audio MIDI Setup (see README), pass --port, or use --virtual."
            )
        self._out.open_port(match)
        self.name = ports[match]

    def send(self, message: list[int]) -> None:
        self._out.send_message(message)

    def close(self) -> None:
        self._out.close_port()
        del self._out


def note_message(channel: int, note: int, velocity: int) -> list[int]:
    if velocity > 0:
        return [0x90 | channel, note, velocity]
    return [0x80 | channel, note, 0]


def bend_message(channel: int, cents: int, range_semitones: float) -> list[int]:
    """Pitch bend that moves a note by `cents`, for a receiver whose full bend is `range_semitones`."""
    value = max(0, min(16383, 8192 + round(cents / 100 / range_semitones * 8192)))
    return [0xE0 | channel, value & 0x7F, value >> 7]


def panic(sink: MidiSink, held: set[tuple[int, int]]) -> None:
    """Release every held note, then send All Notes Off on each channel used (NFR-5)."""
    for ch, note in sorted(held):
        sink.send([0x80 | ch, note, 0])
    for ch in sorted({ch for ch, _ in held} or {0}):
        sink.send([0xB0 | ch, ALL_NOTES_OFF_CC, 0])
    held.clear()
