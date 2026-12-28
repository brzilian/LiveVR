"""The pads: which track they play, its drums, the scale, and the notes a clip is about to play."""

import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from LiveVR.pads import DRUM, NOTE, PadsMirror, clip_notes  # noqa: E402
from test_macros import NS  # noqa: E402
from test_surface_with_fake_live import install_fake_live  # noqa: E402


def drum_rack(name, drums):
    pads = [NS(note=n, name=drums.get(n, ""), chains=[NS(color=n)] if n in drums else []) for n in range(128)]
    return NS(name=name, can_have_drum_pads=True, can_have_chains=True, drum_pads=pads, type=1)


def track(name, *devices, midi=True, audio=True):
    return NS(name=name, color=0xFF0000, devices=list(devices), has_midi_input=midi, has_audio_output=audio,
              can_be_armed=True, arm=False, playing_slot_index=-1, clip_slots=[], fired_slot_index=-1)


@pytest.fixture
def song():
    inside = NS(name="Layers", can_have_chains=True, type=1,
                chains=[NS(devices=[drum_rack("Inner Kit", {0: "Sub", 40: "Clap"})])])
    tracks = [track("Vocals", midi=False),
              track("Drums", NS(name="Swing", type=4), drum_rack("808", {36: "Kick", 38: "Snare", 52: "Ride"})),
              track("Bass", NS(name="Wobble", type=1)),
              track("Perc", inside),
              track("Empty", audio=False),
              track("Keys", NS(name="Arp", type=4), NS(name="Piano", type=1))]
    return NS(tracks=tracks, visible_tracks=tracks, view=NS(selected_track=tracks[0]), exclusive_arm=False,
              tempo=120.0, is_playing=False, current_song_time=0.0, scenes=[],
              root_note=9, scale_name="Minor", scale_intervals=[0, 2, 3, 5, 7, 8, 10])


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


def do(surface, address, *args):
    """A message, then what the next tick sends about the pads."""
    del surface.sent[:]
    surface._handle("/livevr/pads/" + address, list(args), ("127.0.0.1", 9))
    surface._push_pads(surface._song)
    return dict((address, args) for address, args in surface.sent)


def armed(song):
    return [t.name for t in song.tracks if t.arm]


def test_nothing_is_sent_or_armed_until_the_headset_asks(surface, song):
    surface._push_pads(song)
    assert surface.sent == []
    assert do(surface, "mode", DRUM, 0)["/livevr/pads/track"] == [1, DRUM, "Drums", 0xFF0000, "808", 0]
    assert armed(song) == []


def test_arrows_step_through_the_tracks_that_fit_and_arm_only_that_one(surface, song):
    do(surface, "mode", DRUM, 1)
    assert armed(song) == ["Drums"]
    assert do(surface, "step", 1)["/livevr/pads/track"][2:] == ["Perc", 0xFF0000, "Inner Kit", 1]
    assert armed(song) == ["Perc"]
    do(surface, "step", 1)
    assert armed(song) == ["Drums"]
    assert do(surface, "mode", NOTE, 1)["/livevr/pads/track"][2:] == ["Bass", 0xFF0000, "Wobble", 1]
    assert do(surface, "step", -1)["/livevr/pads/track"][2:] == ["Keys", 0xFF0000, "Piano", 1]
    assert armed(song) == ["Keys"]
    assert do(surface, "mode", DRUM, 1)["/livevr/pads/track"][2] == "Drums"  # each mode keeps its track


def test_a_track_armed_by_hand_stays_armed(surface, song):
    song.tracks[1].arm = True
    do(surface, "mode", DRUM, 1)
    do(surface, "step", 1)
    assert armed(song) == ["Drums", "Perc"]
    song.exclusive_arm = True
    do(surface, "step", 1)
    do(surface, "step", 1)
    assert armed(song) == ["Perc"]


def test_first_choice_is_the_selected_track_then_an_armed_one(song):
    pads = PadsMirror()
    pads.mode = NOTE
    song.tracks[5].arm = True
    assert pads.track(song).name == "Keys"
    pads = PadsMirror()
    pads.mode = NOTE
    song.view.selected_track = song.tracks[2]
    assert pads.track(song).name == "Bass"
    song.tracks.remove(song.tracks[2])
    assert pads.track(song).name == "Keys"


def test_drums_come_in_banks_of_16_and_only_when_they_change(song):
    pads = PadsMirror()
    pads.mode = DRUM
    sent = [args for address, args in pads.diff(song) if address == "/livevr/pads/bank"]
    assert [args[:2] for args in sent] == [[1, 36], [1, 52]]
    assert all(len(args) == 34 for args in sent)
    assert sent[0][2:8] == ["Kick", 36, "", -1, "Snare", 38]
    assert list(pads.diff(song)) == []
    song.tracks[1].devices[1].drum_pads[52].chains = []
    assert [args for _, args in pads.diff(song)] == [[1, 52] + ["", -1] * 16]
    assert len(list(pads.diff(song, refresh=True))) == 4  # track, both banks, scale
    pads._tracks[DRUM] = song.tracks[3]
    assert [args[:4] for address, args in pads.diff(song) if address == "/livevr/pads/bank"] == [[2, -12, "", -1], [2, 36, "", -1]]


def test_a_kit_loaded_onto_an_empty_track_shows_by_itself(surface, song):
    song.tracks[:] = [track("1-MIDI", audio=False)]
    assert do(surface, "mode", DRUM, 0)["/livevr/pads/track"] == [1, DRUM, "", -1, "", 0]
    del surface.sent[:]
    song.tracks[0].devices.append(drum_rack("808", {36: "Kick"}))
    song.tracks[0].has_audio_output = True
    for _ in range(3):
        surface._push_pads(song)
    sent = dict(surface.sent)
    assert sent["/livevr/pads/track"] == [2, DRUM, "1-MIDI", 0xFF0000, "808", 0]
    assert sent["/livevr/pads/bank"][:4] == [2, 36, "Kick", 36]


def test_no_fitting_track_and_no_scale_in_an_older_live(song):
    del song.tracks[1:]
    del song.scale_intervals
    pads = PadsMirror()
    pads.mode = NOTE
    assert list(pads.diff(song)) == [("/livevr/pads/track", [1, NOTE, "", -1, "", 0])]
    pads.arm(song, None)


def test_scale(song):
    pads = PadsMirror()
    pads.mode = NOTE
    assert ("/livevr/scale", [9, "Minor", 0, 2, 3, 5, 7, 8, 10]) in list(pads.diff(song))


def clip(notes, position, looping=True, start=0.0, end=4.0):
    made = [NS(pitch=p, start_time=float(t), duration=0.25, mute=False) for p, t in notes]
    return NS(is_midi_clip=True, playing_position=position, looping=looping, loop_start=start, loop_end=end,
              get_notes_extended=lambda pitch, span, t, length: [n for n in made if t <= n.start_time < t + length])


def upcoming(c, begin, end):
    return [(round(delay, 3), n.pitch) for delay, n in clip_notes(c, begin, end)]


def test_upcoming_notes_wrap_round_the_loop():
    notes = [(36, 0), (38, 1), (42, 3.75)]
    assert upcoming(clip(notes, 3.5), 0, 0.6) == [(0.25, 42), (0.5, 36)]
    assert upcoming(clip(notes, 3.5, looping=False), 0, 0.6) == [(0.25, 42)]
    assert upcoming(clip(notes, 0.0, end=0.25), 0, 0.6) == [(0.0, 36), (0.25, 36), (0.5, 36)]  # a loop shorter than the look


def test_each_note_is_announced_once(song):
    pads = PadsMirror()
    pads.mode = DRUM
    drums = pads.track(song)
    c = clip([(36, t) for t in range(4)], 0.0)
    drums.clip_slots, drums.playing_slot_index, song.is_playing = [NS(clip=c)], 0, True
    heard = []
    for tick in range(60):  # 6 seconds at 120 BPM is 12 beats, 3 times round
        song.current_song_time = 100.0 + tick * 0.2
        c.playing_position = tick * 0.2 % 4
        heard += [round(song.current_song_time + args[1], 3) for _, args in pads.notes(song)]
    assert heard == [100.0 + beat for beat in range(13)]
    song.current_song_time = 8.0  # the playhead was moved back
    c.playing_position = 0.9
    assert [round(args[1], 3) for _, args in pads.notes(song)] == [0.1]
    song.is_playing = False
    assert list(pads.notes(song)) == []


def test_a_pads_error_does_not_stop_the_rest(surface, song):
    surface._pads.mode = DRUM
    del song.tracks[1].devices[1].drum_pads
    surface._push_changes()
    assert any(address == "/livevr/tempo" for address, _ in surface.sent)
