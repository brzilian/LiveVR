import socket
import threading
import time

import pytest

from livevr_bridge import protocol as p
from livevr_bridge.clocksync import ClockSync
from livevr_bridge.midi_out import DryRunSink, note_message
from livevr_bridge.pairing import TRY_EVERY_S, PairingCode, PairingStore
from livevr_bridge.server import Bridge, BridgeConfig
from livevr_bridge.stats import percentile, summarize, verdict


def test_round_trip_every_packet():
    for pkt in [
        p.Note(7, 123456789, -42, 9, 36, 100, p.FLAG_OFFSET_VALID),
        p.Ping(3, 99),
        p.Pong(3, 99, 100, 101),
        p.NoteAck(7, 1, 2, 3),
        p.Discover(),
        p.Hello(9000, 9010, "studio-mac"),
        p.Hello(9000, 9010, "studio-mac", "0123456789abcdef"),
        p.Bye(),
        p.Connect(bytes(range(16))),
        p.ConnectAck(True),
        p.PairAsk(5, "Quest 3"),
        p.PairCode(6, "482163"),
        p.PairReply(6, p.PAIR_OK, bytes(range(16))),
    ]:
        assert p.unpack(pkt.pack()) == pkt


def test_sizes_match_csharp():
    # BridgeProtocol.cs uses the same fixed sizes.
    assert len(p.Note(0, 0, 0, 0, 0, 0).pack()) == 28
    assert len(p.Ping(0, 0).pack()) == 16
    assert len(p.Pong(0, 0, 0, 0).pack()) == 32
    assert len(p.Discover().pack()) == 4
    assert len(p.Connect(bytes(16)).pack()) == 20
    assert len(p.ConnectAck(True).pack()) == 5
    assert len(p.PairCode(0, "000000").pack()) == 14
    assert len(p.PairReply(0, 1).pack()) == 25


def test_known_bytes_for_cross_language_check():
    # The same vector is asserted in the C# protocol test.
    raw = p.Note(1, 2, -3, 4, 60, 127, 1).pack()
    assert raw.hex() == "4c560101010000000200000000000000fdffffffffffffff043c7f01"


@pytest.mark.parametrize("bad", [b"", b"XX\x01\x01", b"LV\x09\x01", b"LV\x01\x63", b"LV\x01\x01\x00"])
def test_rejects_bad_packets(bad):
    with pytest.raises(p.ProtocolError):
        p.unpack(bad)


def test_clock_sync_prefers_lowest_rtt():
    c = ClockSync()
    # True offset 1000 us; symmetric 2 ms path, then an asymmetric slow sample.
    c.add(0, 2000, 2000, 2000)        # rtt 2000, offset 1000
    c.add(10_000, 21_000, 21_000, 18_000)  # rtt 8000, offset 7000 (bad)
    assert c.offset_us == 1000
    assert c.best().rtt_us == 2000


def test_stats():
    assert percentile([1, 2, 3, 4], 50) == 2.5
    s = summarize([10.0] * 19 + [40.0])
    assert s["median"] == 10.0
    assert verdict(s).startswith("PASS")
    assert verdict(summarize([25.0, 25.0])).startswith("FAIL")


def test_note_message():
    assert note_message(0, 36, 100) == [0x90, 36, 100]
    assert note_message(9, 36, 0) == [0x89, 36, 0]


@pytest.fixture
def running_bridge(tmp_path):
    sink = DryRunSink()
    cfg = BridgeConfig(host="127.0.0.1", notes_port=0, discovery_port=0, log_dir=tmp_path, dropout_s=0.3,
                       pairing_file=tmp_path / "paired.json")
    bridge = Bridge(cfg, sink)
    cfg.notes_port = bridge.notes_sock.getsockname()[1]
    cfg.discovery_port = bridge.disc_sock.getsockname()[1]
    t = threading.Thread(target=bridge.serve, kwargs={"stop_after_s": 3.0}, daemon=True)
    t.start()
    yield bridge, sink, tmp_path
    t.join()
    bridge.close()


def _client():
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    s.bind(("127.0.0.1", 0))
    s.settimeout(1.0)
    return s


def _ask(c, dest, pkt):
    c.sendto(pkt.pack(), dest)
    return p.unpack(c.recvfrom(512)[0])


def _silent(c):
    c.settimeout(0.15)
    try:
        c.recvfrom(512)
        return False
    except socket.timeout:
        return True
    finally:
        c.settimeout(1.0)


def test_only_a_paired_headset_gets_in(running_bridge):
    bridge, sink, tmp = running_bridge
    c, dest = _client(), ("127.0.0.1", bridge.cfg.notes_port)
    note = p.Note(1, 0, 0, 0, 36, 100)

    # A stranger: no notes, no answers.
    c.sendto(note.pack(), dest)
    c.sendto(p.Ping(1, 1).pack(), dest)
    assert _silent(c) and not sink.sent
    assert _ask(c, dest, p.Connect(bytes(16))) == p.ConnectAck(False)

    assert _ask(c, dest, p.PairAsk(1, "Quest 3")).status == p.PAIR_TYPE_CODE
    code = bridge.code.code
    wrong = "000000" if code != "000000" else "111111"
    assert _ask(c, dest, p.PairCode(2, wrong)).status == p.PAIR_WRONG
    assert _ask(c, dest, p.PairCode(2, wrong)).status == p.PAIR_WRONG  # sent again: counted once
    assert bridge.code._left == 4
    c.sendto(p.PairCode(3, code).pack(), dest)
    assert _silent(c)  # too soon after a wrong one, so not looked at
    time.sleep(TRY_EVERY_S)
    reply = _ask(c, dest, p.PairCode(3, code))
    assert reply.status == p.PAIR_OK and any(reply.key)

    c.sendto(note.pack(), dest)
    assert _silent(c) and not sink.sent  # has a key, but hasn't connected with it
    assert _ask(c, dest, p.Connect(reply.key)) == p.ConnectAck(True)
    assert isinstance(_ask(c, dest, note), p.NoteAck)

    # The app starts again on another port: the old one is out, and its note is let go.
    again = _client()
    assert _ask(again, dest, p.Connect(reply.key)) == p.ConnectAck(True)
    assert not bridge.held and [0x80, 36, 0] in sink.sent
    c.sendto(p.Ping(9, 1).pack(), dest)
    assert _silent(c)
    # Kept for the next start, and only this user can read it.
    assert PairingStore(tmp / "paired.json").find(reply.key) == "Quest 3"
    assert (tmp / "paired.json").stat().st_mode & 0o077 == 0


def test_one_silent_headset_does_not_hide_behind_another(running_bridge):
    bridge, sink, _ = running_bridge
    dest = ("127.0.0.1", bridge.cfg.notes_port)
    a, b = _client(), _client()
    _ask(a, dest, p.Connect(bridge.store.add("A")))
    _ask(b, dest, p.Connect(bridge.store.add("B")))
    _ask(a, dest, p.Note(1, 0, 0, 0, 40, 100))
    for i in range(8):
        _ask(b, dest, p.Ping(i, 0))
        time.sleep(0.08)
    assert not bridge.held and [0x80, 40, 0] in sink.sent


def test_the_code_wears_out():
    now = [0.0]
    code = PairingCode(clock=lambda: now[0])
    first = code.make()
    for left in range(5):
        now[0] += 2
        assert code.attempt("x") == ("wrong" if left < 4 else "new")
    now[0] += 2
    assert code.code != first or code.make()
    good = code.code
    assert code.attempt(good) == "ok"
    assert not code.active
    good = code.make()
    now[0] += 3600
    assert code.attempt(good) == "new"  # too old


def test_end_to_end_note_ping_discovery_and_dropout(running_bridge):
    bridge, sink, log_dir = running_bridge
    c = _client()
    dest = ("127.0.0.1", bridge.cfg.notes_port)

    c.sendto(p.Discover().pack(), ("127.0.0.1", bridge.cfg.discovery_port))
    hello = p.unpack(c.recvfrom(512)[0])
    assert isinstance(hello, p.Hello) and hello.notes_port == bridge.cfg.notes_port

    assert hello.bridge_id == bridge.store.bridge_id
    assert _ask(c, dest, p.Connect(bridge.store.add("Quest 3"))) == p.ConnectAck(True)

    c.sendto(p.Ping(1, 555).pack(), dest)
    pong = p.unpack(c.recvfrom(512)[0])
    assert isinstance(pong, p.Pong) and pong.t0_us == 555 and pong.t2_us >= pong.t1_us

    # Same machine, same clock: offset 0 is exact.
    t_press = time.perf_counter_ns() // 1000
    c.sendto(p.Note(10, t_press, 0, 0, 36, 100, p.FLAG_OFFSET_VALID).pack(), dest)
    ack = p.unpack(c.recvfrom(512)[0])
    assert isinstance(ack, p.NoteAck) and ack.seq == 10
    assert sink.sent[-1] == [0x90, 36, 100]
    # The bridge sends the ack before it records the latency (fast path first), and it
    # runs on another thread here, so give it a moment to finish recording.
    deadline = time.monotonic() + 1.0
    while not bridge.latencies_ms and time.monotonic() < deadline:
        time.sleep(0.005)
    assert 0 <= bridge.latencies_ms[-1] < 50
    assert (0, 36) in bridge.held

    # Go quiet with the note held: the bridge must release it (NFR-5).
    time.sleep(0.6)
    assert [0x80, 36, 0] in sink.sent
    assert [0xB0, 123, 0] in sink.sent
    assert not bridge.held
    assert list(log_dir.glob("latency-*.csv"))
