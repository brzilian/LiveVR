"""The LiveVR control surface: OSC over UDP to and from the headset.

Live runs Remote Scripts on its main thread and only lets them act on a timer
(about every 100 ms). That tick is why notes do not come through here: they go
through the bridge app and the IAC bus instead. Control and state are fine at
this rate.

Messages in (UDP 9010):
  /livevr/hello  i reply_port i width i height s key   register the headset, get full state
      key is what it got when it was paired with the bridge (see pairing.py). Everything
      else is ignored from an address that hasn't sent a hello with a paired key.
  /livevr/ping   i seq                                 answered with /livevr/pong i seq
  /livevr/clip/fire   i col i row                      fire a slot in the window, as Live does
  /livevr/track/stop  i col
  /livevr/scene/fire  i row
  /livevr/stop_all                                     stop every clip in the set
  /livevr/transport/play, /livevr/transport/stop
  /livevr/transport/tempo         f bpm                20..999
  /livevr/transport/record        i on                 Arrangement Record
  /livevr/transport/record_clip                        record a new clip on the armed tracks; again: loop it
  /livevr/transport/overdub       i on                 add to the MIDI clips that play
  /livevr/transport/metronome     i on
  /livevr/transport/quantization  i value              launch quantization, 0 None, 1 8 Bars .. 13 1/32, as in Live
  /livevr/transport/undo, /livevr/transport/redo
  /livevr/ring   i track_offset i scene_offset         move the window to an absolute place
  /livevr/ring/move  i d_tracks i d_scenes             move the window by a step (1) or a bank (8)
  /livevr/workspace  s perform|produce                 Perform refuses editing commands
  /livevr/mixer/volume  i track f value                Live's fader position 0..1 (0.85 is 0 dB)
  /livevr/mixer/pan     i track f value                -1 left .. 1 right
  /livevr/mixer/mute    i track i on
  /livevr/mixer/solo    i track i on                   follows Live's Exclusive Solo setting
  /livevr/mixer/arm     i track i on                   follows Live's Exclusive Arm setting
      track counts from the first track in the set, not from the window, so a drag can't
      land on another track when the window moves. -1 is the master (volume and pan only), -2 the
      first return track, -3 the second and so on (all but arm).
  /livevr/mixer/send    i track i send f value         0..1, 1 is 0 dB; send 0 goes to the first return track
  /livevr/macro/set     i rack_id i macro f value      0..1; ignored unless rack_id is the rack shown now
  /livevr/rack/move     i step                         select the next (1) or previous (-1) rack in the set
  /livevr/device/show    i on                          the device panel is up; until then nothing is sent for it
  /livevr/device/step    i step                        the next (1) or previous (-1) track, or chain inside a rack
  /livevr/device/select  i list_id i device            select it; the selected rack: go inside; -1: back to the rack
  /livevr/device/set     i id i set                    show this set of up to 8 controls
  /livevr/device/value   i id i param f value          0..1 for a range, else the number of the choice
  /livevr/device/default i id i param                  a range back to its default
  /livevr/device/on      i id i on
  /livevr/device/choices i id i param i first          asks for 14 names of a list's choices
      list_id and id are those of /livevr/device/place and /shown; anything for an older one is ignored.
  /livevr/pads/mode     i mode i arm                   the pads play 0 drums or 1 notes; arm 1 arms their track
  /livevr/pads/step     i step                         the pads' next (1) or previous (-1) track that fits; arms it
  /livevr/pads/arm                                     arm the pads' track
  /livevr/seq/show      i on                           the step sequencer is open; until then nothing is sent for it
  /livevr/seq/open      i col i row                    open this slot's MIDI clip in it, without launching it;
                                                       an empty slot on a MIDI track gets a clip of one bar
  /livevr/seq/add       i id i pitch f start f length i velocity
  /livevr/seq/remove    i id i pitch f start
  /livevr/seq/velocity  i id i pitch f start i value   1..127
  /livevr/seq/chance    i id i pitch f start i percent
  /livevr/seq/length    i id i pitch f start f beats   ends at the next note of that pitch at the latest
  /livevr/seq/clip_length  i id f beats                notes past the end are kept
  /livevr/seq/double    i id f beats                   twice as long, notes copied; ignored unless it is this long now
  /livevr/seq/quantize  i request i id i pitch f grid  move this pitch's notes onto the grid, in beats
      id is the open clip's, from /livevr/seq/clip. Times are beats from the start of the clip's loop.
  /livevr/clip/duplicate   i request i track i scene s name        into the track's next free slot
  /livevr/clip/quantize    i request i track i scene s name f grid i percent
  /livevr/clip/delete      i request i track i scene s name
  /livevr/scene/duplicate  i request i scene s name                inserted right below
  /livevr/scene/delete     i request i scene s name
  /livevr/scene/clips      i request i scene s name                how many clips it has, on all tracks
      Track and scene count from the first in the set; the name must still match. Each is answered with
      /livevr/edit; the same request number again only gets the same answer again. See edits.py.

Messages out (to the headset, default UDP 9011):
  /livevr/ring i width i height i track_offset i scene_offset i num_tracks i num_scenes
  /livevr/tempo f bpm      /livevr/playing i 0|1      /livevr/beat i beat
  /livevr/transport i record i clip i armed i overdub i metronome i can_undo i can_redo
                    i quantization i numerator i denominator
      clip: 0 idle 1 recording a new clip 2 about to; armed: some track can record.
      Tempo, playing and transport are sent again every second.
  /livevr/position i bar i beat i sixteenth            counted from 1, in the set's time signature
  /livevr/track i col s name i rgb i arm i stop i midi
      arm: 1 on 0 off -1 can't; stop: 0 idle 1 playing 2 stopping; midi 1: its clips hold notes
  /livevr/scene i row s name i rgb i state           state: 0 idle 1 queued -1 no scene
  /livevr/clip  i col i row i state s name i rgb      state: 0 empty 1 stopped 2 queued 3 playing 4 recording
  /livevr/clip/progress i col i row f fraction f loop_beats   playing clips only
  /livevr/mixer i slot f volume s text f pan s text i mute i solo i muted_by_solo
      slot is the column, or the ring width for the master; volume -1: the track has no fader
  /livevr/meters f level ...                          one per column, then the master; -1: no meter
  /livevr/returns i count                             how many return tracks the set has
  /livevr/return i index s name i rgb f volume s text f pan s text i mute i solo i muted_by_solo
  /livevr/sends i slot (f value s text) ...           one pair per return track; none: a track without audio
      returns and sends are sent again every second
  /livevr/returns/meters f level ...
  /livevr/rack  i rack_id i macros s track s rack i rgb i on     macros 0: no rack to show
  /livevr/macro i rack_id i macro f value s text s name i enabled i mapped
      value 0..1; rack and macros are sent again every second
  /livevr/device/place i list_id i where s name i number i count i rgb i devices i selected s rack
      where: 0 track 1 chain 2 drum; rack: the one that chain is in, "" on a track; selected -1: no devices
  /livevr/device/chip  i list_id i device s name i kind i on       kind: 0 device 1 rack 2 plug-in 3 rack with no chains
  /livevr/device/shown i id s name i kind i has_switch i on i active i set i sets
      active 0: it is off, or the rack around it is
  /livevr/device/sets  i id i first s name ...
  /livevr/device/control i id i set i slot i param i kind f value s text s name i state i choices
      kind: 0 none 1 range 2 switch 3 list; state: 1 a macro holds it + 2 no effect now + 4 automated.
      All of these are sent again every second.
  /livevr/device/choices i id i param i first s name ...
  /livevr/pads/track i id i mode s track i rgb s instrument i armed     rgb -1: no track fits
  /livevr/pads/bank  i id i lowest_note (s name i rgb) x 16     rgb -1: an empty pad
  /livevr/pads/note  i note f delay f length           Live is about to play this; times in beats
  /livevr/scale i root s name i interval ...           the set's scale; pads and scale are sent only
      after /livevr/pads/mode, and again every second (the scale after /livevr/seq/show too)
  /livevr/seq/clip  i id i kind s track i rgb s clip f length f bar f beat i track_index i scene_index
      kind: 0 drums 1 notes -1 no clip is open. Length, bar and beat (of its time signature) in beats
  /livevr/seq/bank  i id i lowest_note (s name i rgb) x 16     as for the pads
  /livevr/seq/head  i id f position i playing
  /livevr/seq/notes i id i block i part i parts (i pitch f start f length i velocity i chance i muted) ...
      a block is 4 beats; one with many notes comes in parts
  /livevr/edit  i request i answer i value             0 refused 1 done 2 something else is there now 3 nothing to do
      value: the scene of the copy, the number of clips, or the number of notes moved
  /livevr/pong  i seq
"""

import errno
import logging
import os
import socket

from ableton.v2.control_surface import ControlSurface

from . import osc
from .device import DeviceMirror
from .edits import DONE, REFUSED, Edits
from .pairing import is_paired
from .pads import PadsMirror
from .sequencer import SequencerMirror
from .state import SetMirror, rack_beside, rack_macros, send_levels

LISTEN_PORT = 9010
DEFAULT_REPLY_PORT = 9011
MACRO_REFRESH_TICKS = 10  # about a second
TRANSPORT_REFRESH_TICKS = 10
SENDS_REFRESH_TICKS = 10
MIN_TEMPO, MAX_TEMPO = 20.0, 999.0  # Live's own limits
QUANTIZATIONS = 14
PADS_EVERY_TICKS = 3      # a Drum Rack has 128 pads to look through
PADS_REFRESH_LOOKS = 4    # about a second

# These are answered, see edits.py.
REQUESTS = frozenset([
    "/livevr/clip/delete", "/livevr/clip/duplicate", "/livevr/clip/quantize",
    "/livevr/scene/delete", "/livevr/scene/duplicate", "/livevr/scene/clips", "/livevr/seq/quantize",
])
# Editing commands the Perform workspace locks (spec WSP-2).
EDIT_COMMANDS = REQUESTS | frozenset([
    "/livevr/seq/open", "/livevr/seq/add", "/livevr/seq/remove", "/livevr/seq/velocity", "/livevr/seq/chance",
    "/livevr/seq/length", "/livevr/seq/clip_length", "/livevr/seq/double",
])
# These don't make Live select another clip. After any other, the sequencer stays on its clip for a moment.
QUIET_COMMANDS = ("/livevr/hello", "/livevr/ping", "/livevr/workspace", "/livevr/seq/", "/livevr/mixer/", "/livevr/macro/",
                  "/livevr/device/show", "/livevr/device/set", "/livevr/device/value", "/livevr/device/default",
                  "/livevr/device/on", "/livevr/device/choices")

logger = logging.getLogger("livevr")


class LiveVRSurface(ControlSurface):
    def __init__(self, c_instance):
        ControlSurface.__init__(self, c_instance)
        self._start_logging()
        self._mirror = SetMirror()
        self._headset = None
        self._allowed = {}   # address -> its key
        self._refused = None  # the last address turned away, so it is reported once
        self._workspace = "perform"
        self._highlight = None
        self._mixer_error = None
        self._sends_error = None
        self._sends_ticks = 0
        self._macro_error = None
        self._macro_ticks = 0
        self._transport_error = None
        self._transport_ticks = 0
        self._pads = PadsMirror()
        self._pads_error = None
        self._pads_ticks = 0
        self._seq = SequencerMirror()
        self._seq_error = None
        self._device = DeviceMirror()
        self._device_error = None
        self._edits = Edits()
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
        # A lost packet would leave a record light wrong until the next change, so repeat these.
        self._transport_ticks += 1
        if self._transport_ticks % TRANSPORT_REFRESH_TICKS == 0:
            self._mirror.forget("tempo", "playing", "transport", "position")
        for address, args in self._mirror.diff(song):
            self._send(address, args)
        for address, args in self._mirror.progress(song):
            self._send(address, args)
        self._push_transport(song)
        self._push_mixer(song)
        self._push_sends(song)
        self._push_macros(song)
        self._push_device(song)
        self._push_pads(song)
        self._push_sequencer(song)
        self._update_highlight()
        beat = self._mirror.beat(song)
        if beat is not None:
            self._send("/livevr/beat", [beat])

    def _push_transport(self, song):
        # Guarded like the mixer.
        try:
            for address, args in self._mirror.transport(song):
                self._send(address, args)
        except Exception as exc:
            if str(exc) != self._transport_error:
                self._transport_error = str(exc)
                logger.exception("Could not read the transport")

    def _push_mixer(self, song):
        # On its own guard: a mixer error must not also stop the clip grid's updates.
        try:
            for address, args in self._mirror.mixer(song):
                self._send(address, args)
            levels = self._mirror.meters(song)
            if levels is not None:
                self._send("/livevr/meters", levels)
        except Exception as exc:
            if str(exc) != self._mixer_error:  # log it once, not ten times a second
                self._mixer_error = str(exc)
                logger.exception("Could not read the mixer")

    def _push_sends(self, song):
        # Guarded apart from the mixer, so the volume faders keep working if this fails.
        self._sends_ticks += 1
        try:
            for address, args in self._mirror.sends(song, self._sends_ticks % SENDS_REFRESH_TICKS == 0):
                self._send(address, args)
            levels = self._mirror.return_meters(song)
            if levels is not None:
                self._send("/livevr/returns/meters", levels)
        except Exception as exc:
            if str(exc) != self._sends_error:
                self._sends_error = str(exc)
                logger.exception("Could not read the sends")

    def _push_macros(self, song):
        # Guarded like the mixer, so a device Live can't describe doesn't stop the rest.
        self._macro_ticks += 1
        try:
            for address, args in self._mirror.macros(song, self._macro_ticks % MACRO_REFRESH_TICKS == 0):
                self._send(address, args)
        except Exception as exc:
            if str(exc) != self._macro_error:
                self._macro_error = str(exc)
                logger.exception("Could not read the rack's macros")

    def _push_device(self, song):
        try:
            for address, args in self._device.diff(song):
                self._send(address, args)
        except Exception as exc:
            self._report_device(exc, "read")

    def _report_device(self, exc, doing):
        if str(exc) != self._device_error:
            self._device_error = str(exc)
            logger.exception("Could not %s the device", doing)

    def _push_pads(self, song):
        ticks, self._pads_ticks = self._pads_ticks, self._pads_ticks + 1
        try:
            if ticks % PADS_EVERY_TICKS == 0:
                refresh = ticks % (PADS_EVERY_TICKS * PADS_REFRESH_LOOKS) == 0
                for address, args in self._pads.diff(song, refresh):
                    self._send(address, args)
            for address, args in self._pads.notes(song):
                self._send(address, args)
        except Exception as exc:
            if str(exc) != self._pads_error:
                self._pads_error = str(exc)
                logger.exception("Could not read the pads' track")

    def _push_sequencer(self, song):
        try:
            for address, args in self._seq.diff(song):
                self._send(address, args)
        except Exception as exc:
            self._report_sequencer(exc, "read")

    def _report_sequencer(self, exc, doing):
        if str(exc) != self._seq_error:
            self._seq_error = str(exc)
            logger.exception("Could not %s the sequencer's clip", doing)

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

    def _may(self, address, args, addr):
        """Only paired headsets get in, and only from the address they said hello from."""
        if address != "/livevr/hello":
            return addr in self._allowed
        key = str(args[3]) if len(args) >= 4 else ""
        try:
            paired = is_paired(key)
        except (OSError, ValueError) as exc:
            paired = False
            if self._refused != addr:
                logger.error("Could not read the paired headsets: %s", exc)
        if paired:
            # One address for each headset: its old one is free for another device now.
            self._allowed = {a: k for a, k in self._allowed.items() if k != key}
            self._allowed[addr] = key
            self._refused = None
            return True
        self._allowed.pop(addr, None)
        if self._headset is not None and self._headset[0] == addr[0]:
            self._headset = None
        if self._refused != addr:
            self._refused = addr
            logger.info("Refused %s:%d: not paired with the bridge on this Mac", *addr)
            self.show_message("LiveVR: a headset that isn't paired tried to connect (%s)" % addr[0])
        return False

    def _handle(self, address, args, addr):
        if not self._may(address, args, addr):
            return
        song = self._live_song()
        if address in EDIT_COMMANDS and self._workspace == "perform":
            logger.info("Refused %s: editing is locked in Perform", address)
            return
        if not address.startswith(QUIET_COMMANDS):
            self._seq.hold()
        if address in REQUESTS:
            self._handle_edit(song, address[len("/livevr/"):], args)
        elif address == "/livevr/hello":
            reply_port = int(args[0]) if args else DEFAULT_REPLY_PORT
            if len(args) >= 3:
                self._mirror.width = max(1, min(16, int(args[1])))
                self._mirror.height = max(1, min(16, int(args[2])))
            self._headset = (addr[0], reply_port)
            self._mirror.reset()
            self._pads.reset()
            self._seq.reset()
            self._device.reset()
            self._highlight = None
            logger.info("Headset registered at %s:%d", *self._headset)
            self.show_message("LiveVR: headset connected (%s)" % addr[0])
        elif address == "/livevr/ping":
            self._send("/livevr/pong", [int(args[0]) if args else 0])
        elif address == "/livevr/clip/fire":
            # Same as clicking the slot in Live: a clip launches; an empty slot records on an
            # armed track and stops the track otherwise; a group slot launches its clips.
            slot = self._slot(song, int(args[0]), int(args[1]))
            if slot is not None:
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
        elif address.startswith("/livevr/transport/"):
            self._handle_transport(song, address[len("/livevr/transport/"):], args)
        elif address == "/livevr/ring":
            self._mirror.track_offset = max(0, int(args[0]))
            self._mirror.scene_offset = max(0, int(args[1]))
            self._mirror.clamp(len(song.visible_tracks), len(song.scenes))
        elif address == "/livevr/ring/move":
            self._mirror.move(int(args[0]), int(args[1]), len(song.visible_tracks), len(song.scenes))
        elif address.startswith("/livevr/mixer/") and len(args) >= 2:
            self._handle_mixer(song, address[len("/livevr/mixer/"):], int(args[0]), *args[1:3])
        elif address == "/livevr/macro/set" and len(args) >= 3:
            self._set_macro(int(args[0]), int(args[1]), float(args[2]))
        elif address == "/livevr/rack/move" and args:
            found = rack_beside(song, int(args[0]))
            if found is not None:
                song.view.selected_track = found[0]
                song.view.select_device(found[1])
        elif address.startswith("/livevr/device/") and args:
            self._handle_device(song, address[len("/livevr/device/"):], args)
        elif address.startswith("/livevr/pads/"):
            self._handle_pads(song, address[len("/livevr/pads/"):], [int(a) for a in args])
        elif address.startswith("/livevr/seq/") and args:
            self._handle_sequencer(song, address[len("/livevr/seq/"):], args)
        elif address == "/livevr/workspace":
            name = str(args[0]).lower() if args else "perform"
            self._workspace = "produce" if name == "produce" else "perform"
            logger.info("Workspace: %s", self._workspace)
        else:
            logger.info("Unknown message %s %r", address, args)

    @staticmethod
    def _handle_transport(song, what, args):
        if what == "play":
            song.start_playing()
        elif what == "stop":
            song.stop_playing()
        elif what == "record_clip":
            song.trigger_session_record()
        elif what == "undo":
            if song.can_undo:
                song.undo()
        elif what == "redo":
            if song.can_redo:
                song.redo()
        elif not args:
            return
        elif what == "tempo":
            tempo = float(args[0])
            if tempo == tempo:  # not NaN
                song.tempo = max(MIN_TEMPO, min(MAX_TEMPO, tempo))
        elif what == "record":
            song.record_mode = bool(args[0])
        elif what == "overdub":
            song.session_record = bool(args[0])
        elif what == "metronome":
            song.metronome = bool(args[0])
        elif what == "quantization":
            value = int(args[0])
            if 0 <= value < QUANTIZATIONS:
                # Live's own enum type, because its Python API may refuse a plain number.
                song.clip_trigger_quantization = type(song.clip_trigger_quantization)(value)

    def _handle_mixer(self, song, what, index, value, level=None):
        master, returned = index == -1, index <= -2
        tracks = song.return_tracks if returned else song.visible_tracks
        place = -2 - index if returned else index
        if not master and not 0 <= place < len(tracks):
            return
        track = song.master_track if master else tracks[place]
        if what == "send":
            sends = [] if master or returned else send_levels(track)
            if level is not None and 0 <= int(value) < len(sends):
                self._set_level(sends[int(value)], float(level))
        elif what in ("volume", "pan"):
            if not master and not getattr(track, "has_audio_output", True):
                return
            mixer = track.mixer_device
            self._set_level(mixer.volume if what == "volume" else mixer.panning, float(value))
        elif master:
            return
        elif what == "mute":
            track.mute = bool(value)
        elif what == "solo":
            if value and getattr(song, "exclusive_solo", False):
                for other in list(song.tracks) + list(song.return_tracks):
                    if other != track and other.solo:
                        other.solo = False
            track.solo = bool(value)
        elif what == "arm":
            self._set_arm(song, track, bool(value))

    @staticmethod
    def _set_level(param, value):
        # Live refuses changes to a parameter that a macro controls; NaN fails both comparisons.
        if getattr(param, "is_enabled", True) and param.min - 1 < value < param.max + 1:
            param.value = max(param.min, min(param.max, value))

    @staticmethod
    def _set_arm(song, track, on):
        if not getattr(track, "can_be_armed", False):
            return
        if on and getattr(song, "exclusive_arm", False):
            for other in song.tracks:
                if other != track and other.can_be_armed and other.arm:
                    other.arm = False
        track.arm = on

    def _handle_pads(self, song, what, args):
        def set_arm(track, on):
            self._set_arm(song, track, on)

        if what == "mode" and len(args) >= 2:
            self._pads.show(song, args[0], bool(args[1]), set_arm)
        elif what == "step" and args:
            self._pads.step(song, args[0], set_arm)
        elif what == "arm":
            self._pads.arm(song, set_arm)
        self._pads_ticks = 0  # show the change on this tick

    def _handle_device(self, song, what, args):
        # Live refuses some changes, e.g. on a frozen track. That must not hold up the other messages.
        device = self._device
        try:
            a = [int(x) for x in args[:2]]
            if what == "show":
                device.show(a[0])
            elif what == "step":
                device.step(song, a[0])
            elif len(args) < 2:
                return
            elif what == "select":
                device.select(song, *a)
            elif what == "set":
                device.open_set(*a)
            elif what == "default":
                device.set_default(*a)
            elif what == "on":
                device.set_on(*a)
            elif what == "value" and len(args) >= 3:
                device.set_value(a[0], a[1], float(args[2]))
            elif what == "choices" and len(args) >= 3:
                names = device.choices(a[0], a[1], int(args[2]))
                if names is not None:
                    self._send("/livevr/device/choices", names)
        except Exception as exc:
            self._report_device(exc, "change")

    def _handle_sequencer(self, song, what, args):
        # Live refuses some changes, e.g. on a frozen track. That must not hold up the other messages.
        try:
            if what == "show":
                self._seq.show(song, bool(args[0]))
            elif what == "open" and len(args) >= 2:
                track, slot = self._track(song, int(args[0])), self._slot(song, int(args[0]), int(args[1]))
                if slot is not None:
                    self._seq.open(song, track, slot)
            else:
                self._seq.edit(song, what, args, self._make_note)
        except Exception as exc:
            self._report_sequencer(exc, "change")

    def _handle_edit(self, song, what, args):
        if not args:
            return
        try:
            answer = self._edits.handle(song, what, args, self._seq)
        except Exception:  # Live refuses some changes, e.g. on a frozen track or past its limit of scenes
            logger.exception("Could not do %s %r", what, args)
            answer = [int(args[0]), REFUSED, 0]
        if answer[1] == DONE and what in ("clip/duplicate", "scene/duplicate"):
            self._show_scene(song, answer[2])
        self._send("/livevr/edit", answer)

    def _show_scene(self, song, scene):
        """Moves the window just far enough to show this scene."""
        m = self._mirror
        m.scene_offset = max(scene - m.height + 1, min(scene, m.scene_offset))
        m.clamp(len(song.visible_tracks), len(song.scenes))

    @staticmethod
    def _make_note(pitch, start, duration, velocity):
        from Live.Clip import MidiNoteSpecification  # only Live has it
        return MidiNoteSpecification(pitch=pitch, start_time=start, duration=duration, velocity=velocity)

    def _set_macro(self, rack_id, index, value):
        # The id guards a drag that outlives its rack: Live's selection may just have changed.
        rack = self._mirror.rack
        if rack is None or rack_id != self._mirror.rack_id:
            return
        macros = rack_macros(rack)
        if not 0 <= index < len(macros) or not -1 < value < 2:  # NaN fails too
            return
        param = macros[index]
        if getattr(param, "is_enabled", True):  # off when another rack's macro controls this one
            param.value = param.min + max(0.0, min(1.0, value)) * (param.max - param.min)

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
