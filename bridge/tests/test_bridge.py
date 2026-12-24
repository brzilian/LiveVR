import socket
import threading
import time

import pytest

from livevr_bridge import protocol as p
from livevr_bridge.clocksync import ClockSync
from livevr_bridge.midi_out import DryRunSink, bend_message, note_message
from livevr_bridge.server import Bridge, BridgeConfig
from livevr_bridge.stats import percentile, summarize, verdict


def test_round_trip_every_packet():
    for pkt in [
        p.Note(7, 123456789, -42, 9, 36, 100, p.FLAG_OFFSET_VALID),
        p.Note(8, 1, 2, 3, 36, 100, p.FLAG_OFFSET_VALID, -1200),
        p.Note(9, 1, 2, 3, 36, 100, 0, 0),
        p.Ping(3, 99),
        p.Pong(3, 99, 100, 101),
        p.NoteAck(7, 1, 2, 3),
        p.Discover(),
        p.Hello(9000, 9010, "studio-mac"),
        p.Bye(),
    ]:
        assert p.unpack(pkt.pack()) == pkt


def test_sizes_match_csharp():
    # BridgeProtocol.cs uses the same fixed sizes.
    assert len(p.Note(0, 0, 0, 0, 0, 0).pack()) == 28
    assert len(p.Ping(0, 0).pack()) == 16
    assert len(p.Pong(0, 0, 0, 0).pack()) == 32
    assert len(p.Discover().pack()) == 4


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



def test_bend_message():
    assert bend_message(1, 0, 48) == [0xE1, 0, 64]
    assert bend_message(2, 4800, 48) == [0xE2, 127, 127]
    assert bend_message(2, -4800, 48) == [0xE2, 0, 0]
    # An octave up of 48 semitones is a quarter of the way: 8192 + 2048.
    assert bend_message(15, 1200, 48) == [0xEF, 0, 80]


def test_bent_note_sends_its_bend_first_and_only_when_it_starts():
    bridge = Bridge(BridgeConfig(host="127.0.0.1", notes_port=0, discovery_port=0, log_dir=None), DryRunSink())
    try:
        me = bridge.notes_sock.getsockname()
        for note in [p.Note(1, 0, 0, 1, 36, 100, 0, 1200), p.Note(2, 0, 0, 1, 36, 0), p.Note(3, 0, 0, 0, 36, 100)]:
            bridge.handle(note.pack(), me, bridge.notes_sock)
        assert bridge.sink.sent == [[0xE1, 0, 80], [0x91, 36, 100], [0x81, 36, 0], [0x90, 36, 100]]
    finally:
        bridge.close()


def test_a_bridge_from_before_bends_still_reads_the_note():
    # It took the first 28 bytes and ignored the rest: the drum plays at its own pitch.
    raw = p.Note(1, 2, -3, 4, 60, 127, 1, 500).pack()
    assert len(raw) == 30 and raw[:27] == p.Note(1, 2, -3, 4, 60, 127, 1).pack()[:27]


@pytest.fixture
def running_bridge(tmp_path):
    sink = DryRunSink()
    cfg = BridgeConfig(host="127.0.0.1", notes_port=0, discovery_port=0, log_dir=tmp_path, dropout_s=0.3)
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


def test_end_to_end_note_ping_discovery_and_dropout(running_bridge):
    bridge, sink, log_dir = running_bridge
    c = _client()
    dest = ("127.0.0.1", bridge.cfg.notes_port)

    c.sendto(p.Discover().pack(), ("127.0.0.1", bridge.cfg.discovery_port))
    hello = p.unpack(c.recvfrom(512)[0])
    assert isinstance(hello, p.Hello) and hello.notes_port == bridge.cfg.notes_port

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
