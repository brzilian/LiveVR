"""Editing actions of the Produce workspace: duplicate, quantize and delete clips, duplicate and delete scenes.

No Live imports, so it can be tested with fake objects.

The headset names a clip by its place in the set *and* its name. If another clip has moved into that
place meanwhile, nothing happens: better no change than the wrong clip deleted. Every request has a
number, and its answer is kept: the headset asks again when it hears nothing, as UDP may lose either
message, and that must not make a second copy.
"""

import math
from collections import OrderedDict

REFUSED, DONE, CHANGED, NOTHING = range(4)  # the answer: Live refused; done; that place holds something else now; nothing to do

KEEP_ANSWERS = 32
SAME = 2e-3               # beats: notes closer than this start together
SHORTEST = 1.0 / 32


class _Changed(Exception):
    pass


def _clip_slot(song, track, scene, name):
    tracks = song.visible_tracks
    if not 0 <= track < len(tracks):
        raise _Changed
    slots = tracks[track].clip_slots
    if not 0 <= scene < len(slots) or not slots[scene].has_clip or str(slots[scene].clip.name) != name:
        raise _Changed
    return tracks[track], slots[scene]


def _check_scene(song, scene, name):
    if not 0 <= scene < len(song.scenes) or str(song.scenes[scene].name) != name:
        raise _Changed


def count_clips(song, scene):
    """The clips in this scene on every track, also those outside the headset's window or in a folded group."""
    return sum(1 for t in song.tracks if scene < len(t.clip_slots) and t.clip_slots[scene].has_clip)


class Edits:
    def __init__(self):
        self._answers = OrderedDict()

    def handle(self, song, what, args, sequencer=None):
        """Does it, or repeats the answer if it was done before. Returns [number, answer, value].

        The value: the scene a copy went to, the clips in a scene, or how many notes moved.
        May raise what Live raises.
        """
        number = int(args[0])
        if number in self._answers:
            return self._answers[number]
        # Kept before it is tried: if Live refuses halfway, asking again must not do the first half twice.
        self._keep(number, REFUSED, 0)
        try:
            result, value = self._do(song, what, args[1:], sequencer)
        except _Changed:
            result, value = CHANGED, 0
        return self._keep(number, result, value)

    def _keep(self, number, result, value):
        self._answers[number] = answer = [number, result, int(value)]
        while len(self._answers) > KEEP_ANSWERS:
            self._answers.popitem(last=False)
        return answer

    def _do(self, song, what, args, sequencer):
        if what == "seq/quantize":
            number, pitch, grid = int(args[0]), int(args[1]), float(args[2])
            clip = sequencer.clip_for(number)
            if clip is None:
                raise _Changed
            moved = quantize(song, clip, grid, 1.0, pitch)
            sequencer.look_again()
            return (DONE if moved else NOTHING), moved
        if what.startswith("clip/"):
            scene = int(args[1])
            track, slot = _clip_slot(song, int(args[0]), scene, str(args[2]))
            if what == "clip/quantize":
                if not getattr(slot.clip, "is_midi_clip", False):
                    return NOTHING, 0
                moved = quantize(song, slot.clip, float(args[3]), int(args[4]) / 100.0)
                return (DONE if moved else NOTHING), moved
            if what == "clip/duplicate":
                return DONE, _undo_step(song, lambda: track.duplicate_clip_slot(scene))
            if what == "clip/delete":
                _undo_step(song, slot.delete_clip)
                return DONE, scene
        else:
            scene = int(args[0])
            _check_scene(song, scene, str(args[1]))
            if what == "scene/clips":
                return DONE, count_clips(song, scene)
            if what == "scene/duplicate":
                _undo_step(song, lambda: song.duplicate_scene(scene))
                return DONE, scene + 1
            if what == "scene/delete":
                if len(song.scenes) < 2:
                    return NOTHING, 0  # a set always has a scene
                _undo_step(song, lambda: song.delete_scene(scene))
                return DONE, scene
        return REFUSED, 0


def _undo_step(song, change):
    song.begin_undo_step()
    try:
        return change()
    finally:
        song.end_undo_step()


def plan(notes, grid, amount, start, end, origin):
    """Where the notes go: ({note id: (start, duration)} for those that change, [ids to remove]).

    Only notes from start to end, and they stay in there: one played just before the end of the loop
    goes to the last line of the grid, because at the end itself it would never sound. Of two notes of
    one pitch that land together the louder stays, and a note is cut short where the next one begins.
    """
    pitches = {}
    for n in notes:
        if start - 1e-6 <= float(n.start_time) < end - 1e-6:
            pitches.setdefault(int(n.pitch), []).append(n)
    moves, gone = {}, []
    for same in pitches.values():
        placed = []  # [new start, note]
        for n in sorted(same, key=lambda n: float(n.start_time)):
            old = float(n.start_time)
            line = origin + math.floor((old - origin) / grid + 0.5) * grid
            if line >= end - 1e-6:
                line -= grid
            if line < start - 1e-6:
                line += grid
            if not start - 1e-6 <= line < end - 1e-6:
                line = old  # the loop is shorter than the grid
            new = old + (line - old) * amount
            if placed and new - placed[-1][0] < SAME:
                if float(n.velocity) > float(placed[-1][1].velocity):
                    gone.append(placed[-1][1].note_id)
                    placed[-1] = [placed[-1][0], n]
                else:
                    gone.append(n.note_id)
                continue
            placed.append([new, n])
        for i, (new, n) in enumerate(placed):
            length = float(n.duration)
            if i + 1 < len(placed):
                length = max(SHORTEST, min(length, placed[i + 1][0] - new))
            if abs(new - float(n.start_time)) > 1e-6:
                moves[n.note_id] = (new, length)
            elif length < float(n.duration) - 1e-6 and placed[i + 1][0] < float(placed[i + 1][1].start_time) - 1e-6:
                moves[n.note_id] = (new, length)  # stays, but the next one came closer
    return moves, gone


def quantize(song, clip, grid, amount, pitch=None):
    """Moves the clip's notes toward the grid, as one Undo step. Returns how many moved or were merged.

    Not with Live's own Clip.quantize: that also applies the set's swing, and its documentation doesn't
    say which number means which grid. With a pitch, the grid counts from the start of the loop, as the
    sequencer's steps do; without one from the start of the clip's own time line, as in Live.
    """
    if not 0.01 < grid <= 16 or not 0 < amount <= 1:  # NaN fails too
        return 0
    start, end = float(clip.loop_start), float(clip.loop_end)
    origin = 0.0
    if pitch is not None:
        if not 0 <= pitch <= 127:
            return 0
        origin = start
    else:
        start = min(start, float(getattr(clip, "start_marker", start)))  # it may play a lead-in before the loop
    if end <= start:
        return 0

    def read():
        return clip.get_notes_extended(0 if pitch is None else pitch, 128 if pitch is None else 1, start, end - start)

    moves, gone = plan(read(), grid, amount, start, end, origin)
    if not moves and not gone:
        return 0

    def change():
        if gone:
            clip.remove_notes_by_id(gone)
        if moves:
            notes = read()  # Live takes back only its own list, and without the removed notes
            for n in notes:
                if n.note_id in moves:
                    n.start_time, n.duration = moves[n.note_id]
            clip.apply_note_modifications(notes)

    _undo_step(song, change)
    return len(moves) + len(gone)
