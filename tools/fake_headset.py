#!/usr/bin/env python3
"""Pretend to be the headset: find the bridge, sync clocks, tap a pad N times.

Use it to check the bridge, the IAC bus and Live before the Quest is involved,
and to measure the network leg from another machine on the same Wi-Fi.

    python3 tools/fake_headset.py                 # find the bridge by broadcast
    python3 tools/fake_headset.py --host 192.168.1.20 --taps 200 --rate 8

On the bridge's own Mac it pairs itself. From another computer it asks for the code.
"""

from __future__ import annotations

import argparse
import socket
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "bridge"))

from livevr_bridge import protocol as p  # noqa: E402
from livevr_bridge.clocksync import ClockSync  # noqa: E402
from livevr_bridge.pairing import PairingStore  # noqa: E402
from livevr_bridge.stats import summarize, verdict  # noqa: E402


def now_us() -> int:
    return time.perf_counter_ns() // 1000


def discovery_targets() -> list[str]:
    """Where to send the discovery packet: this Mac first, then the local subnet.

    macOS often refuses the limited broadcast 255.255.255.255 with "No route to
    host" (Errno 65), so the /24 subnet broadcast of the outgoing interface is
    tried too. Any target that fails is skipped.
    """
    targets = ["127.0.0.1"]
    try:
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as s:
            s.connect(("10.255.255.255", 1))  # sends nothing; picks the outgoing interface
            ip = s.getsockname()[0]
        if not ip.startswith("127."):
            targets.append(ip.rsplit(".", 1)[0] + ".255")
    except OSError:
        pass
    targets.append("255.255.255.255")
    return targets


def discover(sock: socket.socket, port: int, timeout_s: float = 5.0) -> tuple[str, p.Hello]:
    sock.setsockopt(socket.SOL_SOCKET, socket.SO_BROADCAST, 1)
    targets = discovery_targets()
    end = time.monotonic() + timeout_s
    while time.monotonic() < end:
        for target in targets:
            try:
                sock.sendto(p.Discover().pack(), (target, port))
            except OSError:
                pass  # e.g. Errno 65 for 255.255.255.255 on macOS; the other targets may work
        sock.settimeout(0.5)
        try:
            data, addr = sock.recvfrom(512)
        except socket.timeout:
            continue
        except OSError:
            continue
        try:
            pkt = p.unpack(data)
        except p.ProtocolError:
            continue
        if isinstance(pkt, p.Hello):
            return addr[0], pkt
    raise SystemExit(
        "No bridge answered. Is it running? If it is on another machine, pass its IP with --host.\n"
        "On macOS, also check System Settings > Privacy & Security > Local Network for Terminal."
    )


def recv_until(sock: socket.socket, want_type: type, seq: int, timeout_s: float):
    """Wait for a reply of want_type with this seq. Returns (packet, t_receive_us) or (None, None)."""
    end = time.monotonic() + timeout_s
    while True:
        left = end - time.monotonic()
        if left <= 0:
            return None, None
        sock.settimeout(left)
        try:
            data, _ = sock.recvfrom(512)
        except socket.timeout:
            return None, None
        t = now_us()
        pkt = p.unpack(data)
        if isinstance(pkt, want_type) and pkt.seq == seq:
            return pkt, t


def ask(sock: socket.socket, dest: tuple[str, int], pkt, want_type: type, timeout_s: float = 5.0):
    """Send until there is an answer of want_type."""
    end = time.monotonic() + timeout_s
    while time.monotonic() < end:
        sock.sendto(pkt.pack(), dest)
        sock.settimeout(0.5)
        try:
            reply = p.unpack(sock.recvfrom(512)[0])
        except (OSError, p.ProtocolError):
            continue
        if isinstance(reply, want_type) and getattr(reply, "seq", None) == getattr(pkt, "seq", None):
            return reply
    raise SystemExit("The bridge doesn't answer. Is it running, and is it this version?")


def connect(sock: socket.socket, dest: tuple[str, int]) -> None:
    if ask(sock, dest, p.Connect(PairingStore().key_for("Test tools on this Mac")), p.ConnectAck).ok:
        return
    seq = 1
    reply = ask(sock, dest, p.PairAsk(seq, socket.gethostname()), p.PairReply)
    while reply.status != p.PAIR_OK:
        code = "".join(input("Pairing code shown by the bridge: ").split())
        if len(code) != 6 or not code.isdigit():
            print("It has six digits.")
            continue
        seq += 1
        reply = ask(sock, dest, p.PairCode(seq, code), p.PairReply)
        if reply.status != p.PAIR_OK:
            print("That is not the code.")
    if not ask(sock, dest, p.Connect(reply.key), p.ConnectAck).ok:
        raise SystemExit("The bridge didn't accept the key it just gave.")


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--host", help="bridge IP (default: find it by broadcast)")
    ap.add_argument("--notes-port", type=int, default=p.DEFAULT_NOTES_PORT)
    ap.add_argument("--discovery-port", type=int, default=p.DEFAULT_DISCOVERY_PORT)
    ap.add_argument("--taps", type=int, default=100)
    ap.add_argument("--rate", type=float, default=4.0, help="taps per second")
    ap.add_argument("--note", type=int, default=36)
    ap.add_argument("--velocity", type=int, default=100)
    ap.add_argument("--hold", type=float, default=0.08, help="seconds between note on and off")
    args = ap.parse_args()

    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.bind(("0.0.0.0", 0))
    if args.host:
        host, notes_port = args.host, args.notes_port
    else:
        host, hello = discover(sock, args.discovery_port)
        notes_port = hello.notes_port
        print(f"Found bridge '{hello.name}' at {host} (notes {hello.notes_port}, OSC {hello.osc_port})")
    dest = (host, notes_port)

    connect(sock, dest)
    sync = ClockSync()
    for seq in range(20):
        t0 = now_us()
        sock.sendto(p.Ping(seq, t0).pack(), dest)
        pong, t3 = recv_until(sock, p.Pong, seq, 0.5)
        if pong:
            sync.add(pong.t0_us, pong.t1_us, pong.t2_us, t3)
        time.sleep(0.02)
    if not sync.valid:
        raise SystemExit("No PONG from the bridge: check the IP and that UDP port %d is open." % notes_port)
    best = sync.best()
    print(f"Clock sync: offset {sync.offset_us} us, best RTT {best.rtt_us / 1000:.2f} ms")

    one_way, rtt, lost = [], [], 0
    seq = 1000
    for i in range(args.taps):
        seq += 1
        t_press = now_us()
        sock.sendto(p.Note(seq, t_press, sync.offset_us, 0, args.note, args.velocity, p.FLAG_OFFSET_VALID).pack(), dest)
        ack, t_back = recv_until(sock, p.NoteAck, seq, 0.25)
        if ack:
            one_way.append((ack.t_midi_us - (t_press + sync.offset_us)) / 1000.0)
            rtt.append((t_back - t_press) / 1000.0)
        else:
            lost += 1
        time.sleep(args.hold)
        seq += 1
        sock.sendto(p.Note(seq, now_us(), sync.offset_us, 0, args.note, 0, p.FLAG_OFFSET_VALID).pack(), dest)
        # Keep the clock estimate fresh, as the headset does.
        t0 = now_us()
        sock.sendto(p.Ping(i, t0).pack(), dest)
        pong, t3 = recv_until(sock, p.Pong, i, 0.25)
        if pong:
            sync.add(pong.t0_us, pong.t1_us, pong.t2_us, t3)
        time.sleep(max(0.0, 1.0 / args.rate - args.hold))

    sock.sendto(p.Bye().pack(), dest)
    s = summarize(one_way)
    r = summarize(rtt)
    print(f"\n{s['n']} taps acknowledged, {lost} lost")
    print(f"send -> MIDI out (one way): median {s['median']:.2f} ms, p95 {s['p95']:.2f} ms, max {s['max']:.2f} ms")
    print(f"round trip:                 median {r['median']:.2f} ms, p95 {r['p95']:.2f} ms")
    print(f"Network leg against the Phase 0 gate: {verdict(s)}")


if __name__ == "__main__":
    main()
