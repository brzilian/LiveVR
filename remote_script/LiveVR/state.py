"""Reads the part of the Live set the headset shows and reports only what changed.

Kept free of Live imports so it can be tested with fake objects. Polling a 4x4
(or 8x8) window on each display tick is cheap and simpler than wiring hundreds of
listeners; Phase 1 can move to listeners where it matters.
"""

EMPTY, STOPPED, QUEUED, PLAYING, RECORDING = range(5)
STATE_NAMES = ["empty", "stopped", "queued", "playing", "recording"]


def clip_slot_state(slot):
    if not slot.has_clip:
        return QUEUED if getattr(slot, "is_triggered", False) else EMPTY
    clip = slot.clip
    if getattr(clip, "is_recording", False):
        return RECORDING
    if clip.is_playing:
        return PLAYING
    if clip.is_triggered:
        return QUEUED
    return STOPPED


class SetMirror:
    """Remembers what was last sent, and yields OSC messages for anything new."""

    def __init__(self, width=4, height=4):
        self.width = width
        self.height = height
        self.track_offset = 0
        self.scene_offset = 0
        self.reset()

    def reset(self):
        self._sent = {}

    def _changed(self, key, value):
        if self._sent.get(key) != value:
            self._sent[key] = value
            return True
        return False

    def diff(self, song):
        """Yield (address, args) tuples for everything that changed since the last call."""
        tracks = list(song.visible_tracks)
        scenes = list(song.scenes)

        ring = (self.width, self.height, self.track_offset, self.scene_offset, len(tracks), len(scenes))
        if self._changed("ring", ring):
            yield "/livevr/ring", list(ring)

        tempo = round(float(song.tempo), 2)
        if self._changed("tempo", tempo):
            yield "/livevr/tempo", [tempo]

        playing = int(bool(song.is_playing))
        if self._changed("playing", playing):
            yield "/livevr/playing", [playing]

        for col in range(self.width):
            t = self.track_offset + col
            if t >= len(tracks):
                if self._changed(("track", col), ("", -1)):
                    yield "/livevr/track", [col, "", -1]
                for row in range(self.height):
                    if self._changed(("clip", col, row), (EMPTY, "", -1)):
                        yield "/livevr/clip", [col, row, EMPTY, "", -1]
                continue
            track = tracks[t]
            info = (track.name, int(track.color))
            if self._changed(("track", col), info):
                yield "/livevr/track", [col, info[0], info[1]]
            slots = list(track.clip_slots)
            for row in range(self.height):
                s = self.scene_offset + row
                if s >= len(slots):
                    value = (EMPTY, "", -1)
                else:
                    slot = slots[s]
                    state = clip_slot_state(slot)
                    if slot.has_clip:
                        value = (state, slot.clip.name, int(slot.clip.color))
                    else:
                        value = (state, "", -1)
                if self._changed(("clip", col, row), value):
                    yield "/livevr/clip", [col, row] + list(value)

    def beat(self, song):
        """The current whole beat while playing, for the headset's beat light."""
        if not song.is_playing:
            return None
        b = int(song.current_song_time)
        if self._changed("beat", b):
            return b
        return None
