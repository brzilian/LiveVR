"""The step sequencer's clip: which one is open, its notes, its playhead, and changes to them.

Like state.py this has no Live imports, so it can be tested with fake objects. The one Live class
it needs, for making new notes, is handed in.

Times on the wire are in beats from the start of the clip's loop. A note is named by its pitch and
start, because the headset can't know a new note's id yet. So each change can safely arrive twice:
the headset sends one again if it doesn't see it happen, as UDP may lose it.
"""

from .pads import BANK, NO_COLOR, drum_banks, drum_rack, scale_info

NO_CLIP, DRUM, NOTE = -1, 0, 1  # the clip's kind

BLOCK = 4.0             # notes are sent in blocks of this many beats, so that one change is one message
NOTES_PER_MESSAGE = 36  # 6 values of 5 bytes each; stays well inside one network packet
MAX_BLOCKS = 256        # of a longer clip only the start is shown
MESSAGES_PER_TICK = 8   # a big clip arrives over a few ticks instead of all at once
MANY_NOTES, MANY_EVERY = 500, 5  # a clip with more notes than this is read only every 5th tick
CLIP_REFRESH_TICKS = 10
DRUMS_EVERY_TICKS, DRUMS_REFRESH_LOOKS = 3, 4

SAME = 2e-3             # notes closer than this start together
SHORTEST = 1.0 / 32     # beats
AHEAD = 128.0           # beats after the loop to look for the next note
HOLD_TICKS = 5


def valid(thing):
    """Live's objects compare equal to None once they are deleted."""
    return not (thing is None or thing == None)  # noqa: E711


def session_midi_clip(clip):
    return (valid(clip) and bool(getattr(clip, "is_midi_clip", False))
            and not getattr(clip, "is_arrangement_clip", False))


def bar_beats(thing):
    """A bar of this clip or song, in beats (quarter notes)."""
    return 4.0 * int(thing.signature_numerator) / int(thing.signature_denominator)


class SequencerMirror:
    def __init__(self):
        self.on = False  # until the headset asks, the sequencer costs nothing
        self.clip = None
        self._detail = None  # the clip selected in Live when last looked at
        self._hold = 0
        self._shown = None
        self._id = 0  # goes up each time another clip is shown, or its loop starts elsewhere
        self.reset()

    def reset(self):
        """Send everything again."""
        self._ticks = 0
        self._sent = {}
        self._blocks = []     # what the clip has now
        self._sent_blocks = []
        self._next_block = 0
        self._look = True

    # -- which clip --------------------------------------------------------

    def show(self, song, on):
        if on:
            self.reset()  # the headset asks again when it hears nothing, and has forgotten the clip by then
            if not self._alive():
                self._open(song.view.detail_clip)
            self._detail = song.view.detail_clip
        self.on = bool(on)

    def hold(self):
        """The headset launched or moved something, and Live may select that clip. Don't open it."""
        self._hold = HOLD_TICKS

    def open(self, song, track, slot):
        """Open the slot's clip without launching it. An empty MIDI slot gets a clip of one bar."""
        if slot.has_clip:
            clip = slot.clip
        elif getattr(track, "has_midi_input", False):
            slot.create_clip(bar_beats(song))
            clip = slot.clip
        else:
            return
        if not session_midi_clip(clip):
            return
        self._open(clip)
        self._detail = clip
        song.view.detail_clip = clip  # so Live shows the same one

    def _open(self, clip):
        if session_midi_clip(clip):
            self.clip = clip

    def _alive(self):
        try:
            return valid(self.clip) and valid(self.clip.canonical_parent)
        except RuntimeError:
            return False

    def _follow_live(self, song):
        detail = song.view.detail_clip
        if self._hold > 0:
            self._hold -= 1
        elif valid(detail) and detail != self._detail:
            self._open(detail)
        self._detail = detail

    # -- what the headset sees ---------------------------------------------

    def _changed(self, key, value):
        if self._sent.get(key) != value:
            self._sent[key] = value
            return True
        return False

    def diff(self, song):
        """Yield the messages for the open clip, its drums and its notes that changed."""
        if not self.on:
            return
        self._follow_live(song)
        ticks, self._ticks = self._ticks, self._ticks + 1
        if not self._alive():
            self.clip = None
        clip = self.clip
        slot = clip.canonical_parent if clip is not None else None
        track = slot.canonical_parent if slot is not None else None
        rack = drum_rack(track.devices) if track is not None else None
        start = float(clip.loop_start) if clip is not None else 0.0
        if (clip, start, rack) != self._shown:
            self._shown = (clip, start, rack)
            self._id += 1
            self.reset()
            ticks, self._ticks = 0, 1

        if ticks % CLIP_REFRESH_TICKS == 0:
            for key in ("clip", "scale", "head"):
                self._sent.pop(key, None)
        info = self._clip_info(song, clip, slot, track, rack)
        if self._changed("clip", info):
            yield "/livevr/seq/clip", info
        scale = scale_info(song)
        if scale and self._changed("scale", scale):
            yield "/livevr/scale", scale
        if clip is None:
            return
        if rack is not None and ticks % DRUMS_EVERY_TICKS == 0:
            for message in self._drums(rack, ticks % (DRUMS_EVERY_TICKS * DRUMS_REFRESH_LOOKS) == 0):
                yield message
        playing = int(bool(clip.is_playing))
        head = [self._id, float(clip.playing_position) - start if playing else 0.0, playing]
        if self._changed("head", head):
            yield "/livevr/seq/head", head
        for message in self._notes(clip, start, ticks):
            yield message

    def _clip_info(self, song, clip, slot, track, rack):
        if clip is None:
            return [self._id, NO_CLIP, "", NO_COLOR, "", 0.0, 4.0, 1.0, -1, -1]
        tracks, slots = list(song.visible_tracks), list(track.clip_slots)
        return [self._id, DRUM if rack is not None else NOTE, str(track.name), int(track.color), str(clip.name),
                float(clip.loop_end) - float(clip.loop_start), bar_beats(clip), 4.0 / int(clip.signature_denominator),
                tracks.index(track) if track in tracks else -1, slots.index(slot) if slot in slots else -1]

    def _drums(self, rack, refresh):
        banks = drum_banks(rack)
        for base in sorted(set(banks) | {k for k in self._sent if isinstance(k, int)}):
            bank = banks.get(base, ["", NO_COLOR] * BANK)
            if self._changed(base, bank) or refresh:
                yield "/livevr/seq/bank", [self._id, base] + bank

    def _notes(self, clip, start, ticks):
        count = sum(len(b) for b in self._blocks) // 6
        if self._look or count <= MANY_NOTES or ticks % MANY_EVERY == 0:
            self._look = False
            self._blocks = read_blocks(clip, start)
        blocks, sent = self._blocks, self._sent_blocks
        del sent[len(blocks):]
        sent.extend([None] * (len(blocks) - len(sent)))
        messages = 0
        for i, block in enumerate(blocks):
            if block != sent[i]:
                if messages >= MESSAGES_PER_TICK:
                    return
                sent[i] = block
                for message in self._block(i, block):
                    messages += 1
                    yield message
        if messages == 0 and blocks:
            # One block a tick goes out again, so a lost packet heals by itself.
            self._next_block = (self._next_block + 1) % len(blocks)
            for message in self._block(self._next_block, blocks[self._next_block]):
                yield message

    def _block(self, i, block):
        size = NOTES_PER_MESSAGE * 6
        parts = max(1, (len(block) + size - 1) // size)
        for part in range(parts):
            yield "/livevr/seq/notes", [self._id, i, part, parts] + block[part * size:(part + 1) * size]

    # -- changes -----------------------------------------------------------

    def clip_for(self, number):
        """The open clip, if this is still its id."""
        return self.clip if self.on and number == self._id and self._alive() else None

    def look_again(self):
        """The clip's notes changed: read them on the next tick, however many there are."""
        self._look = True

    def edit(self, song, what, args, make_note):
        """One change from the headset, as one Undo step in Live.

        `make_note(pitch, start, duration, velocity)` makes Live's description of a new note.
        """
        if not self.on or not args or int(args[0]) != self._id or not self._alive():
            return  # another clip is open by now
        args = [float(a) for a in args[1:]]
        if any(a != a or abs(a) > 1e6 for a in args):
            return
        song.begin_undo_step()
        try:
            if what == "clip_length" and len(args) >= 1:
                self._set_clip_length(args[0])
            elif what == "double" and len(args) >= 1:
                if abs(float(self.clip.loop_end) - float(self.clip.loop_start) - args[0]) < SAME:
                    self.clip.duplicate_loop()
            elif what == "add" and len(args) >= 4:
                self._add(int(args[0]), args[1], args[2], args[3], make_note)
            elif what == "remove" and len(args) >= 2:
                _, note = self._find(int(args[0]), args[1])
                if note is not None:
                    self.clip.remove_notes_by_id([note.note_id])
            elif what in ("velocity", "chance", "length") and len(args) >= 3:
                self._modify(what, int(args[0]), args[1], args[2])
        finally:
            song.end_undo_step()
        self._look = True

    def _pitch(self, pitch):
        """Live's own vector of this pitch's notes: it is what apply_note_modifications takes back."""
        start = min(0.0, float(self.clip.loop_start))
        return self.clip.get_notes_extended(pitch, 1, start, float(self.clip.loop_end) + AHEAD - start)

    def _find(self, pitch, at):
        """(all notes of this pitch, the one that starts here or None)"""
        if not 0 <= pitch <= 127:
            return [], None
        at += float(self.clip.loop_start)
        notes = self._pitch(pitch)
        return notes, next((n for n in notes if abs(float(n.start_time) - at) < SAME), None)

    @staticmethod
    def _room(notes, at):
        """Beats until the next note of the same pitch: two that overlap would cut each other off."""
        return min([float(n.start_time) - at for n in notes if float(n.start_time) > at + SAME] or [AHEAD])

    def _add(self, pitch, at, duration, velocity, make_note):
        notes, there = self._find(pitch, at)
        length = float(self.clip.loop_end) - float(self.clip.loop_start)
        if there is not None or not 0 <= pitch <= 127 or not 0 <= at < length:
            return
        at += float(self.clip.loop_start)
        shortened = False
        for n in notes:
            if float(n.start_time) < at and float(n.start_time) + float(n.duration) > at + 1e-6:
                n.duration = at - float(n.start_time)
                shortened = True
        if shortened:
            self.clip.apply_note_modifications(notes)
        duration = max(SHORTEST, min(duration, self._room(notes, at)))
        self.clip.add_new_notes((make_note(pitch, at, duration, max(1.0, min(127.0, velocity))),))

    def _modify(self, what, pitch, at, value):
        notes, note = self._find(pitch, at)
        if note is None:
            return
        if what == "velocity":
            note.velocity = max(1.0, min(127.0, value))
        elif what == "chance":
            note.probability = max(0.0, min(1.0, value / 100.0))
        else:
            note.duration = max(SHORTEST, min(value, self._room(notes, float(note.start_time))))
        self.clip.apply_note_modifications(notes)

    def _set_clip_length(self, beats):
        if not 0.25 <= beats <= MAX_BLOCKS * BLOCK:
            return
        clip = self.clip
        end = float(clip.loop_start) + beats
        if abs(end - float(clip.loop_end)) < SAME:
            return
        clip.loop_end = end
        # A clip that plays past its loop's end doesn't come back by itself. Step back whole loops.
        if clip.is_playing and clip.looping:
            past = float(clip.playing_position) - end
            if past >= 0:
                clip.move_playing_pos(-beats * (int(past / beats) + 1))


def read_blocks(clip, start):
    """The notes in the clip's loop: for each 4 beats a flat list of (pitch, start, duration, velocity, chance, muted)."""
    length = min(float(clip.loop_end) - start, MAX_BLOCKS * BLOCK)
    if length <= 0:
        return []
    blocks = [[] for _ in range(int((length - 1e-6) // BLOCK) + 1)]
    notes = sorted(clip.get_notes_extended(0, 128, start, length), key=lambda n: (n.start_time, n.pitch))
    for n in notes:
        at = float(n.start_time) - start
        if 0 <= at < length:
            blocks[int(at // BLOCK)].extend([
                int(n.pitch), at, float(n.duration), int(round(n.velocity)),
                int(round(float(getattr(n, "probability", 1.0)) * 100)), int(bool(n.mute))])
    return blocks
