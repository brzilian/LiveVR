"""The bridge loop: discovery replies, clock pings, notes to MIDI, latency log."""

from __future__ import annotations

import csv
import ipaddress
import logging
import selectors
import socket
import time
from dataclasses import dataclass, field
from pathlib import Path

from . import protocol as p
from .midi_out import MidiSink, note_message, panic
from .pairing import PairingCode, PairingStore
from .stats import summarize, verdict

log = logging.getLogger("livevr.bridge")


# bridge/logs, next to the package, so the log lands in the same place whatever
# folder the bridge is started from.
DEFAULT_LOG_DIR = Path(__file__).resolve().parent.parent / "logs"


def now_us() -> int:
    return time.perf_counter_ns() // 1000


def is_local(host: str) -> bool:
    ip = ipaddress.ip_address(host)
    return ip.is_private or ip.is_loopback or ip.is_link_local


@dataclass
class Client:
    """A paired headset that has said who it is, at the address it said it from."""
    name: str
    key: bytes
    last_packet_at: float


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
    pairing_file: Path | None = None  # None: the one Live's script reads


CSV_HEADER = [
    "seq", "note", "velocity", "t_press_us_headset", "clock_offset_us",
    "t_rx_us", "t_midi_us", "press_to_midi_ms", "bridge_ms", "source",
]


class Bridge:
    def __init__(self, config: BridgeConfig, sink: MidiSink) -> None:
        self.cfg = config
        self.sink = sink
        self.store = PairingStore(config.pairing_file)
        self.code = PairingCode()
        self.clients: dict[tuple[str, int], Client] = {}
        self._pair_reply: tuple[tuple[str, int], int, bytes] | None = None
        self._pair_name = "Headset"
        self._told: set[str] = set()  # addresses already reported as not paired
        self.held: dict[tuple[int, int], tuple[str, int]] = {}  # note -> who holds it
        self.latencies_ms: list[float] = []
        self.bridge_ms: list[float] = []
        self._looking: str | None = None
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
        client = self.clients.get(addr)
        if client is not None:
            client.last_packet_at = time.monotonic()

        if isinstance(pkt, (p.Note, p.Ping, p.Bye)):
            if client is None:
                self._report_stranger(addr)
            elif isinstance(pkt, p.Note):
                self._on_note(pkt, t_rx, addr, sock)
            elif isinstance(pkt, p.Ping):
                sock.sendto(p.Pong(pkt.seq, pkt.t0_us, t_rx, now_us()).pack(), addr)
            else:
                log.info("%s at %s said goodbye.", client.name, addr[0])
                self.release_all("headset left", addr)
        elif not is_local(addr[0]):
            log.debug("Ignoring %s: not on the local network", addr[0])
        elif isinstance(pkt, p.Discover):
            sock.sendto(p.Hello(self.cfg.notes_port, self.cfg.osc_port, self.cfg.name, self.store.bridge_id).pack(), addr)
            if self._looking != addr[0]:
                self._looking = addr[0]
                log.info("Headset at %s is looking for the bridge; replied.", addr[0])
        elif isinstance(pkt, p.Connect):
            sock.sendto(p.ConnectAck(self._connect(pkt.key, addr)).pack(), addr)
        elif isinstance(pkt, (p.PairAsk, p.PairCode)):
            self._pair(pkt, addr, sock)

    def _report_stranger(self, addr: tuple[str, int]) -> None:
        # Also what a paired headset is for a moment after the bridge was restarted.
        if addr[0] not in self._told:
            self._told.add(addr[0])
            log.info("Ignoring %s until it connects as a paired headset. If that doesn't happen, "
                     "the headset app may be older than this bridge.", addr[0])

    # -- pairing -----------------------------------------------------------

    def _connect(self, key: bytes, addr: tuple[str, int]) -> bool:
        name = self.store.find(key)
        if name is None:
            if self.clients.pop(addr, None):
                self.release_all("no longer paired", addr)
            if addr[0] not in self._told:
                self._told.add(addr[0])
                log.info("The headset at %s isn't paired with this Mac.", addr[0])
            return False
        if addr not in self.clients:
            # The app was started again: what it held on its old port is over.
            for old in [a for a, c in self.clients.items() if c.key == key]:
                self.release_all("headset connected again", old)
                del self.clients[old]
            log.info("%s connected from %s.", name, addr[0])
        self.clients[addr] = Client(name, key, time.monotonic())
        self._told.discard(addr[0])
        return True

    def _pair(self, pkt: p.PairAsk | p.PairCode, addr: tuple[str, int], sock: socket.socket) -> None:
        if self._pair_reply is not None and self._pair_reply[:2] == (addr, pkt.seq):
            sock.sendto(self._pair_reply[2], addr)  # our answer was lost; don't count the try twice
            return
        key = bytes(16)
        if isinstance(pkt, p.PairAsk):
            self._pair_name = "".join(c for c in pkt.device if c.isprintable()) or "Headset"
            if not self.code.active:
                self.code.make()
            self._show_code("A headset at %s wants to pair." % addr[0])
            status = p.PAIR_TYPE_CODE
        else:
            result = self.code.attempt(pkt.code)
            if result is None:
                return  # it asks again
            if result == "ok":
                key = self.store.add(self._pair_name)
                log.info("Paired with %s at %s. It connects by itself from now on.", self._pair_name, addr[0])
                status = p.PAIR_OK
            elif result == "wrong":
                log.info("That code was wrong.")
                status = p.PAIR_WRONG
            else:
                self._show_code("That code was wrong or too old. Here is a new one.")
                status = p.PAIR_NEW_CODE
        reply = p.PairReply(pkt.seq, status, key).pack()
        self._pair_reply = (addr, pkt.seq, reply)
        sock.sendto(reply, addr)

    def _show_code(self, why: str) -> None:
        code = self.code.code
        log.info("%s\n\n    Pairing code:  %s %s\n\n    Type it in the headset. It changes after 5 wrong tries.\n",
                 why, code[:3], code[3:])

    # -- notes -------------------------------------------------------------

    def _on_note(self, n: p.Note, t_rx: int, addr: tuple[str, int], sock: socket.socket) -> None:
        # The fast path: MIDI out first, everything else afterwards.
        self.sink.send(note_message(n.channel, n.note, n.velocity))
        t_midi = now_us()
        sock.sendto(p.NoteAck(n.seq, n.t_press_us, t_rx, t_midi).pack(), addr)

        key = (n.channel, n.note)
        if n.velocity:
            self.held[key] = addr
        else:
            self.held.pop(key, None)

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

    def release_all(self, why: str, addr: tuple[str, int] | None = None) -> None:
        """Lets go of every held note, or of those one headset holds."""
        notes = {n for n, by in self.held.items() if addr is None or by == addr}
        if notes:
            log.warning("Releasing %d held note(s): %s", len(notes), why)
            panic(self.sink, set(notes))
            for n in notes:
                self.held.pop(n, None)

    def check_dropout(self) -> None:
        now = time.monotonic()
        for addr in set(self.held.values()):
            client = self.clients.get(addr)
            if client is None or now - client.last_packet_at > self.cfg.dropout_s:
                self.release_all(f"no packets from the headset for {self.cfg.dropout_s:.1f} s", addr)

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
