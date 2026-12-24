"""The bridge loop: discovery replies, clock pings, notes to MIDI, latency log."""

from __future__ import annotations

import csv
import logging
import selectors
import socket
import time
from dataclasses import dataclass, field
from pathlib import Path

from . import protocol as p
from .midi_out import MidiSink, bend_message, note_message, panic
from .stats import summarize, verdict

log = logging.getLogger("livevr.bridge")


# bridge/logs, next to the package, so the log lands in the same place whatever
# folder the bridge is started from.
DEFAULT_LOG_DIR = Path(__file__).resolve().parent.parent / "logs"


def now_us() -> int:
    return time.perf_counter_ns() // 1000


@dataclass
class BridgeConfig:
    host: str = "0.0.0.0"
    notes_port: int = p.DEFAULT_NOTES_PORT
    discovery_port: int = p.DEFAULT_DISCOVERY_PORT
    osc_port: int = p.DEFAULT_OSC_PORT
    name: str = field(default_factory=lambda: socket.gethostname().split(".")[0])
    # If no packet arrives from the headset for this long while notes are held,
    # release them all. The headset pings 5 times a second.
    dropout_s: float = 1.5
    log_dir: Path | None = DEFAULT_LOG_DIR
    summary_every: int = 20
    # Semitones at full pitch bend. 48 is the MPE standard's default for one note.
    bend_range: float = 48.0


CSV_HEADER = [
    "seq", "note", "velocity", "t_press_us_headset", "clock_offset_us",
    "t_rx_us", "t_midi_us", "press_to_midi_ms", "bridge_ms", "source",
]


class Bridge:
    def __init__(self, config: BridgeConfig, sink: MidiSink) -> None:
        self.cfg = config
        self.sink = sink
        self.held: set[tuple[int, int]] = set()
        self.latencies_ms: list[float] = []
        self.bridge_ms: list[float] = []
        self.last_packet_at = 0.0
        self.headset: tuple[str, int] | None = None
        self._csv_file = None
        self._csv = None
        self.csv_path: Path | None = None
        self._notes_seen = 0

        self.notes_sock = self._udp(config.notes_port)
        self.disc_sock = self._udp(config.discovery_port)

    def _udp(self, port: int) -> socket.socket:
        s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        s.bind((self.cfg.host, port))
        s.setblocking(False)
        return s

    # -- logging -----------------------------------------------------------

    def _open_csv(self) -> None:
        if self.cfg.log_dir is None or self._csv is not None:
            return
        self.cfg.log_dir.mkdir(parents=True, exist_ok=True)
        path = (self.cfg.log_dir / time.strftime("latency-%Y%m%d-%H%M%S.csv")).resolve()
        self.csv_path = path
        self._csv_file = open(path, "w", newline="")
        self._csv = csv.writer(self._csv_file)
        self._csv.writerow(CSV_HEADER)
        log.info("Logging every note to %s", path)

    def summary_line(self) -> str:
        s = summarize(self.latencies_ms)
        if not s["n"]:
            return "No timed notes yet."
        b = summarize(self.bridge_ms)
        return (f"{s['n']} note-ons | press->MIDI median {s['median']:.1f} ms, p95 {s['p95']:.1f} ms, "
                f"max {s['max']:.1f} ms | bridge itself median {b['median']:.2f} ms | {verdict(s)}")

    # -- packet handling ---------------------------------------------------

    def handle(self, data: bytes, addr: tuple[str, int], sock: socket.socket) -> None:
        t_rx = now_us()
        try:
            pkt = p.unpack(data)
        except p.ProtocolError as exc:
            log.debug("Ignoring packet from %s: %s", addr, exc)
            return
        self.last_packet_at = time.monotonic()

        if isinstance(pkt, p.Note):
            self._on_note(pkt, t_rx, addr, sock)
        elif isinstance(pkt, p.Ping):
            sock.sendto(p.Pong(pkt.seq, pkt.t0_us, t_rx, now_us()).pack(), addr)
        elif isinstance(pkt, p.Discover):
            sock.sendto(p.Hello(self.cfg.notes_port, self.cfg.osc_port, self.cfg.name).pack(), addr)
            if self.headset is None or self.headset[0] != addr[0]:
                log.info("Headset at %s is looking for the bridge; replied.", addr[0])
        elif isinstance(pkt, p.Bye):
            log.info("Headset at %s said goodbye.", addr[0])
            self.release_all("headset left")

    def _on_note(self, n: p.Note, t_rx: int, addr: tuple[str, int], sock: socket.socket) -> None:
        # The fast path: MIDI out first, everything else afterwards.
        # The bend goes first, so the note starts at its pitch instead of sliding there.
        if n.velocity and n.bend_cents is not None:
            self.sink.send(bend_message(n.channel, n.bend_cents, self.cfg.bend_range))
        self.sink.send(note_message(n.channel, n.note, n.velocity))
        t_midi = now_us()
        sock.sendto(p.NoteAck(n.seq, n.t_press_us, t_rx, t_midi).pack(), addr)

        key = (n.channel, n.note)
        if n.velocity:
            self.held.add(key)
        else:
            self.held.discard(key)
        if self.headset != addr:
            self.headset = addr
            log.info("Receiving notes from %s:%d", *addr)

        press_ms = (t_midi - (n.t_press_us + n.clock_offset_us)) / 1000.0 if n.offset_valid else None
        bridge_ms = (t_midi - t_rx) / 1000.0
        if n.velocity and press_ms is not None:
            self.latencies_ms.append(press_ms)
            self.bridge_ms.append(bridge_ms)
            self._notes_seen += 1
            if self._notes_seen % self.cfg.summary_every == 0:
                log.info(self.summary_line())

        self._open_csv()
        if self._csv is not None:
            self._csv.writerow([
                n.seq, n.note, n.velocity, n.t_press_us, n.clock_offset_us if n.offset_valid else "",
                t_rx, t_midi, f"{press_ms:.3f}" if press_ms is not None else "", f"{bridge_ms:.3f}",
                f"{addr[0]}:{addr[1]}",
            ])
            self._csv_file.flush()
        log.debug("note %s vel %s seq %s press->MIDI %s ms", n.note, n.velocity, n.seq,
                  f"{press_ms:.2f}" if press_ms is not None else "?")

    def release_all(self, why: str) -> None:
        if self.held:
            log.warning("Releasing %d held note(s): %s", len(self.held), why)
            panic(self.sink, self.held)

    def check_dropout(self) -> None:
        if self.held and time.monotonic() - self.last_packet_at > self.cfg.dropout_s:
            self.release_all(f"no packets from the headset for {self.cfg.dropout_s:.1f} s")

    # -- loop --------------------------------------------------------------

    def serve(self, stop_after_s: float | None = None) -> None:
        sel = selectors.DefaultSelector()
        sel.register(self.notes_sock, selectors.EVENT_READ)
        sel.register(self.disc_sock, selectors.EVENT_READ)
        deadline = time.monotonic() + stop_after_s if stop_after_s else None
        try:
            while deadline is None or time.monotonic() < deadline:
                for key, _ in sel.select(timeout=0.1):
                    sock: socket.socket = key.fileobj  # type: ignore[assignment]
                    while True:
                        try:
                            data, addr = sock.recvfrom(512)
                        except BlockingIOError:
                            break
                        self.handle(data, addr, sock)
                self.check_dropout()
        finally:
            sel.close()

    def close(self) -> None:
        self.release_all("bridge shutting down")
        for s in (self.notes_sock, self.disc_sock):
            s.close()
        if self._csv_file:
            self._csv_file.close()
        self.sink.close()
