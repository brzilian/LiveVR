"""The step sequencer: which clip is open, what is sent about it, and what each change does to its notes."""

import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from LiveVR import osc  # noqa: E402
from LiveVR.sequencer import MANY_NOTES, MESSAGES_PER_TICK, SequencerMirror  # noqa: E402
from test_macros import NS  # noqa: E402
from test_pads import drum_rack  # noqa: E402
from test_surface_with_fake_live import install_fake_live  # noqa: E402

HERE = ("127.0.0.1", 9)


class Clip(NS):
    """A MIDI clip that, like Live's, hands out copies of its notes and takes changes back by id."""

    def __init__(self, name, *notes, start=0.0, end=4.0, **more):
        super().__init__(name=name, is_midi_clip=True, loop_start=start, loop_end=end, looping=True, is_playing=False,
                         playing_position=0.0, signature_numerator=4, signature_denominator=4, notes={}, reads=0,
                         jumps=[], canonical_parent=None, is_triggered=False, is_recording=False, color=1, **more)
        self.add_new_notes([note(*n) for n in notes])

    def get_notes_extended(self, pitch, pitches, start, span):
        assert span > 0
        self.reads += 1
        return [NS(**vars(n)) for n in self.notes.values()
                if pitch <= n.pitch < pitch + pitches and start <= n.start_time < start + span]

    def add_new_notes(self, notes):
        for n in notes:
            n.note_id = max(self.notes, default=0) + 1
            self.notes[n.note_id] = n

    def apply_note_modifications(self, notes):
        assert all(n.note_id in self.notes for n in notes)
        self.notes.update({n.note_id: n for n in notes})

    def remove_notes_by_id(self, ids):
        for i in ids:
            del self.notes[i]

    def duplicate_loop(self):
        self.loop_end += self.loop_end - self.loop_start

    def move_playing_pos(self, beats):
        self.jumps.append(beats)

    def all(self):
        return sorted((n.pitch, n.start_time, n.duration, n.velocity, n.probability) for n in self.notes.values())


def note(pitch, start, duration=0.25, velocity=100.0, probability=1.0):
    return NS(pitch=pitch, start_time=start, duration=duration, velocity=velocity, probability=probability, mute=False)


def track(name, *clips, midi=True, devices=()):
    t = NS(name=name, color=0xFF0000, devices=list(devices), has_midi_input=midi, clip_slots=[])
    for clip in clips:
        slot = NS(clip=clip, has_clip=clip is not None, canonical_parent=t, fired=0)
        slot.fire = lambda slot=slot: setattr(slot, "fired", slot.fired + 1)

        def create(length, slot=slot):
            assert not slot.has_clip and midi
            slot.clip, slot.has_clip = Clip("", end=length), True
            slot.clip.canonical_parent = slot
        slot.create_clip = create
        if clip is not None:
            clip.canonical_parent = slot
        t.clip_slots.append(slot)
    return t


@pytest.fixture
def song():
    beat = Clip("Beat", (36, 0.0), (38, 1.0, 0.25, 90.0, 0.5), (36, 4.5), start=0.0, end=8.0)
    tracks = [track("Drums", beat, None, devices=[drum_rack("808", {36: "Kick", 38: "Snare"})]),
              track("Bass", Clip("Line", (48, 2.0, 2.0), start=2.0, end=6.0)),
              track("Vox", NS(name="Verse", is_midi_clip=False), None, midi=False)]
    steps = []
    return NS(tracks=tracks, visible_tracks=tracks, view=NS(detail_clip=None), scenes=[], tempo=120.0,
              signature_numerator=3, signature_denominator=4, root_note=0, scale_name="Major", scale_intervals=[0, 4, 7],
              steps=steps, begin_undo_step=lambda: steps.append("begin"), end_undo_step=lambda: steps.append("end"),
              can_undo=False)


@pytest.fixture
def surface(song):
    install_fake_live()
    from LiveVR.surface import LiveVRSurface
    s = LiveVRSurface(None)
    s._song = song
    s._allowed[HERE] = "test"
    s._workspace = "produce"
    s._make_note = lambda pitch, start, duration, velocity: note(pitch, start, duration, velocity)
    yield s
    s.disconnect()


def do(surface, address, *args):
    surface._handle("/livevr/seq/" + address, list(args), HERE)


def tick(surface):
    return list(surface._seq.diff(surface._song))


def opened(surface, col=0, row=0):
    do(surface, "show", 1)
    do(surface, "open", col, row)
    messages = tick(surface)
    return surface._seq._id, messages


def test_nothing_is_read_until_the_headset_asks(surface, song):
    assert tick(surface) == []
    do(surface, "show", 1)
    sent = dict(tick(surface))
    assert sent["/livevr/seq/clip"][1] == -1
    assert "/livevr/seq/notes" not in sent


def test_opening_a_clip_sends_it_and_does_not_launch_it(surface, song):
    number, messages = opened(surface)
    sent = dict(messages)
    assert sent["/livevr/seq/clip"] == [number, 0, "Drums", 0xFF0000, "Beat", 8.0, 4.0, 1.0, 0, 0]
    assert sent["/livevr/scale"] == [0, "Major", 0, 4, 7]
    assert sent["/livevr/seq/bank"][:6] == [number, 36, "Kick", 36, "", -1]
    assert [args for a, args in messages if a == "/livevr/seq/notes"] == [
        [number, 0, 0, 1, 36, 0.0, 0.25, 100, 100, 0, 38, 1.0, 0.25, 90, 50, 0],
        [number, 1, 0, 1, 36, 0.5 + 4, 0.25, 100, 100, 0]]
    assert song.tracks[0].clip_slots[0].fired == 0
    assert song.view.detail_clip.name == "Beat"


def test_times_count_from_the_start_of_the_loop(surface, song):
    number, messages = opened(surface, 1)
    assert dict(messages)["/livevr/seq/clip"][1:6] == [1, "Bass", 0xFF0000, "Line", 4.0]
    assert dict(messages)["/livevr/seq/notes"][4:7] == [48, 0.0, 2.0]
    do(surface, "add", number, 50, 1.0, 0.25, 80)
    clip = song.tracks[1].clip_slots[0].clip
    assert (50, 3.0, 0.25, 80.0, 1.0) in clip.all()
    clip.is_playing, clip.playing_position = True, 3.5
    assert dict(tick(surface))["/livevr/seq/head"] == [number, 1.5, 1]


def test_an_empty_midi_slot_gets_a_clip_of_one_bar_and_audio_is_refused(surface, song):
    number, messages = opened(surface, 0, 1)
    assert dict(messages)["/livevr/seq/clip"][5:7] == [3.0, 4.0]  # the set is in 3/4
    assert song.tracks[0].clip_slots[1].fired == 0
    clip = surface._seq.clip
    do(surface, "open", 2, 0)
    do(surface, "open", 2, 1)
    do(surface, "open", 7, 7)
    assert surface._seq.clip is clip


def test_adding_twice_adds_once_and_cuts_the_note_before_it(surface, song):
    number, _ = opened(surface)
    clip = surface._seq.clip
    clip.add_new_notes([note(40, 0.0, 2.0), note(40, 1.25)])
    for _ in range(2):  # the headset may send it again
        do(surface, "add", number, 40, 1.0, 1.0, 70)
    assert [n for n in clip.all() if n[0] == 40] == [
        (40, 0.0, 1.0, 100.0, 1.0), (40, 1.0, 0.25, 70.0, 1.0), (40, 1.25, 0.25, 100.0, 1.0)]
    do(surface, "add", number, 40, 8.0, 1.0, 70)   # past the end
    do(surface, "add", number, 200, 1.0, 1.0, 70)
    assert len(clip.notes) == 6
    assert song.steps[:4] == ["begin", "end", "begin", "end"]


def test_changing_and_removing_a_note(surface, song):
    number, _ = opened(surface)
    clip = surface._seq.clip
    do(surface, "velocity", number, 36, 0.0, 300)
    do(surface, "chance", number, 36, 0.0, 25)
    do(surface, "length", number, 36, 0.0, 100.0)  # the next kick is at 4.5
    assert clip.all()[0] == (36, 0.0, 4.5, 127.0, 0.25)
    assert dict(tick(surface))["/livevr/seq/notes"][4:10] == [36, 0.0, 4.5, 127, 25, 0]
    do(surface, "remove", number, 36, 0.0)
    do(surface, "remove", number, 36, 0.0)
    assert [n[:2] for n in clip.all()] == [(36, 4.5), (38, 1.0)]


def test_changes_for_another_clip_or_with_nonsense_do_nothing(surface, song):
    number, _ = opened(surface)
    before = surface._seq.clip.all()
    do(surface, "remove", number - 1, 36, 0.0)
    do(surface, "velocity", number, 36, 0.0, float("nan"))
    do(surface, "velocity", number)
    do(surface, "remove", number, 36, 0.1)
    assert surface._seq.clip.all() == before


def test_perform_refuses_changes(surface, song):
    number, _ = opened(surface)
    before = surface._seq.clip.all()
    surface._workspace = "perform"
    for what, args in [("open", (0, 1)), ("add", (number, 40, 1.0, 1.0, 70)), ("remove", (number, 36, 0.0)),
                       ("velocity", (number, 36, 0.0, 1)), ("chance", (number, 36, 0.0, 1)),
                       ("length", (number, 36, 0.0, 1.0)), ("clip_length", (number, 4.0)), ("double", (number, 8.0))]:
        do(surface, what, *args)
    clip = surface._seq.clip
    assert clip.all() == before and clip.loop_end == 8.0
    assert not song.tracks[0].clip_slots[1].has_clip


def test_clip_length(surface, song):
    number, _ = opened(surface)
    clip = surface._seq.clip
    do(surface, "clip_length", number, 4.0)
    assert clip.loop_end == 4.0 and len(clip.notes) == 3  # the note past the end is kept
    assert [args[1] for a, args in tick(surface) if a == "/livevr/seq/notes"] == [0]
    clip.is_playing, clip.playing_position = True, 7.0
    do(surface, "clip_length", number, 2.0)
    assert clip.jumps == [-6.0]  # back into the loop, on the same beat
    for _ in range(2):
        do(surface, "double", number, 2.0)
    assert clip.loop_end == 4.0


def test_a_clip_selected_in_live_opens_but_not_one_the_headset_launched(surface, song):
    opened(surface)
    line = song.tracks[1].clip_slots[0].clip
    surface._handle("/livevr/clip/fire", [1, 0], HERE)
    song.view.detail_clip = line  # Live's Select on Launch
    tick(surface)
    assert surface._seq.clip.name == "Beat"
    for _ in range(9):
        tick(surface)
    assert surface._seq.clip.name == "Beat"
    song.view.detail_clip = song.tracks[2].clip_slots[0].clip
    tick(surface)
    assert surface._seq.clip.name == "Beat"  # audio
    song.view.detail_clip = line
    assert dict(tick(surface))["/livevr/seq/clip"][4] == "Line"


def test_a_deleted_clip_closes(surface, song):
    number, _ = opened(surface)
    surface._seq.clip.canonical_parent = None
    assert dict(tick(surface))["/livevr/seq/clip"][:2] == [number + 1, -1]
    do(surface, "remove", number + 1, 36, 0.0)


def test_lost_messages_are_made_good(surface, song):
    opened(surface)
    later = [m for _ in range(12) for m in tick(surface)]
    assert {args[1] for a, args in later if a == "/livevr/seq/notes"} == {0, 1}
    assert {"/livevr/seq/clip", "/livevr/seq/bank", "/livevr/scale", "/livevr/seq/head"} <= {a for a, _ in later}


def test_a_big_clip_comes_in_small_messages_over_a_few_ticks(song):
    clip = Clip("Big", *[(p, i / 4) for i in range(256) for p in range(40, 44)], end=64.0)
    song.tracks[1] = track("Bass", clip)
    seq = SequencerMirror()
    song.view.detail_clip = clip
    seq.show(song, True)
    got = {}
    for n in range(8):
        messages = [args for a, args in seq.diff(song) if a == "/livevr/seq/notes"]
        assert len(messages) <= MESSAGES_PER_TICK + 1
        for args in messages:
            assert len(osc.encode("/livevr/seq/notes", *args)) < 1400
            got[args[1], args[2]] = (len(args) - 4) // 6
    assert sum(got.values()) == 1024 > MANY_NOTES
    clip.reads = 0
    for _ in range(10):
        list(seq.diff(song))
    assert clip.reads == 2


def test_an_error_from_live_does_not_stop_the_other_messages(surface, song):
    number, _ = opened(surface)

    def refuse(notes):
        raise RuntimeError("frozen")
    surface._seq.clip.add_new_notes = refuse
    do(surface, "add", number, 40, 1.0, 1.0, 70)
    assert song.steps[-1] == "end"
