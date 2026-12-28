"""What the headset's drum and note pads need from Live: a track to play, the drums in its
Drum Rack, the set's scale, and the notes Live is about to play on that track.

The pads' notes themselves don't come through here; they go through the bridge app. Like
state.py this has no Live imports, so it can be tested with fake objects.
"""

DRUM, NOTE = range(2)
NO_COLOR = -1
BANK = 16
LOWEST_BANK = -12  # banks line up with C1 (36), Live's own starting view: -12, 4, 20, 36 ... 116

# Notes are announced this long before they sound, so the pads light up on time although
# Live only runs this script about ten times a second.
LOOKAHEAD_SECONDS = 0.3
# One look ends, and the next begins, a hair before the beat (in beats). Most notes are right on
# the grid, where rounding could otherwise put them in both looks or in neither.
HAIR = 1e-3


def drum_rack(devices):
    """The first Drum Rack among these devices or inside the racks among them, or None."""
    for device in devices:
        if getattr(device, "can_have_drum_pads", False):
            return device
        if getattr(device, "can_have_chains", False):
            for chain in device.chains:
                found = drum_rack(chain.devices)
                if found is not None:
                    return found
    return None


def pad_mode(track):
    """DRUM, NOTE, or None for a track the pads can't play."""
    if not (getattr(track, "has_midi_input", False) and getattr(track, "can_be_armed", False)):
        return None
    if drum_rack(track.devices) is not None:
        return DRUM
    return NOTE if getattr(track, "has_audio_output", False) else None  # no output: no instrument


def instrument_name(track):
    rack = drum_rack(track.devices)
    if rack is not None:
        return str(rack.name)
    # Live's device types: 1 instrument, 2 audio effect, 4 MIDI effect.
    return next((str(d.name) for d in track.devices if int(getattr(d, "type", 0)) == 1), "")


def drum_banks(rack):
    """{lowest note: [name, rgb] x 16} for each bank of the Drum Rack with a drum in it.

    An empty pad is "" and -1. The first and last bank reach outside the 128 notes.
    """
    banks = {}
    for pad in rack.drum_pads:
        chains = pad.chains
        if not chains:
            continue
        note = int(pad.note)
        base = (note - LOWEST_BANK) // BANK * BANK + LOWEST_BANK
        bank = banks.setdefault(base, ["", NO_COLOR] * BANK)
        bank[(note - base) * 2:(note - base) * 2 + 2] = [str(pad.name), int(chains[0].color)]
    return banks


def playing_clip(track):
    slot = getattr(track, "playing_slot_index", -1)
    if slot < 0:
        return None
    clip = track.clip_slots[slot].clip
    return clip if clip is not None and getattr(clip, "is_midi_clip", False) else None


def scale_info(song):
    """[root, name, interval, ...] of the set's scale. Empty before Live 12."""
    intervals = [int(i) for i in getattr(song, "scale_intervals", ())]
    return [int(song.root_note), str(song.scale_name)] + intervals if intervals else []


class PadsMirror:
    """The pads' track for each mode, and what was last sent about it."""

    def __init__(self):
        self.mode = None  # until the headset asks, the pads cost nothing
        self._tracks = [None, None]
        self._armed = None  # the track the pads armed, to be disarmed when they leave it
        self._shown = None
        self._id = 0  # goes up each time another track or Drum Rack is shown
        self.reset()

    def reset(self):
        """Send everything again."""
        self._sent = {}
        self._forget_notes()

    def _forget_notes(self):
        self._clip = None
        self._heard = self._until = 0.0

    def track(self, song):
        """The track the pads play now, or None. Picks one if there is none, or it was deleted."""
        if self.mode is None:
            return None
        track = self._tracks[self.mode]
        if track is None or track not in song.tracks or pad_mode(track) != self.mode:
            track = self._tracks[self.mode] = self._first(song)
        return track

    def _first(self, song):
        """The selected track if the pads can play it, else an armed one, else the first that fits."""
        fitting = self._fitting(song)
        selected = song.view.selected_track
        if selected in fitting:
            return selected
        return next((t for t in fitting if t.arm), fitting[0] if fitting else None)

    def _fitting(self, song):
        return [t for t in song.tracks if pad_mode(t) == self.mode]

    def show(self, song, mode, arm, set_arm):
        """Switch to drums or notes. `set_arm(track, on)` arms the way the mixer does."""
        self.mode = DRUM if mode == DRUM else NOTE
        if arm:
            self.arm(song, set_arm)

    def step(self, song, step, set_arm):
        """Go to the next (1) or previous (-1) track that fits, going round at the ends."""
        if self.mode is None:
            return
        fitting = self._fitting(song)
        if not fitting:
            return
        here = self.track(song)
        self._tracks[self.mode] = fitting[(fitting.index(here) + step) % len(fitting)]
        self.arm(song, set_arm)

    def arm(self, song, set_arm):
        """Arm the pads' track, and disarm the one the pads armed before it."""
        track = self.track(song)
        if track is None:
            return
        old, was_armed = self._armed, track.arm
        if old is not None and old != track:
            self._armed = None
            if old in song.tracks and old.arm:
                set_arm(old, False)
        if not was_armed:
            set_arm(track, True)
            self._armed = track

    def _changed(self, key, value):
        if self._sent.get(key) != value:
            self._sent[key] = value
            return True
        return False

    def diff(self, song, refresh=False):
        """Yield the messages for the pads' track, its drums and the set's scale that changed."""
        if self.mode is None:
            return
        if refresh:
            # A lost packet must not leave a drum missing. Banks that are empty now stay noted,
            # so that they are sent as empty once more too.
            for key in list(self._sent):
                self._sent[key] = None
        track = self.track(song)
        rack = drum_rack(track.devices) if track is not None and self.mode == DRUM else None
        if (track, rack) != self._shown:
            self._shown = (track, rack)
            self._id += 1
            for key in [k for k in self._sent if isinstance(k, int)]:
                del self._sent[key]
            self._forget_notes()

        info = [self._id, self.mode, "", NO_COLOR, "", 0]
        if track is not None:
            info = [self._id, self.mode, str(track.name), int(track.color), instrument_name(track), int(bool(track.arm))]
        if self._changed("track", info):
            yield "/livevr/pads/track", info

        if rack is not None:
            banks = drum_banks(rack)
            for base in sorted(set(banks) | {k for k in self._sent if isinstance(k, int)}):
                bank = banks.get(base, ["", NO_COLOR] * BANK)
                if self._changed(base, bank):
                    yield "/livevr/pads/bank", [self._id, base] + bank

        scale = scale_info(song)
        if scale and self._changed("scale", scale):
            yield "/livevr/scale", scale

    def notes(self, song):
        """Yield /livevr/pads/note for each note the playing clip will start soon, once each."""
        track = self._tracks[self.mode] if self.mode is not None else None
        clip = playing_clip(track) if track is not None and song.is_playing else None
        if clip is None:
            self._clip = None
            return
        now, tempo = float(song.current_song_time), float(song.tempo)
        jumped = not self._heard <= now <= self._heard + 2 * tempo / 60  # the playhead was moved
        if clip != self._clip or jumped:
            self._clip = clip
            self._until = now
        self._heard = now
        start = max(self._until, now)
        self._until = max(start, now + LOOKAHEAD_SECONDS * tempo / 60)
        for delay, note in clip_notes(clip, start - now - HAIR, self._until - now - HAIR):
            yield "/livevr/pads/note", [int(note.pitch), float(delay), float(note.duration)]


def clip_notes(clip, begin, end):
    """(beats from now, note) for the notes a clip starts between `begin` and `end` beats from now."""
    position = float(clip.playing_position)
    loop_start, loop_end = float(clip.loop_start), float(clip.loop_end)
    length = loop_end - loop_start
    # Past the loop's end a looped clip just runs on; it doesn't come back into the loop.
    loops = bool(clip.looping) and length > 0 and position < loop_end
    stop = float("inf") if clip.looping else loop_end
    at = begin
    while at < end - 1e-6:
        here = position + at
        if loops:
            if here >= loop_end - 1e-6:
                past = max(0.0, here - loop_end) % length
                here = loop_start + (past if past > 1e-6 else 0.0)  # exactly on the loop's first note
            span = min(end - at, loop_end - here)
        else:
            span = min(end - at, stop - here)
        if span <= 0:
            return
        for note in clip.get_notes_extended(0, 128, here, span):
            if not note.mute:
                yield at + float(note.start_time) - here, note
        at += span
