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


CLIP_IDLE, CLIP_RECORDING, CLIP_STARTING = range(3)


def clip_recording(song):
    """(state, 1 if a track is armed) for recording new clips. Overdubbing an old clip doesn't count."""
    state, armed = CLIP_IDLE, 0
    for track in song.tracks:
        if track_arm(track) != 1:
            continue
        armed = 1
        slots = track.clip_slots
        playing, fired = getattr(track, "playing_slot_index", -1), getattr(track, "fired_slot_index", -1)
        if 0 <= playing < len(slots) and slots[playing].has_clip:
            clip = slots[playing].clip
            if clip.is_recording and not getattr(clip, "is_overdubbing", False):
                return CLIP_RECORDING, armed
        if 0 <= fired < len(slots) and getattr(slots[fired], "will_record_on_start", False):
            state = CLIP_STARTING
    return state, armed


def song_position(song):
    """(bar, beat, sixteenth), counted from 1 as Live shows them."""
    t = song.get_current_beats_song_time()
    try:
        return int(t.bars), int(t.beats), int(t.sub_division)
    except AttributeError:
        return tuple(int(part) for part in str(t).split(".")[:3])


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


MAX_RETURNS = 12  # Live's own limit


def send_levels(track):
    """The track's sends, one Live parameter per return track; none for a track without audio."""
    if not getattr(track, "has_audio_output", True):
        return []
    return list(getattr(track.mixer_device, "sends", ()))[:MAX_RETURNS]


MAX_MACROS = 16


def is_rack(device):
    return bool(getattr(device, "can_have_chains", False))


def shown_rack(song):
    """The rack whose macros the headset shows, or None.

    The selected device if it is a rack, else the rack that device sits in, else the
    first rack on the selected track, so a plain effect after a rack doesn't empty the panel.
    """
    track = song.view.selected_track
    if track is None:
        return None
    node = track.view.selected_device
    while node is not None and node != track:
        if is_rack(node):
            return node
        node = getattr(node, "canonical_parent", None)  # device -> chain -> rack -> ...
    return next((d for d in track.devices if is_rack(d)), None)


def rack_macros(rack):
    """The macro parameters Live shows on this rack, in order (Live 11 and later: 1 to 16)."""
    macros = [p for p in rack.parameters
              if str(getattr(p, "original_name", p.name)).startswith("Macro ")][:MAX_MACROS]
    return macros[:int(getattr(rack, "visible_macro_count", 8))]


def macros_mapped(rack, count):
    """For each shown macro, 1 if it is mapped to something. All 1 if this Live can't tell."""
    mapped = list(getattr(rack, "macros_mapped", ()))[:count]
    return [int(bool(m)) for m in mapped] + [1] * (count - len(mapped))


def macro_info(param):
    """(value 0..1, value text, name, enabled). The text is Live's own, e.g. "64" or "1.20 kHz"."""
    value = float(param.value)
    span = float(param.max) - float(param.min)
    return (round((value - param.min) / span, 4) if span > 0 else 0.0, str(param.str_for_value(value)),
            str(param.name), int(bool(getattr(param, "is_enabled", True))))


def rack_beside(song, step):
    """(track, rack) for the next (1) or previous (-1) rack in the set, going round at the ends.

    Counts racks that sit directly on a track. One nested in another rack is reached by
    selecting it in Live.
    """
    tracks = list(song.visible_tracks) + list(getattr(song, "return_tracks", [])) + [song.master_track]
    racks = [(t, d, tracks[t], device) for t in range(len(tracks))
             for d, device in enumerate(tracks[t].devices) if is_rack(device)]
    if not racks:
        return None
    here = (-1, -1)
    selected = song.view.selected_track
    if selected in tracks:
        node = shown_rack(song)
        devices = list(selected.devices)
        while node is not None and node not in devices:
            node = getattr(node, "canonical_parent", None)
        here = (tracks.index(selected), devices.index(node) if node is not None else -1)
    if step > 0:
        found = next((r for r in racks if r[:2] > here), racks[0])
    else:
        found = next((r for r in reversed(racks) if r[:2] < here), racks[-1])
    return found[2], found[3]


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
        self.rack = None
        self.rack_id = 0  # goes up each time another rack is shown; 0 before the first
        self.reset()

    def reset(self):
        self._sent = {}

    def forget(self, *keys):
        """Send these again, changed or not."""
        for key in keys:
            self._sent.pop(key, None)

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
                if self._changed(("track", col), ("", NO_COLOR, -1, TRACK_IDLE, 0)):
                    yield "/livevr/track", [col, "", NO_COLOR, -1, TRACK_IDLE, 0]
                for row in range(self.height):
                    if self._changed(("clip", col, row), (EMPTY, "", NO_COLOR)):
                        yield "/livevr/clip", [col, row, EMPTY, "", NO_COLOR]
                continue
            track = tracks[t]
            info = (track.name, int(track.color), track_arm(track), track_stop_state(track),
                    int(bool(getattr(track, "has_midi_input", False))))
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

    def transport(self, song):
        """Yield /livevr/transport and /livevr/position when they changed."""
        clip, armed = clip_recording(song)
        info = (int(bool(song.record_mode)), clip, armed, int(bool(song.session_record)), int(bool(song.metronome)),
                int(bool(getattr(song, "can_undo", True))), int(bool(getattr(song, "can_redo", True))),
                int(song.clip_trigger_quantization), int(song.signature_numerator), int(song.signature_denominator))
        if self._changed("transport", info):
            yield "/livevr/transport", list(info)
        position = song_position(song)
        if self._changed("position", position):
            yield "/livevr/position", list(position)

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

    def sends(self, song, refresh=False):
        """Yield /livevr/returns, /livevr/return and /livevr/sends for what changed.

        `refresh` sends all of it again: a lost packet would leave a send fader in the wrong place.
        """
        if refresh:
            for key in [k for k in self._sent if k == "returns" or k[0] in ("return", "sends")]:
                del self._sent[key]
        returns = list(getattr(song, "return_tracks", ()))[:MAX_RETURNS]
        if self._changed("returns", len(returns)):
            yield "/livevr/returns", [len(returns)]
        for i in range(MAX_RETURNS):
            if i >= len(returns):
                self._sent.pop(("return", i), None)  # send it again if a return comes back here
                continue
            info = (str(returns[i].name), int(returns[i].color)) + mixer_strip(returns[i])
            if self._changed(("return", i), info):
                yield "/livevr/return", [i] + list(info)
        for slot, track, master in self._strips(song):
            if master or track is None:
                self._sent.pop(("sends", slot), None)
                continue
            params = send_levels(track)
            if self._changed(("sends", slot), tuple(float(p.value) for p in params)):
                yield "/livevr/sends", [slot] + [x for p in params for x in _param(p)]

    def return_meters(self, song):
        """The return tracks' meters, or None if unchanged."""
        levels = tuple(meter_level(t) for t in list(getattr(song, "return_tracks", ()))[:MAX_RETURNS])
        return list(levels) if self._changed("return_meters", levels) and levels else None

    def macros(self, song, refresh=False):
        """Yield /livevr/rack and /livevr/macro for what changed on the shown rack.

        `refresh` sends all of it again. A lost packet here would leave the headset with
        another rack's id, and its dials would then do nothing until the next change.
        """
        rack = shown_rack(song)
        if rack != self.rack:
            self.rack = rack
            self.rack_id += 1
            refresh = True
        if refresh:
            for key in [k for k in self._sent if k == "rack" or k[0] == "macro"]:
                del self._sent[key]

        if rack is None:
            if self._changed("rack", (self.rack_id,)):
                yield "/livevr/rack", [self.rack_id, 0, "", "", NO_COLOR, 0]
            return
        track = song.view.selected_track
        params = rack_macros(rack)
        info = (self.rack_id, len(params), str(track.name), str(rack.name), int(track.color),
                int(bool(getattr(rack, "is_active", True))))
        if self._changed("rack", info):
            yield "/livevr/rack", list(info)
        for i, (param, mapped) in enumerate(zip(params, macros_mapped(rack, len(params)))):
            macro = macro_info(param) + (mapped,)
            if self._changed(("macro", i), macro):
                yield "/livevr/macro", [self.rack_id, i] + list(macro)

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
