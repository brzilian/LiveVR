"""Reads the part of the Live set the headset shows and reports only what changed.

Kept free of Live imports so it can be tested with fake objects. Polling the 8x8
session ring on each display tick is cheap and simpler than wiring hundreds of
listeners; we can move to listeners later where it matters.
"""

EMPTY, STOPPED, QUEUED, PLAYING, RECORDING = range(5)
STATE_NAMES = ["empty", "stopped", "queued", "playing", "recording"]

# Track stop button state, sent in /livevr/track.
TRACK_IDLE, TRACK_PLAYING, TRACK_STOPPING = range(3)
# Scene state, sent in /livevr/scene.
SCENE_IDLE, SCENE_QUEUED = range(2)

NO_COLOR = -1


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


def track_arm(track):
    """1 armed, 0 not armed, -1 can't be armed (group, return or audio-less tracks)."""
    if not getattr(track, "can_be_armed", True):
        return -1
    return int(bool(getattr(track, "arm", False)))


def track_stop_state(track):
    # Live: fired_slot_index -2 means "stop is queued"; playing_slot_index >= 0 means a clip plays.
    if getattr(track, "fired_slot_index", -1) == -2:
        return TRACK_STOPPING
    if getattr(track, "playing_slot_index", -1) >= 0:
        return TRACK_PLAYING
    return TRACK_IDLE


def mixer_strip(track, master=False):
    """What one mixer strip shows: (volume, volume text, pan, pan text, mute, solo, muted_via_solo).

    volume is Live's own fader position, 0..1 (0.85 is 0 dB), and pan is -1..1. volume is -1
    when the track has no fader, e.g. a MIDI track without an instrument. The texts are Live's
    own, so the headset shows exactly what Live shows. None if there is no mixer at all.
    """
    mixer = getattr(track, "mixer_device", None)
    if mixer is None:
        return None
    if master or getattr(track, "has_audio_output", True):
        volume, volume_text = _param(mixer.volume)
        pan, pan_text = _param(mixer.panning)
    else:
        volume, volume_text, pan, pan_text = -1.0, "", 0.0, ""
    if master:  # the master track has no mute or solo, and Live raises if you ask
        return volume, volume_text, pan, pan_text, 0, 0, 0
    return (volume, volume_text, pan, pan_text, int(bool(track.mute)), int(bool(track.solo)),
            int(bool(getattr(track, "muted_via_solo", False))))


def _param(p):
    value = float(p.value)
    return round(value, 4), str(p.str_for_value(value))


def meter_level(track):
    """The output meter, 0..1 on Live's meter scale, or -1 for a track that has none."""
    if not getattr(track, "has_audio_output", True):
        return -1.0
    try:
        return round(max(float(track.output_meter_left), float(track.output_meter_right)), 2)
    except (AttributeError, RuntimeError):
        return -1.0


def scene_color(scene):
    # Live 12 scenes can be uncolored; color_index is None then.
    if getattr(scene, "color_index", 0) is None:
        return NO_COLOR
    color = getattr(scene, "color", None)
    return NO_COLOR if color is None else int(color)


def clip_progress(clip):
    """(fraction 0..1 through the loop or the clip, loop length in beats) for a playing clip."""
    try:
        if getattr(clip, "looping", True):
            start, end = float(clip.loop_start), float(clip.loop_end)
        else:
            start, end = float(clip.start_marker), float(clip.end_marker)
        length = end - start
        if length <= 0:
            return None
        frac = (float(clip.playing_position) - start) / length
        return min(1.0, max(0.0, frac)), length
    except (AttributeError, TypeError, ValueError):
        return None


class SetMirror:
    """Remembers what was last sent, and yields OSC messages for anything new."""

    def __init__(self, width=8, height=8):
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

    def clamp(self, num_tracks, num_scenes):
        """Keep the ring inside the set: the last bank may show fewer tracks, never none."""
        self.track_offset = max(0, min(self.track_offset, max(0, num_tracks - self.width)))
        self.scene_offset = max(0, min(self.scene_offset, max(0, num_scenes - self.height)))

    def move(self, d_tracks, d_scenes, num_tracks, num_scenes):
        self.track_offset += int(d_tracks)
        self.scene_offset += int(d_scenes)
        self.clamp(num_tracks, num_scenes)

    def diff(self, song):
        """Yield (address, args) tuples for everything that changed since the last call."""
        tracks = list(song.visible_tracks)
        scenes = list(song.scenes)
        self.clamp(len(tracks), len(scenes))

        ring = (self.width, self.height, self.track_offset, self.scene_offset, len(tracks), len(scenes))
        if self._changed("ring", ring):
            yield "/livevr/ring", list(ring)

        tempo = round(float(song.tempo), 2)
        if self._changed("tempo", tempo):
            yield "/livevr/tempo", [tempo]

        playing = int(bool(song.is_playing))
        if self._changed("playing", playing):
            yield "/livevr/playing", [playing]

        for row in range(self.height):
            s = self.scene_offset + row
            if s < len(scenes):
                scene = scenes[s]
                info = (str(getattr(scene, "name", "")), scene_color(scene),
                        SCENE_QUEUED if getattr(scene, "is_triggered", False) else SCENE_IDLE)
            else:
                info = ("", NO_COLOR, -1)  # -1: no scene here
            if self._changed(("scene", row), info):
                yield "/livevr/scene", [row] + list(info)

        for col in range(self.width):
            t = self.track_offset + col
            if t >= len(tracks):
                if self._changed(("track", col), ("", NO_COLOR, -1, TRACK_IDLE)):
                    yield "/livevr/track", [col, "", NO_COLOR, -1, TRACK_IDLE]
                for row in range(self.height):
                    if self._changed(("clip", col, row), (EMPTY, "", NO_COLOR)):
                        yield "/livevr/clip", [col, row, EMPTY, "", NO_COLOR]
                continue
            track = tracks[t]
            info = (track.name, int(track.color), track_arm(track), track_stop_state(track))
            if self._changed(("track", col), info):
                yield "/livevr/track", [col] + list(info)
            slots = list(track.clip_slots)
            for row in range(self.height):
                s = self.scene_offset + row
                if s >= len(slots):
                    value = (EMPTY, "", NO_COLOR)
                else:
                    slot = slots[s]
                    state = clip_slot_state(slot)
                    if slot.has_clip:
                        value = (state, slot.clip.name, int(slot.clip.color))
                    else:
                        value = (state, "", NO_COLOR)
                if self._changed(("clip", col, row), value):
                    yield "/livevr/clip", [col, row] + list(value)

    def _strips(self, song):
        """(slot, track or None, is_master) for each mixer strip; the master is slot `width`."""
        tracks = list(song.visible_tracks)
        for col in range(self.width):
            t = self.track_offset + col
            yield col, (tracks[t] if t < len(tracks) else None), False
        yield self.width, getattr(song, "master_track", None), True

    def mixer(self, song):
        """Yield /livevr/mixer for each strip in the ring, and the master, that changed."""
        for slot, track, master in self._strips(song):
            strip = None if track is None else mixer_strip(track, master)
            if strip is not None and self._changed(("mixer", slot), strip):
                yield "/livevr/mixer", [slot] + list(strip)
            elif strip is None:
                self._sent.pop(("mixer", slot), None)  # send it again if a track comes back here

    def meters(self, song):
        """All meters in one message (the ring's tracks, then the master), or None if unchanged."""
        levels = tuple(-1.0 if track is None else meter_level(track)
                       for _, track, _ in self._strips(song))
        return list(levels) if self._changed("meters", levels) else None

    def progress(self, song):
        """Yield /livevr/clip/progress for playing clips in the ring whose position moved.

        The headset fills each playing tile's ring once per loop. It extrapolates between
        these (they arrive at Live's ~10 Hz tick) from the tempo and the loop length.
        """
        tracks = list(song.visible_tracks)
        for col in range(self.width):
            t = self.track_offset + col
            if t >= len(tracks):
                continue
            slots = list(tracks[t].clip_slots)
            for row in range(self.height):
                s = self.scene_offset + row
                key = ("pos", col, row)
                if s >= len(slots) or not slots[s].has_clip or not slots[s].clip.is_playing:
                    self._sent.pop(key, None)
                    continue
                p = clip_progress(slots[s].clip)
                if p is None:
                    continue
                frac, beats = round(p[0], 3), round(p[1], 3)
                if self._changed(key, (frac, beats)):
                    yield "/livevr/clip/progress", [col, row, float(frac), float(beats)]

    def beat(self, song):
        """The current whole beat while playing, for the headset's beat light."""
        if not song.is_playing:
            return None
        b = int(song.current_song_time)
        if self._changed("beat", b):
            return b
        return None
