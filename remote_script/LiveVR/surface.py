"""The LiveVR control surface: OSC over UDP to and from the headset.

Live runs Remote Scripts on its main thread and only lets them act on a timer
(about every 100 ms). That tick is why notes do not come through here: they go
through the bridge app and the IAC bus instead. Control and state are fine at
this rate.

Messages in (UDP 9010):
  /livevr/hello  [i reply_port] [i width] [i height]   register the headset, get full state
  /livevr/ping   i seq                                 answered with /livevr/pong i seq
  /livevr/clip/fire   i col i row                      launch a clip in the window (an empty slot
                                                       only on an armed track, where it records)
  /livevr/track/stop  i col
  /livevr/scene/fire  i row
  /livevr/stop_all                                     stop every clip in the set
  /livevr/transport/play, /livevr/transport/stop
  /livevr/ring   i track_offset i scene_offset         move the window to an absolute place
  /livevr/ring/move  i d_tracks i d_scenes             move the window by a step (1) or a bank (8)
  /livevr/workspace  s perform|produce                 Perform refuses editing commands

Messages out (to the headset, default UDP 9011):
  /livevr/ring i width i height i track_offset i scene_offset i num_tracks i num_scenes
  /livevr/tempo f bpm      /livevr/playing i 0|1      /livevr/beat i beat
  /livevr/track i col s name i rgb i arm i stop      arm: 1 on 0 off -1 can't; stop: 0 idle 1 playing 2 stopping
  /livevr/scene i row s name i rgb i state           state: 0 idle 1 queued -1 no scene
  /livevr/clip  i col i row i state s name i rgb      state: 0 empty 1 stopped 2 queued 3 playing 4 recording
  /livevr/clip/progress i col i row f fraction f loop_beats   playing clips only
  /livevr/pong  i seq
"""

import errno
import logging
import os
import socket

from ableton.v2.control_surface import ControlSurface

from . import osc
from .state import SetMirror

LISTEN_PORT = 9010
DEFAULT_REPLY_PORT = 9011

# Editing commands the Perform workspace locks (spec WSP-2). None are implemented yet;
# the guard is here so they can't slip through when they are.
EDIT_COMMANDS = frozenset([
    "/livevr/clip/delete", "/livevr/clip/duplicate", "/livevr/clip/quantize", "/livevr/clip/length",
])

logger = logging.getLogger("livevr")


class LiveVRSurface(ControlSurface):
    def __init__(self, c_instance):
        ControlSurface.__init__(self, c_instance)
        self._start_logging()
        self._mirror = SetMirror()
        self._headset = None
        self._workspace = "perform"
        self._highlight = None
        self._sock = None
        try:
            self._sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
            self._sock.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
            self._sock.bind(("0.0.0.0", LISTEN_PORT))
            self._sock.setblocking(False)
            self.show_message("LiveVR: listening for the headset on UDP %d" % LISTEN_PORT)
            logger.info("LiveVR started, listening on UDP %d", LISTEN_PORT)
        except OSError as exc:
            self.show_message("LiveVR: could not open UDP %d (%s)" % (LISTEN_PORT, exc))
            logger.error("Could not bind UDP %d: %s", LISTEN_PORT, exc)
            self._sock = None
        self.schedule_message(0, self._tick)

    # -- logging to Remote Scripts/LiveVR/logs/livevr.log ---------------------

    def _start_logging(self):
        log_dir = os.path.join(os.path.dirname(os.path.realpath(__file__)), "logs")
        try:
            os.makedirs(log_dir, exist_ok=True)
            self._log_handler = logging.FileHandler(os.path.join(log_dir, "livevr.log"))
            self._log_handler.setFormatter(logging.Formatter("%(asctime)s %(levelname)s %(message)s"))
            logger.addHandler(self._log_handler)
            logger.setLevel(logging.INFO)
        except OSError:
            self._log_handler = None

    # -- the tick ----------------------------------------------------------

    def _tick(self):
        try:
            self._receive()
            self._push_changes()
        except Exception:  # never let an error stop the tick
            logger.exception("Error in LiveVR tick")
        self.schedule_message(1, self._tick)

    def _receive(self):
        if self._sock is None:
            return
        while True:
            try:
                data, addr = self._sock.recvfrom(2048)
            except OSError as exc:
                if exc.errno in (errno.EAGAIN, errno.EWOULDBLOCK):
                    return
                raise
            try:
                address, args = osc.decode(data)
            except ValueError:
                continue
            self._handle(address, args, addr)

    def _send(self, address, args):
        if self._sock is None or self._headset is None:
            return
        try:
            self._sock.sendto(osc.encode(address, *args), self._headset)
        except OSError as exc:
            logger.warning("Send to %s failed: %s", self._headset, exc)

    def _push_changes(self):
        if self._headset is None:
            return
        song = self._live_song()
        for address, args in self._mirror.diff(song):
            self._send(address, args)
        for address, args in self._mirror.progress(song):
            self._send(address, args)
        self._update_highlight()
        beat = self._mirror.beat(song)
        if beat is not None:
            self._send("/livevr/beat", [beat])

    def _update_highlight(self):
        """Draw the session ring box in Live's Session view (spec SES-5)."""
        m = self._mirror
        box = (m.track_offset, m.scene_offset, m.width, m.height)
        if box == self._highlight:
            return
        self._highlight = box
        self._set_highlight(*box)

    def _set_highlight(self, track_offset, scene_offset, width, height):
        c_instance = getattr(self, "_c_instance", None)
        if c_instance is None:
            return
        try:
            c_instance.set_session_highlight(track_offset, scene_offset, width, height, False)
        except Exception as exc:  # not in every Live version; the box is only a nicety
            logger.info("Session highlight not available: %s", exc)

    def _live_song(self):
        # In ableton.v2 (Live 11 and 12) `song` is a property; in the older _Framework
        # base class it is a method. Accept both.
        song = self.song
        return song() if callable(song) else song

    # -- commands ----------------------------------------------------------

    def _handle(self, address, args, addr):
        song = self._live_song()
        if address in EDIT_COMMANDS and self._workspace == "perform":
            logger.info("Refused %s: editing is locked in Perform", address)
            return
        if address == "/livevr/hello":
            reply_port = int(args[0]) if args else DEFAULT_REPLY_PORT
            if len(args) >= 3:
                self._mirror.width = max(1, min(16, int(args[1])))
                self._mirror.height = max(1, min(16, int(args[2])))
            self._headset = (addr[0], reply_port)
            self._mirror.reset()
            self._highlight = None
            logger.info("Headset registered at %s:%d", *self._headset)
            self.show_message("LiveVR: headset connected (%s)" % addr[0])
        elif address == "/livevr/ping":
            if self._headset is None:
                self._headset = (addr[0], DEFAULT_REPLY_PORT)
            self._send("/livevr/pong", [int(args[0]) if args else 0])
        elif address == "/livevr/clip/fire":
            col = int(args[0])
            slot = self._slot(song, col, int(args[1]))
            if slot is None:
                return
            # Firing an empty slot records on an armed track (SES-6). On any other track Live
            # would stop the track instead; the panel has stop buttons for that, so a stray
            # tap on an empty tile does nothing.
            # A group track's slot launches the clips under it.
            if (slot.has_clip or getattr(slot, "controls_other_clips", False)
                    or getattr(self._track(song, col), "arm", False)):
                slot.fire()
        elif address == "/livevr/track/stop":
            track = self._track(song, int(args[0]))
            if track is not None:
                track.stop_all_clips()
        elif address == "/livevr/scene/fire":
            s = self._mirror.scene_offset + int(args[0])
            if 0 <= s < len(song.scenes):
                song.scenes[s].fire()
        elif address == "/livevr/stop_all":
            song.stop_all_clips()
        elif address == "/livevr/transport/play":
            song.start_playing()
        elif address == "/livevr/transport/stop":
            song.stop_playing()
        elif address == "/livevr/ring":
            self._mirror.track_offset = max(0, int(args[0]))
            self._mirror.scene_offset = max(0, int(args[1]))
            self._mirror.clamp(len(song.visible_tracks), len(song.scenes))
        elif address == "/livevr/ring/move":
            self._mirror.move(int(args[0]), int(args[1]), len(song.visible_tracks), len(song.scenes))
        elif address == "/livevr/workspace":
            name = str(args[0]).lower() if args else "perform"
            self._workspace = "produce" if name == "produce" else "perform"
            logger.info("Workspace: %s", self._workspace)
        else:
            logger.info("Unknown message %s %r", address, args)

    def _track(self, song, col):
        t = self._mirror.track_offset + col
        tracks = song.visible_tracks
        return tracks[t] if 0 <= t < len(tracks) else None

    def _slot(self, song, col, row):
        track = self._track(song, col)
        if track is None:
            return None
        s = self._mirror.scene_offset + row
        slots = track.clip_slots
        return slots[s] if 0 <= s < len(slots) else None

    def disconnect(self):
        logger.info("LiveVR stopping")
        self._set_highlight(-1, -1, -1, -1)
        if self._sock is not None:
            self._sock.close()
            self._sock = None
        if self._log_handler is not None:
            logger.removeHandler(self._log_handler)
        ControlSurface.disconnect(self)
