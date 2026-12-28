"""The transport bar's commands and state, against a stand-in for Live's Song."""

import enum
import sys
from pathlib import Path
from types import SimpleNamespace as NS

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
from LiveVR.state import SetMirror  # noqa: E402
from test_surface_with_fake_live import install_fake_live  # noqa: E402

# Live's launch quantization is an enum of its own; plain numbers may be refused.
Quantization = enum.IntEnum("Quantization", ["q%d" % i for i in range(14)], start=0)


class Song:
    def __init__(self):
        self.visible_tracks = self.tracks = [track(), track(arm=True)]
        self.return_tracks, self.scenes = [], []
        self.tempo, self.is_playing, self.current_song_time = 120.0, False, 0.0
        self.record_mode = self.session_record = self.metronome = False
        self.can_undo, self.can_redo = True, False
        self._quantization = Quantization(4)
        self.signature_numerator, self.signature_denominator = 7, 8
        self.position = NS(bars=17, beats=2, sub_division=3, ticks=40)
        self.log = []

    @property
    def clip_trigger_quantization(self):
        return self._quantization

    @clip_trigger_quantization.setter
    def clip_trigger_quantization(self, v):
        if not isinstance(v, Quantization):
            raise TypeError("not a Quantization")
        self._quantization = v

    def get_current_beats_song_time(self):
        return self.position

    def __getattr__(self, name):
        if name in ("start_playing", "stop_playing", "trigger_session_record", "undo", "redo"):
            return lambda: self.log.append(name)
        raise AttributeError(name)


def track(arm=False):
    slots = [NS(has_clip=False, clip=None, is_triggered=False, will_record_on_start=False) for _ in range(2)]
    return NS(name="T", color=1, can_be_armed=True, arm=arm, clip_slots=slots, playing_slot_index=-1, fired_slot_index=-1)


@pytest.fixture
def song():
    return Song()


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
    surface._handle("/livevr/transport/" + what, list(args), ("127.0.0.1", 9))


def test_state_then_only_changes(song):
    m = SetMirror(1, 1)
    assert list(m.transport(song)) == [
        ("/livevr/transport", [0, 0, 1, 0, 0, 1, 0, 4, 7, 8]), ("/livevr/position", [17, 2, 3])]
    assert list(m.transport(song)) == []
    song.metronome = True
    assert [a for a, _ in m.transport(song)] == ["/livevr/transport"]
    song.position = NS(bars=17, beats=2, sub_division=4, ticks=0)
    assert list(m.transport(song)) == [("/livevr/position", [17, 2, 4])]


def test_position_from_text_if_live_has_no_fields(song):
    class Text:
        def __str__(self):
            return "003.04.01.120"
    song.position = Text()
    assert list(SetMirror(1, 1).transport(song))[1] == ("/livevr/position", [3, 4, 1])


def test_recording_a_new_clip_is_told_from_overdubbing(song):
    def state():
        return list(SetMirror(1, 1).transport(song))[0][1][1:3]

    armed = song.tracks[1]
    armed.fired_slot_index, armed.clip_slots[1].will_record_on_start = 1, True
    assert state() == [2, 1]
    armed.fired_slot_index, armed.playing_slot_index = -1, 1
    armed.clip_slots[1].has_clip, armed.clip_slots[1].clip = True, NS(is_recording=True)
    assert state() == [1, 1]
    armed.clip_slots[1].clip.is_overdubbing = True
    assert state() == [0, 1]
    armed.arm = False
    assert state() == [0, 0]


def test_commands(surface, song):
    for what in ("play", "stop", "record_clip", "undo"):
        do(surface, what)
    assert song.log == ["start_playing", "stop_playing", "trigger_session_record", "undo"]
    do(surface, "redo")  # nothing to redo
    assert song.log[-1] == "undo"
    song.can_redo = True
    do(surface, "redo")
    assert song.log[-1] == "redo"
    do(surface, "record", 1)
    do(surface, "overdub", 1)
    do(surface, "metronome", 1)
    assert (song.record_mode, song.session_record, song.metronome) == (True, True, True)
    do(surface, "record", 0)
    assert song.record_mode is False


def test_tempo_stays_in_lives_range(surface, song):
    for sent, tempo in ((128.5, 128.5), (5.0, 20.0), (2000.0, 999.0), (float("nan"), 999.0)):
        do(surface, "tempo", sent)
        assert song.tempo == tempo
    do(surface, "tempo")  # no value: nothing happens
    assert song.tempo == 999.0


def test_quantization_keeps_lives_own_type(surface, song):
    do(surface, "quantization", 7)
    assert song.clip_trigger_quantization is Quantization(7)
    do(surface, "quantization", 14)
    do(surface, "quantization", -1)
    assert song.clip_trigger_quantization is Quantization(7)


def test_nothing_is_locked_in_perform(surface, song):
    assert surface._workspace == "perform"
    do(surface, "undo")
    do(surface, "quantization", 0)
    assert song.log == ["undo"] and song.clip_trigger_quantization is Quantization(0)


def test_repeated_every_second_in_case_a_message_was_lost(surface):
    for _ in range(9):
        surface._push_changes()

    def count(address):
        return [a for a, _ in surface.sent].count(address)

    first = {a: count(a) for a in ("/livevr/tempo", "/livevr/playing", "/livevr/transport", "/livevr/position")}
    assert set(first.values()) == {1}
    surface._push_changes()
    assert {a: count(a) for a in first} == {a: 2 for a in first}


def test_a_transport_error_does_not_stop_the_rest(surface, song):
    del song.metronome
    surface._push_changes()
    addresses = [a for a, _ in surface.sent]
    assert "/livevr/tempo" in addresses and "/livevr/transport" not in addresses
