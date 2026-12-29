"""The mixer: what the mirror reports, and what the surface's mixer commands do to the set."""

import sys
from pathlib import Path
from types import SimpleNamespace as NS

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from LiveVR.state import SetMirror  # noqa: E402
from test_surface_with_fake_live import install_fake_live  # noqa: E402


class Param:
    def __init__(self, value, low, high, enabled=True):
        self._value, self.min, self.max, self.is_enabled = value, low, high, enabled

    @property
    def value(self):
        return self._value

    @value.setter
    def value(self, v):
        if not self.is_enabled or not self.min <= v <= self.max:
            raise RuntimeError("Live refuses this")
        self._value = v

    def str_for_value(self, v):
        return "%.2f!" % v


class Track:
    """Like Live, raises for things this kind of track does not have."""

    def __init__(self, name, audio=True, armable=True):
        self.name, self.color, self.clip_slots = name, 1, []
        self.has_audio_output, self.can_be_armed = audio, armable
        self.mute = self.solo = self.muted_via_solo = False
        self._arm = False
        self._meter = 0.0
        self.mixer_device = NS(volume=Param(0.85, 0.0, 1.0), panning=Param(0.0, -1.0, 1.0),
                               sends=[Param(0.0, 0.0, 1.0), Param(0.4, 0.0, 1.0)])

    @property
    def arm(self):
        return self._arm

    @arm.setter
    def arm(self, v):
        if not self.can_be_armed:
            raise RuntimeError("can't be armed")
        self._arm = v

    @property
    def output_meter_left(self):
        if not self.has_audio_output:
            raise RuntimeError("no audio output")
        return self._meter

    output_meter_right = output_meter_left


class Master:
    """No mute, solo or arm at all."""

    def __init__(self):
        self.mixer_device = NS(volume=Param(0.8, 0.0, 1.0), panning=Param(0.0, -1.0, 1.0))
        self.output_meter_left, self.output_meter_right = 0.25, 0.5


@pytest.fixture
def song():
    tracks = [Track("Drums"), Track("Bass"), Track("Empty MIDI", audio=False), Track("Group", armable=False)]
    return NS(visible_tracks=tracks, tracks=tracks, return_tracks=[Track("A-Reverb", armable=False), Track("B-Delay", armable=False)], scenes=[],
              master_track=Master(), exclusive_solo=True, exclusive_arm=True,
              tempo=120.0, is_playing=False, current_song_time=0.0)


@pytest.fixture
def surface(song):
    install_fake_live()
    from LiveVR.surface import LiveVRSurface
    s = LiveVRSurface(None)
    s._song = song
    s.sent = []
    s._headset = ("127.0.0.1", 9)
    s._allowed[s._headset] = "test"
    s._send = lambda address, args: s.sent.append((address, args))
    yield s
    s.disconnect()


def do(surface, what, *args):
    surface._handle("/livevr/mixer/" + what, list(args), ("127.0.0.1", 9))


def test_mirror_reports_strips_and_master_then_only_changes(song):
    m = SetMirror(3, 1)
    first = list(m.mixer(song))
    assert first[0] == ("/livevr/mixer", [0, 0.85, "0.85!", 0.0, "0.00!", 0, 0, 0])
    assert first[2][1][:3] == [2, -1.0, ""]  # a MIDI track without an instrument has no fader
    assert first[3][1][:3] == [3, 0.8, "0.80!"]  # the master comes after the last column
    assert list(m.mixer(song)) == []
    song.visible_tracks[1].mute = True
    song.visible_tracks[0].mixer_device.volume.value = 0.5
    assert [a[1][0] for a in m.mixer(song)] == [0, 1]


def test_mirror_follows_the_window_and_skips_missing_tracks(song):
    m = SetMirror(8, 1)
    assert [args[0] for _, args in m.mixer(song)] == [0, 1, 2, 3, 8]
    m = SetMirror(2, 1)
    list(m.mixer(song))
    song.visible_tracks[2].solo = True
    m.move(2, 0, 4, 0)
    changed = {args[0]: args for _, args in m.mixer(song)}
    assert changed[0][6] == 1


def test_meters_in_one_message_and_only_when_they_move(song):
    m = SetMirror(5, 1)
    song.visible_tracks[0]._meter = 0.7
    assert m.meters(song) == [0.7, 0.0, -1.0, 0.0, -1.0, 0.5]
    assert m.meters(song) is None


def test_volume_and_pan_are_clamped_and_reach_the_right_track(surface, song):
    surface._mirror.track_offset = 1  # commands use set positions, whatever the window shows
    do(surface, "volume", 0, 0.5)
    do(surface, "pan", 1, -1.4)
    do(surface, "volume", -1, 0.7)
    assert song.tracks[0].mixer_device.volume.value == 0.5
    assert song.tracks[1].mixer_device.panning.value == -1.0
    assert song.master_track.mixer_device.volume.value == 0.7


def test_bad_or_refused_values_change_nothing(surface, song):
    before = song.tracks[0].mixer_device.volume.value
    do(surface, "volume", 0, float("nan"))
    do(surface, "volume", 99, 0.1)
    do(surface, "volume", 2, 0.1)   # no fader
    do(surface, "volume", -4, 0.1)  # there are two return tracks
    do(surface, "mute", -1, 1)      # the master has no mute
    do(surface, "arm", 3, 1)        # a group can't be armed
    song.tracks[1].mixer_device.volume.is_enabled = False  # controlled by a macro
    do(surface, "volume", 1, 0.1)
    assert song.tracks[0].mixer_device.volume.value == before
    assert song.tracks[1].mixer_device.volume.value == 0.85
    assert song.tracks[2].mixer_device.volume.value == 0.85
    assert song.tracks[3].mixer_device.volume.value == 0.85


def test_solo_and_arm_follow_lives_exclusive_settings(surface, song):
    a, b = song.tracks[0], song.tracks[1]
    song.return_tracks[0].solo = True
    do(surface, "solo", 0, 1)
    do(surface, "solo", 1, 1)
    assert (a.solo, b.solo, song.return_tracks[0].solo) == (False, True, False)
    do(surface, "arm", 0, 1)
    do(surface, "arm", 1, 1)
    assert (a.arm, b.arm) == (False, True)
    song.exclusive_solo = song.exclusive_arm = False
    do(surface, "solo", 0, 1)
    do(surface, "arm", 0, 1)
    assert a.solo and b.solo and a.arm and b.arm
    do(surface, "solo", 0, 0)
    assert not a.solo and b.solo


def test_mixing_is_allowed_in_perform(surface, song):
    assert surface._workspace == "perform"
    do(surface, "mute", 0, 1)
    assert song.tracks[0].mute


def test_a_mixer_error_does_not_stop_the_clip_grid(surface, song):
    del song.tracks[0].mixer_device.volume
    surface._push_changes()
    surface._push_changes()
    assert any(address == "/livevr/track" for address, _ in surface.sent)


def test_mirror_reports_returns_and_sends_then_only_changes(song):
    m = SetMirror(3, 1)
    first = list(m.sends(song))
    assert first[0] == ("/livevr/returns", [2])
    assert first[1] == ("/livevr/return", [0, "A-Reverb", 1, 0.85, "0.85!", 0.0, "0.00!", 0, 0, 0])
    assert first[3] == ("/livevr/sends", [0, 0.0, "0.00!", 0.4, "0.40!"])
    assert first[5] == ("/livevr/sends", [2])  # a MIDI track without an instrument
    assert len(first) == 6
    assert list(m.sends(song)) == []
    song.tracks[1].mixer_device.sends[0].value = 0.5
    song.return_tracks[1].mute = True
    assert [(a, args[0]) for a, args in m.sends(song)] == [("/livevr/return", 1), ("/livevr/sends", 1)]
    assert len(list(m.sends(song, refresh=True))) == 6


def test_mirror_follows_return_tracks_that_come_and_go(song):
    m = SetMirror(1, 1)
    list(m.sends(song))
    gone = song.return_tracks.pop()
    song.tracks[0].mixer_device.sends.pop()
    assert list(m.sends(song)) == [("/livevr/returns", [1]), ("/livevr/sends", [0, 0.0, "0.00!"])]
    song.return_tracks.append(gone)
    assert [a for a, _ in m.sends(song)] == ["/livevr/returns", "/livevr/return"]
    song.return_tracks.clear()
    assert m.return_meters(song) is None


def test_the_window_moving_reports_the_new_tracks_sends(song):
    m = SetMirror(1, 1)
    song.tracks[1].mixer_device.sends[0].value = 0.9
    list(m.sends(song))
    m.move(1, 0, 4, 0)
    assert list(m.sends(song)) == [("/livevr/sends", [0, 0.9, "0.90!", 0.4, "0.40!"])]


def test_send_and_return_commands(surface, song):
    do(surface, "send", 1, 0, 0.6)
    do(surface, "send", 0, 1, 1.3)
    assert song.tracks[1].mixer_device.sends[0].value == 0.6
    assert song.tracks[0].mixer_device.sends[1].value == 1.0
    assert song.tracks[0].mixer_device.sends[0].value == 0.0
    do(surface, "volume", -2, 0.3)
    do(surface, "pan", -3, 0.5)
    do(surface, "mute", -3, 1)
    do(surface, "solo", 0, 1)
    do(surface, "solo", -2, 1)
    a, b = song.return_tracks
    assert (a.mixer_device.volume.value, b.mixer_device.panning.value) == (0.3, 0.5)
    assert (a.mute, b.mute, a.solo, song.tracks[0].solo) == (False, True, True, False)


def test_bad_sends_change_nothing(surface, song):
    for args in ((0, 2, 0.9), (0, -1, 0.9), (9, 0, 0.9), (-1, 0, 0.9), (-2, 0, 0.9), (2, 0, 0.9), (0, 0), (0, 0, float("nan"))):
        do(surface, "send", *args)
    do(surface, "arm", -2, 1)
    assert all(t.mixer_device.sends[0].value == 0.0 for t in song.tracks + song.return_tracks)
    assert not song.return_tracks[0].arm


def test_a_sends_error_does_not_stop_the_volume_faders(surface, song):
    song.tracks[0].mixer_device.sends = [None]
    surface._push_changes()
    assert any(address == "/livevr/mixer" for address, _ in surface.sent)
