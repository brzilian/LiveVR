import sys
from pathlib import Path
from types import SimpleNamespace as NS

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from LiveVR import osc  # noqa: E402
from LiveVR.state import (  # noqa: E402
    EMPTY, PLAYING, QUEUED, RECORDING, STOPPED, TRACK_PLAYING, TRACK_STOPPING, SetMirror, clip_slot_state)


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
    assert ("/livevr/track", [2, "", -1, -1, 0, 0]) in msgs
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


def test_track_reports_arm_and_stop_state():
    song = make_song()
    t0 = song.visible_tracks[0]
    t0.arm, t0.can_be_armed, t0.playing_slot_index, t0.fired_slot_index = True, True, 0, -1
    m = SetMirror(2, 2)
    assert ("/livevr/track", [0, "Drums", 0xFF0000, 1, TRACK_PLAYING, 0]) in list(m.diff(song))
    t0.fired_slot_index = -2  # stop queued
    assert ("/livevr/track", [0, "Drums", 0xFF0000, 1, TRACK_STOPPING, 0]) in list(m.diff(song))
    t0.can_be_armed = False  # a group track
    assert ("/livevr/track", [0, "Drums", 0xFF0000, -1, TRACK_STOPPING, 0]) in list(m.diff(song))


def test_scenes_report_name_color_and_queued():
    song = make_song()
    song.scenes = [NS(name="Intro", color=0x00AAFF, color_index=5, is_triggered=False),
                   NS(name="", color=0, color_index=None, is_triggered=True)]
    msgs = list(SetMirror(1, 3).diff(song))
    assert ("/livevr/scene", [0, "Intro", 0x00AAFF, 0]) in msgs
    assert ("/livevr/scene", [1, "", -1, 1]) in msgs
    assert ("/livevr/scene", [2, "", -1, -1]) in msgs


def test_ring_moves_by_step_and_bank_and_stays_inside_the_set():
    song = make_song()
    song.visible_tracks = song.visible_tracks * 6  # 12 tracks
    song.scenes = [NS(name=str(i)) for i in range(20)]
    m = SetMirror(8, 8)
    m.move(8, 0, 12, 20)
    assert m.track_offset == 4  # last bank shows tracks 5-12, not 9-12 plus blanks
    m.move(-1, 8, 12, 20)
    assert (m.track_offset, m.scene_offset) == (3, 8)
    m.move(-100, 100, 12, 20)
    assert (m.track_offset, m.scene_offset) == (0, 12)
    m.move(0, 0, 2, 3)  # the set shrank under the ring
    assert (m.track_offset, m.scene_offset) == (0, 0)
    ring = next(args for addr, args in m.diff(song) if addr == "/livevr/ring")
    assert ring == [8, 8, 0, 0, 12, 20]


def test_progress_only_for_playing_clips_and_only_when_it_moves():
    song = make_song()
    line = song.visible_tracks[1].clip_slots[1].clip
    line.looping, line.loop_start, line.loop_end, line.playing_position = True, 0.0, 8.0, 2.0
    m = SetMirror(2, 2)
    assert list(m.progress(song)) == [("/livevr/clip/progress", [1, 1, 0.25, 8.0])]
    assert list(m.progress(song)) == []
    line.playing_position = 6.0
    assert list(m.progress(song)) == [("/livevr/clip/progress", [1, 1, 0.75, 8.0])]
    line.is_playing = False
    assert list(m.progress(song)) == []
