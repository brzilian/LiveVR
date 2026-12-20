import sys
from pathlib import Path
from types import SimpleNamespace as NS

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from LiveVR import osc  # noqa: E402
from LiveVR.state import EMPTY, PLAYING, QUEUED, RECORDING, STOPPED, SetMirror, clip_slot_state  # noqa: E402


def test_osc_round_trip():
    data = osc.encode("/livevr/clip", 1, 2, 3, "Bass loop", 0xFF8800)
    assert len(data) % 4 == 0
    assert osc.decode(data) == ("/livevr/clip", [1, 2, 3, "Bass loop", 0xFF8800])
    addr, args = osc.decode(osc.encode("/livevr/tempo", 120.5))
    assert addr == "/livevr/tempo" and abs(args[0] - 120.5) < 1e-6
    assert osc.decode(osc.encode("/livevr/transport/play")) == ("/livevr/transport/play", [])


def test_osc_known_bytes():
    # The same bytes are produced by Osc.cs.
    assert osc.encode("/a", 1).hex() == "2f610000" + "2c690000" + "00000001"


def clip(playing=False, triggered=False, recording=False, name="c", color=0x112233):
    return NS(is_playing=playing, is_triggered=triggered, is_recording=recording, name=name, color=color)


def slot(c=None, triggered=False):
    return NS(has_clip=c is not None, clip=c, is_triggered=triggered)


def test_clip_states():
    assert clip_slot_state(slot()) == EMPTY
    assert clip_slot_state(slot(triggered=True)) == QUEUED
    assert clip_slot_state(slot(clip())) == STOPPED
    assert clip_slot_state(slot(clip(triggered=True))) == QUEUED
    assert clip_slot_state(slot(clip(playing=True))) == PLAYING
    assert clip_slot_state(slot(clip(playing=True, recording=True))) == RECORDING


def make_song():
    t0 = NS(name="Drums", color=0xFF0000, clip_slots=[slot(clip(name="Beat")), slot(), slot()])
    t1 = NS(name="Bass", color=0x00FF00, clip_slots=[slot(), slot(clip(playing=True, name="Line")), slot()])
    return NS(visible_tracks=[t0, t1], scenes=[1, 2, 3], tempo=120.0, is_playing=False, current_song_time=0.0)


def test_mirror_sends_everything_once_then_only_changes():
    song = make_song()
    m = SetMirror(2, 2)
    first = list(m.diff(song))
    assert ("/livevr/tempo", [120.0]) in first
    assert ("/livevr/clip", [0, 0, STOPPED, "Beat", 0x112233]) in first
    assert ("/livevr/clip", [1, 1, PLAYING, "Line", 0x112233]) in first
    assert list(m.diff(song)) == []

    song.visible_tracks[0].clip_slots[0].clip.is_playing = True
    song.tempo = 128.0
    changes = list(m.diff(song))
    assert ("/livevr/tempo", [128.0]) in changes
    assert ("/livevr/clip", [0, 0, PLAYING, "Beat", 0x112233]) in changes
    assert len(changes) == 2


def test_mirror_window_past_the_last_track_reports_empty():
    m = SetMirror(3, 1)
    msgs = list(m.diff(make_song()))
    assert ("/livevr/track", [2, "", -1]) in msgs
    assert ("/livevr/clip", [2, 0, EMPTY, "", -1]) in msgs


def test_beat_only_when_it_changes():
    song = make_song()
    m = SetMirror()
    assert m.beat(song) is None
    song.is_playing = True
    song.current_song_time = 4.2
    assert m.beat(song) == 4
    assert m.beat(song) is None
    song.current_song_time = 5.0
    assert m.beat(song) == 5
