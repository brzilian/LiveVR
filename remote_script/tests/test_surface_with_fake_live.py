"""Runs the real surface.py against a stand-in for Live's ControlSurface base class."""

import socket
import sys
import types
from pathlib import Path
from types import SimpleNamespace as NS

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
        headset.sendto(osc.encode("/livevr/hello", port, 1, 1), dest)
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
        assert ("/livevr/track", [0, "Drums", 0xFF0000]) in got
        assert ("/livevr/clip", [0, 0, 1, "Beat", 0x123456]) in got
        assert fired == [(0, 0)]
    finally:
        surface.disconnect()
        headset.close()
