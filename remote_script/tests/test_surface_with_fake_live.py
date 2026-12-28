"""Runs the real surface.py against a stand-in for Live's ControlSurface base class."""

import json
import socket
import sys
import types
from pathlib import Path
from types import SimpleNamespace as NS

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))


class FakeControlSurface:
    def __init__(self, c_instance):
        self.scheduled = []
        self.messages = []

    def schedule_message(self, ticks, fn):
        self.scheduled.append(fn)

    def show_message(self, msg):
        self.messages.append(msg)

    @property
    def song(self):
        # A property, as in Live 12's ableton.v2 ControlSurface.
        return self._song

    def disconnect(self):
        pass


def install_fake_live():
    for name in ["ableton", "ableton.v2", "ableton.v2.control_surface"]:
        sys.modules.setdefault(name, types.ModuleType(name))
    sys.modules["ableton.v2.control_surface"].ControlSurface = FakeControlSurface


KEY = "ab" * 16


@pytest.fixture(autouse=True)
def paired(tmp_path, monkeypatch):
    from LiveVR import pairing
    f = tmp_path / "paired.json"
    f.write_text(json.dumps({"bridge_id": "x", "devices": [{"name": "Quest 3", "key": KEY}]}))
    monkeypatch.setattr(pairing, "PATH", str(f))
    return f


def test_surface_ignores_headsets_that_are_not_paired(paired):
    install_fake_live()
    from LiveVR.surface import LiveVRSurface

    log = []
    surface = LiveVRSurface(None)
    song = NS(stop_all_clips=lambda: log.append("stop"))
    surface._song = song
    quest, other = ("192.168.1.30", 9011), ("192.168.1.31", 9011)
    try:
        surface._handle("/livevr/stop_all", [], quest)
        surface._handle("/livevr/ping", [1], quest)
        surface._handle("/livevr/hello", [9011, 8, 8], quest)          # an app from before pairing
        surface._handle("/livevr/hello", [9011, 8, 8, "00" * 16], quest)
        surface._handle("/livevr/stop_all", [], quest)
        assert log == [] and surface._headset is None
        surface._handle("/livevr/hello", [9011, 8, 8, KEY], quest)
        surface._handle("/livevr/stop_all", [], quest)
        assert log == ["stop"] and surface._headset == quest
        surface._handle("/livevr/hello", [9011, 8, 8, "00" * 16], other)  # doesn't push the paired one out
        surface._handle("/livevr/stop_all", [], other)
        assert log == ["stop"] and surface._headset == quest
        paired.write_text("not json")
        surface._handle("/livevr/hello", [9011, 8, 8, KEY], other)
        assert surface._headset == quest
    finally:
        surface.disconnect()


def test_surface_registers_headset_reports_state_and_fires_clips():
    install_fake_live()
    from LiveVR import osc
    from LiveVR.surface import LiveVRSurface

    fired = []
    c = NS(is_playing=False, is_triggered=False, is_recording=False, name="Beat", color=0x123456)
    s0 = NS(has_clip=True, clip=c, is_triggered=False, fire=lambda: fired.append((0, 0)))
    track = NS(name="Drums", color=0xFF0000, clip_slots=[s0], stop_all_clips=lambda: None)
    song = NS(visible_tracks=[track], scenes=[NS(fire=lambda: None)], tempo=120.0, is_playing=False,
              current_song_time=0.0, start_playing=lambda: None, stop_playing=lambda: None)

    surface = LiveVRSurface(None)
    surface._song = song
    headset = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    headset.bind(("127.0.0.1", 0))
    headset.settimeout(1.0)
    port = headset.getsockname()[1]
    try:
        dest = ("127.0.0.1", 9010)
        headset.sendto(osc.encode("/livevr/hello", port, 1, 1, KEY), dest)
        headset.sendto(osc.encode("/livevr/ping", 7), dest)
        headset.sendto(osc.encode("/livevr/clip/fire", 0, 0), dest)
        import time
        time.sleep(0.05)
        surface._tick()

        got = []
        headset.settimeout(0.2)
        try:
            while True:
                got.append(osc.decode(headset.recvfrom(2048)[0]))
        except socket.timeout:
            pass
        assert ("/livevr/pong", [7]) in got
        assert ("/livevr/track", [0, "Drums", 0xFF0000, 0, 0, 0]) in got
        assert ("/livevr/clip", [0, 0, 1, "Beat", 0x123456]) in got
        assert fired == [(0, 0)]
    finally:
        surface.disconnect()
        headset.close()


def test_surface_session_commands_and_ring_highlight():
    install_fake_live()
    from LiveVR import osc
    from LiveVR.surface import LiveVRSurface

    log = []

    def slot(name, has_clip):
        c = NS(is_playing=False, is_triggered=False, is_recording=False, name=name, color=1) if has_clip else None
        return NS(has_clip=has_clip, clip=c, is_triggered=False, fire=lambda: log.append(("fire", name)))

    armed = NS(name="Vox", color=2, arm=True, can_be_armed=True, clip_slots=[slot("vox-empty", False)],
               stop_all_clips=lambda: log.append("stop Vox"))
    plain = NS(name="Keys", color=3, arm=False, can_be_armed=True, clip_slots=[slot("keys-empty", False)],
               stop_all_clips=lambda: log.append("stop Keys"))
    tracks = [armed, plain] + [NS(name="T%d" % i, color=4, clip_slots=[slot("t%d" % i, True)],
                                  stop_all_clips=lambda: None) for i in range(10)]
    song = NS(visible_tracks=tracks, scenes=[NS(name="S", fire=lambda: log.append("scene"))],
              tempo=120.0, is_playing=False, current_song_time=0.0,
              stop_all_clips=lambda: log.append("stop all"))

    highlights = []
    surface = LiveVRSurface(None)
    surface._song = song
    surface._c_instance = NS(set_session_highlight=lambda *a: highlights.append(a))
    headset = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    headset.bind(("127.0.0.1", 0))
    port = headset.getsockname()[1]
    try:
        dest = ("127.0.0.1", 9010)
        for msg in [osc.encode("/livevr/hello", port, 8, 8, KEY),
                    osc.encode("/livevr/clip/fire", 0, 0),   # empty, armed: records
                    osc.encode("/livevr/clip/fire", 1, 0),   # empty, not armed: Live stops the track
                    osc.encode("/livevr/track/stop", 1),
                    osc.encode("/livevr/stop_all"),
                    osc.encode("/livevr/clip/delete", 0, 0),  # locked in Perform
                    osc.encode("/livevr/ring/move", 8, 0)]:
            headset.sendto(msg, dest)
        import time
        time.sleep(0.05)
        surface._tick()
        assert log == [("fire", "vox-empty"), ("fire", "keys-empty"), "stop Keys", "stop all"]
        assert surface._mirror.track_offset == 4  # 12 tracks, bank of 8: clamped to the last 8
        assert highlights[-1] == (4, 0, 8, 8, False)

        headset.sendto(osc.encode("/livevr/clip/fire", 0, 0), dest)  # now track 5 = "T2", has a clip
        time.sleep(0.05)
        surface._tick()
        assert log[-1] == ("fire", "t2")
    finally:
        surface.disconnect()
        headset.close()
    assert highlights[-1] == (-1, -1, -1, -1, False)
