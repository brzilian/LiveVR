"""Duplicate, quantize and delete for clips and scenes: what happens to the set, and what is answered."""

import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from LiveVR.edits import CHANGED, DONE, NOTHING, REFUSED, plan  # noqa: E402
from test_macros import NS  # noqa: E402
from test_sequencer import HERE, Clip, note, surface, track  # noqa: E402, F401 (surface is a fixture)


def with_actions(song, t):
    """Gives a track what Live's has: delete, and duplicate into the next free slot."""
    for slot in t.clip_slots:
        def delete(slot=slot):
            if not slot.has_clip:
                raise RuntimeError("empty")
            slot.clip, slot.has_clip = None, False
        slot.delete_clip = delete

    def duplicate(index):
        free = next(i for i in range(index + 1, len(t.clip_slots)) if not t.clip_slots[i].has_clip)
        t.clip_slots[free].clip, t.clip_slots[free].has_clip = t.clip_slots[index].clip, True
        return free
    t.duplicate_clip_slot = duplicate
    return t


@pytest.fixture
def song():
    s = NS(tracks=[], view=NS(detail_clip=None), scenes=[NS(name=n, color=None) for n in ("Intro", "Drop", "")], steps=[],
           tempo=120.0, signature_numerator=4, signature_denominator=4, root_note=0, scale_name="Major",
           scale_intervals=[0, 2, 4, 5, 7, 9, 11], can_undo=False)
    s.begin_undo_step = lambda: s.steps.append("begin")
    s.end_undo_step = lambda: s.steps.append("end")
    s.tracks = [with_actions(s, t) for t in (
        track("Drums", Clip("Beat", (36, 0.03), (38, 1.1), (36, 3.95)), Clip("Fill"), None),
        track("Bass", Clip("Line", (48, 0.1)), None, None),
        track("Vox", NS(name="Verse", is_midi_clip=False), None, None, midi=False))]
    s.visible_tracks = s.tracks
    s.duplicate_scene = lambda i: s.scenes.insert(i + 1, NS(name=s.scenes[i].name, color=None))
    s.delete_scene = lambda i: s.scenes.pop(i)
    return s


@pytest.fixture
def ask(surface):  # noqa: F811
    sent = []
    surface._send = lambda address, args: sent.append((address, list(args)))
    numbers = iter(range(1, 1000))

    def ask(what, *args, number=None):
        del sent[:]
        number = next(numbers) if number is None else number
        surface._handle("/livevr/" + what, [number] + list(args), HERE)
        answers = [a for address, a in sent if address == "/livevr/edit"]
        assert len(answers) == 1 and answers[0][0] == number
        return tuple(answers[0][1:])
    return ask


def names(song, t):
    return [s.clip.name if s.has_clip else None for s in song.tracks[t].clip_slots]


def test_delete_a_clip(ask, song):
    assert ask("clip/delete", 0, 1, "Fill") == (DONE, 1)
    assert names(song, 0) == ["Beat", None, None] and song.steps == ["begin", "end"]


def test_another_clip_in_that_place_is_left_alone(ask, song):
    for args in [(0, 1, "Beat"), (1, 1, "Line"), (9, 0, "Beat"), (0, 9, "Beat"), (-1, 0, "Verse"), (0, -1, "Fill")]:
        assert ask("clip/delete", *args)[0] == CHANGED
        assert ask("clip/duplicate", *args)[0] == CHANGED
    assert ask("scene/delete", 0, "Drop")[0] == CHANGED
    assert ask("scene/delete", 3, "")[0] == CHANGED
    assert names(song, 0) == ["Beat", "Fill", None] and len(song.scenes) == 3 and song.steps == []


def test_asking_again_gets_the_same_answer_and_no_second_copy(ask, song):
    assert ask("clip/duplicate", 0, 0, "Beat", number=70) == (DONE, 2)
    assert ask("clip/duplicate", 0, 0, "Beat", number=70) == (DONE, 2)
    assert names(song, 0) == ["Beat", "Fill", "Beat"] and song.steps == ["begin", "end"]
    assert ask("scene/duplicate", 1, "Drop", number=71) == (DONE, 2)
    assert ask("scene/duplicate", 1, "Drop", number=71) == (DONE, 2)
    assert [s.name for s in song.scenes] == ["Intro", "Drop", "Drop", ""]


def test_the_window_moves_to_show_the_copy(ask, song, surface):  # noqa: F811
    surface._mirror.width, surface._mirror.height = 2, 1
    ask("clip/duplicate", 0, 0, "Beat")
    assert surface._mirror.scene_offset == 2
    ask("scene/duplicate", 0, "Intro")
    assert surface._mirror.scene_offset == 1


def test_live_refusing_is_answered_and_the_undo_step_is_closed(ask, song):
    def refuse(index):
        raise RuntimeError("limit of scenes reached")
    song.duplicate_scene = refuse
    assert ask("scene/duplicate", 0, "Intro", number=5) == (REFUSED, 0)
    assert song.steps == ["begin", "end"]
    song.duplicate_scene = lambda i: pytest.fail("tried twice")
    assert ask("scene/duplicate", 0, "Intro", number=5) == (REFUSED, 0)
    assert ask("clip/delete") == (REFUSED, 0)  # too short a message


def test_delete_a_scene_but_not_the_last_one(ask, song):
    assert ask("scene/clips", 0, "Intro") == (DONE, 3)
    assert ask("scene/clips", 1, "Drop") == (DONE, 1)
    assert ask("scene/delete", 1, "Drop") == (DONE, 1)
    ask("scene/delete", 1, "")
    assert [s.name for s in song.scenes] == ["Intro"]
    assert ask("scene/delete", 0, "Intro") == (NOTHING, 0)
    assert len(song.scenes) == 1


def test_locked_in_perform(surface, song):  # noqa: F811
    surface._workspace = "perform"
    surface._handle("/livevr/scene/delete", [1, 0, "Intro"], HERE)
    surface._handle("/livevr/clip/delete", [2, 0, 0, "Beat"], HERE)
    assert len(song.scenes) == 3 and names(song, 0)[0] == "Beat"


def starts(song, t=0):
    return [(p, round(s, 4)) for p, s, *_ in song.tracks[t].clip_slots[0].clip.all()]


def test_quantize_a_clip(ask, song):
    assert ask("clip/quantize", 0, 0, "Beat", 0.25, 100) == (DONE, 3)
    # 3.95 would go to 4, the end of the loop, where it would never sound
    assert starts(song) == [(36, 0.0), (36, 3.75), (38, 1.0)]
    assert song.steps == ["begin", "end"]
    assert ask("clip/quantize", 0, 0, "Beat", 0.25, 100) == (NOTHING, 0)
    assert song.steps == ["begin", "end"]  # nothing to undo


def test_quantize_halfway(ask, song):
    assert ask("clip/quantize", 1, 0, "Line", 0.25, 50) == (DONE, 1)
    assert starts(song, 1) == [(48, 0.05)]


def test_quantize_leaves_audio_and_nonsense_alone(ask, song):
    assert ask("clip/quantize", 2, 0, "Verse", 0.25, 100) == (NOTHING, 0)
    for grid, percent in [(0.0, 100), (-1.0, 100), (float("nan"), 100), (0.25, 0), (0.25, 200)]:
        assert ask("clip/quantize", 0, 0, "Beat", grid, percent) == (NOTHING, 0)
    assert song.steps == []


def test_quantize_one_sound_of_the_open_clip(ask, song, surface):  # noqa: F811
    surface._handle("/livevr/seq/show", [1], HERE)
    surface._handle("/livevr/seq/open", [0, 0], HERE)
    list(surface._seq.diff(song))
    number = surface._seq._id
    assert ask("seq/quantize", number + 1, 36, 0.25)[0] == CHANGED
    assert ask("seq/quantize", number, 36, 0.25) == (DONE, 2)
    assert starts(song) == [(36, 0.0), (36, 3.75), (38, 1.1)]


def place(notes, grid=0.25, amount=1.0, start=0.0, end=4.0, origin=0.0):
    for i, n in enumerate(notes):
        n.note_id = i
    return plan(notes, grid, amount, start, end, origin)


def test_two_notes_on_one_line_the_louder_stays():
    assert place([note(36, 0.95, velocity=60), note(36, 1.04, velocity=90)]) == ({1: (1.0, 0.25)}, [0])
    assert place([note(36, 1.0, velocity=90), note(36, 1.04, velocity=60)]) == ({}, [1])
    assert place([note(36, 0.95), note(38, 1.04)])[1] == []  # another sound


def test_a_note_is_cut_where_the_next_one_now_begins():
    moves, gone = place([note(36, 1.0, 0.3), note(36, 1.3, 0.25)])
    assert moves == {0: (1.0, 0.25), 1: (1.25, 0.25)} and gone == []


def test_triplets_and_a_loop_that_starts_off_the_grid():
    moves, _ = place([note(36, 0.7)], grid=1 / 3)
    assert moves[0][0] == pytest.approx(2 / 3)
    assert place([note(36, 0.58)], start=0.1, origin=0.1)[0][0][0] == pytest.approx(0.6)  # counted from the loop's start
    assert place([note(36, 0.15)], start=0.1)[0][0][0] == pytest.approx(0.25)  # not before the loop
    assert place([note(36, 5.1)])[0] == {}  # outside the loop


def test_a_loop_shorter_than_the_grid_changes_nothing():
    assert place([note(36, 0.3)], grid=1.0, start=0.2, end=0.7) == ({}, [])
