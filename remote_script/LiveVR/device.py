"""The device panel's side in Live: the selected device, its neighbors, and eight of its controls at a time.

Kept free of Live imports so it can be tested with fake objects. Only the set of controls
that the panel shows is read on each tick, so a device with hundreds costs no more than a
small one. Nothing is read until the headset says that the panel is up.
"""

import importlib
import logging

from .state import NO_COLOR, is_rack, macros_mapped, rack_macros

PER_SET = 8
CHOICES_PER_PACKET = 14  # a page of the panel's list
SETS_PER_PACKET = 16
NAME_LENGTH = 40         # longer ones don't fit on the panel, and packets must stay small
REFRESH_TICKS = 10       # about a second

# What a button in the row of devices stands for.
DEVICE, RACK, PLUGIN, EMPTY_RACK = range(4)
# Where that row is, for the arrows beside it.
ON_TRACK, IN_CHAIN, IN_DRUM = range(3)
# Control kinds.
NO_CONTROL, RANGE, SWITCH, LIST = range(4)
# Bits of a control's state.
HELD_BY_MACRO, NO_EFFECT, AUTOMATED = 1, 2, 4

IRRELEVANT = 1           # DeviceParameter.state
AUTOMATION_PLAYING = 1   # DeviceParameter.automation_state

PLUGIN_CLASSES = ("PluginDevice", "AuPluginDevice")

logger = logging.getLogger("livevr")


# -- Live's own named sets --------------------------------------------------

def _live_banks():
    """{class name: [(set name, eight entries)]}, from the tables Live ships for Push and other controllers.

    They aren't documented and may move in any version, so without them the sets are numbered.
    """
    for module in ("ableton.v2.control_surface.default_bank_definitions",
                   "ableton.v3.control_surface.default_bank_definitions"):
        try:
            table = importlib.import_module(module).BANK_DEFINITIONS
            banks = {name: [(str(bank), _entries(content)) for bank, content in dict(sets).items()]
                     for name, sets in dict(table).items()}
            if banks:
                logger.info("Named sets of controls from %s: %d devices", module, len(banks))
                return banks
        except Exception as exc:
            logger.info("No named sets of controls in %s: %s", module, exc)
    try:
        old = importlib.import_module("_Generic.Devices")
        names = old.BANK_NAME_DICT
        banks = {}
        for name, sets in old.DEVICE_DICT.items():
            known = names.get(name, ())
            if len(known) == len(sets):
                banks[name] = [(str(bank), list(entries)) for bank, entries in zip(known, sets)]
        logger.info("Named sets of controls from _Generic.Devices: %d devices", len(banks))
        return banks
    except Exception as exc:
        logger.info("No named sets of controls in _Generic.Devices: %s", exc)
    return {}


def _entries(content):
    """A set is a dict with one tuple of names in it, maybe beside other things, or the tuple itself."""
    if hasattr(content, "values"):
        parts = sorted(content.items(), key=lambda part: "param" not in str(part[0]).lower())
        content = next(part for _, part in parts if isinstance(part, (tuple, list)))
    return list(content)


def _names_in(entry, depth=4):
    """An entry is a name, or an object that picks one of several names. Every text in it, in order."""
    if isinstance(entry, str):
        return [entry]
    if depth == 0 or entry is None or isinstance(entry, (int, float)):
        return []
    if isinstance(entry, (tuple, list)):
        inside = entry
    elif hasattr(entry, "values"):
        inside = list(entry.values())
    else:
        inside = list(getattr(entry, "__dict__", {}).values())
    return [name for part in inside for name in _names_in(part, depth - 1)]


# -- Reading a device --------------------------------------------------------

def _original_name(param):
    return str(getattr(param, "original_name", param.name))


def _same(a, b):
    """Live's objects are compared with ==, and one that is gone equals None."""
    return a is not None and b is not None and a == b


def _index(items, item):
    return next((i for i, other in enumerate(items) if _same(other, item)), -1)


def is_plugin(device):
    return str(getattr(device, "class_name", "")) in PLUGIN_CLASSES


def chains_of(rack):
    return list(getattr(rack, "chains", ())) + list(getattr(rack, "return_chains", ()))


def rack_around(chain):
    node = getattr(chain, "canonical_parent", None)
    while node is not None and not is_rack(node):
        node = getattr(node, "canonical_parent", None)
    return node


def kind_of(device):
    if is_rack(device):
        return RACK if chains_of(device) else EMPTY_RACK
    return PLUGIN if is_plugin(device) else DEVICE


def on_switch(device):
    """The device's own on/off parameter: Live always puts it first."""
    params = device.parameters
    return params[0] if len(params) and _original_name(params[0]) == "Device On" else None


def is_on(device):
    switch = on_switch(device)
    return int(switch is None or switch.value > 0.5)


def _numbered(label, indexes):
    parts = [indexes[i:i + PER_SET] for i in range(0, len(indexes), PER_SET)]
    if len(parts) == 1:
        return [(label, parts[0])]
    return [("%s %d" % (label, i + 1), part) for i, part in enumerate(parts)]


def _named_sets(names, indexes, bank):
    place = {}
    for i in indexes:
        place.setdefault(names[i], i)
    sets = []
    for name, entries in bank:
        found = []
        for entry in entries:
            i = next((place[n] for n in _names_in(entry) if n in place), None)
            if i is not None and i not in found:
                found.append(i)
        if found:
            sets.append((name[:NAME_LENGTH], found[:PER_SET]))
    return sets


def control_sets(device, banks):
    """[(name, indexes into device.parameters)], at most eight each. Every control is in at least one."""
    names = [_original_name(p) for p in device.parameters]
    left = [i for i, name in enumerate(names) if not (i == 0 and name == "Device On")]
    sets = []
    if is_rack(device):
        macros = [i for i in left if names[i].startswith("Macro ")]
        shown = macros[:len(rack_macros(device))]
        left = [i for i in left if i not in macros]
        if len(shown) <= PER_SET:
            sets = [("Macros", shown)] if shown else []
        else:
            sets = [("Macros 1-8", shown[:PER_SET]), ("Macros 9-16", shown[PER_SET:])]
    else:
        try:
            sets = _named_sets(names, left, banks.get(str(getattr(device, "class_name", "")), ()))
        except Exception:  # its form isn't documented; numbered sets always work
            logger.exception("Could not use Live's sets of controls for %s", device.name)
    if not sets:
        return [("%d" % len(left) if i + 1 == len(left) else "%d-%d" % (i + 1, min(i + PER_SET, len(left))), left[i:i + PER_SET])
                for i in range(0, len(left), PER_SET)]
    used = set(i for _, indexes in sets for i in indexes)
    left = [i for i in left if i not in used]
    return sets + (_numbered("More", left) if left else [])


def choice_count(param):
    """How many choices, or 0 for a range."""
    return int(round(param.max - param.min)) + 1 if getattr(param, "is_quantized", False) else 0


def choice_names(param, first=0, count=None):
    total = choice_count(param)
    items = list(getattr(param, "value_items", ()))
    last = total if count is None else min(total, first + count)
    return [str(items[i] if len(items) == total else param.str_for_value(param.min + i))[:NAME_LENGTH]
            for i in range(first, last)]


def control(param, mapped=True):
    """[kind, value, text, name, state, choices]. The value is 0..1 for a range, else the number of the choice."""
    state = 0
    if not getattr(param, "is_enabled", True):
        state |= HELD_BY_MACRO
    if not mapped or int(getattr(param, "state", 0)) == IRRELEVANT:
        state |= NO_EFFECT
    if int(getattr(param, "automation_state", 0)) == AUTOMATION_PLAYING:
        state |= AUTOMATED
    value, low, high = float(param.value), float(param.min), float(param.max)
    count, name = choice_count(param), str(param.name)[:NAME_LENGTH]
    if count > 1:
        choice = max(0, min(count - 1, int(round(value - low))))
        text = "".join(choice_names(param, choice, 1))
        return [SWITCH if count == 2 else LIST, float(choice), text, name, state, count]
    share = round((value - low) / (high - low), 4) if high > low else 0.0
    return [RANGE, share, str(param.str_for_value(value))[:NAME_LENGTH], name, state, 0]


def _color(track):
    color = getattr(track, "color", None)
    return NO_COLOR if color is None else int(color)


class DeviceMirror:
    """What the panel shows, and what its buttons do. Sends only what changed, and all of it every second."""

    def __init__(self, banks=None):
        self._banks = banks  # read when first needed
        self.shown = False
        self._list_id = self._device_id = 0
        self._devices, self._container = [], None
        self._device, self._shape, self._sets, self._set = None, None, [], 0
        self._chain, self._chain_for = None, None  # a chain without devices: Live can't have one selected in it
        self._ticks = 0
        self._sent = {}

    def reset(self):
        """Another headset, or the same one after a restart: nothing until it asks."""
        self.shown = False
        self._sent = {}

    def show(self, on):
        self.shown = bool(on)
        self._sent = {}

    # -- where the panel is ----------------------------------------------

    @staticmethod
    def _tracks(song):
        return list(song.visible_tracks) + list(getattr(song, "return_tracks", ())) + [song.master_track]

    def _find(self, song):
        """(track, chain or None, rack around it or None, devices, device)"""
        track = song.view.selected_track
        if track is None:
            return None, None, None, [], None
        selected = track.view.selected_device
        if self._chain is not None:
            on, was, rack = self._chain_for
            # Until something else is selected in Live.
            if track == on and _index(chains_of(rack), self._chain) >= 0 and (
                    selected is None or _same(selected, was) or _same(selected, rack)):
                devices = list(self._chain.devices)
                return track, self._chain, rack, devices, devices[0] if devices else None
            self._chain = None
        chain = getattr(selected, "canonical_parent", None) if selected is not None else None
        rack = rack_around(chain) if chain is not None and chain != track else None
        if rack is None:
            chain = None
        devices = list(track.devices if chain is None else chain.devices)
        if _index(devices, selected) < 0:
            selected = devices[0] if devices else None
        return track, chain, rack, devices, selected

    # -- what the headset gets -------------------------------------------

    def _changed(self, address, key, args):
        if self._sent.get((address, key)) == args:
            return []
        self._sent[(address, key)] = args
        return [(address, args)]

    def diff(self, song):
        if not self.shown:
            return []
        refresh = self._ticks % REFRESH_TICKS == 0
        self._ticks += 1
        if refresh:
            self._sent = {}
        track, chain, rack, devices, device = self._find(song)
        out = []

        container = chain if chain is not None else track
        if container != self._container or len(devices) != len(self._devices) or any(
                a != b for a, b in zip(devices, self._devices)):
            self._list_id += 1
            self._container, self._devices = container, devices
        if track is None:
            where, name, number, count = ON_TRACK, "", 0, 0
        elif chain is None:
            tracks = self._tracks(song)
            where, name, number, count = ON_TRACK, track.name, _index(tracks, track) + 1, len(tracks)
        else:
            chains = chains_of(rack)
            where = IN_DRUM if getattr(rack, "can_have_drum_pads", False) else IN_CHAIN
            name, number, count = chain.name, _index(chains, chain) + 1, len(chains)
        # The device goes along so that the panel knows from one packet whether it has all of it.
        shape = self._read_shape(device, refresh)
        if shape != self._shape or not (_same(device, self._device) or device is None and self._device is None):
            another = not _same(device, self._device)
            self._device, self._shape = device, shape
            self._device_id += 1
            self._sets = control_sets(device, self._named()) if device is not None else []
            self._set = 0 if another or self._set >= len(self._sets) else self._set
        out += self._changed("/livevr/device/place", 0, [
            self._list_id, where, str(name)[:NAME_LENGTH], number, count, _color(track) if track is not None else NO_COLOR,
            len(devices), _index(devices, device), str(rack.name)[:NAME_LENGTH] if rack is not None else ""])
        for i, d in enumerate(devices):
            out += self._changed("/livevr/device/chip", i, [self._list_id, i, str(d.name)[:NAME_LENGTH], kind_of(d), is_on(d)])
        if device is None:
            out += self._changed("/livevr/device/shown", 0, [self._device_id, "", 0, 0, 0, 0, 0, 0])
            return out
        out += self._changed("/livevr/device/shown", 0, [
            self._device_id, str(device.name)[:NAME_LENGTH], kind_of(device), int(on_switch(device) is not None), is_on(device),
            int(bool(getattr(device, "is_active", True))), self._set, len(self._sets)])
        for i in range(0, len(self._sets), SETS_PER_PACKET):
            names = [name for name, _ in self._sets[i:i + SETS_PER_PACKET]]
            out += self._changed("/livevr/device/sets", i, [self._device_id, i] + names)
        out += self._controls(device)
        return out

    def _controls(self, device):
        out = []
        params = device.parameters
        indexes = self._sets[self._set][1] if self._sets else []
        mapped = {}
        if is_rack(device):
            macros = [i for i, p in enumerate(params) if _original_name(p).startswith("Macro ")]
            mapped = dict(zip(macros, macros_mapped(device, len(macros))))
        for slot in range(PER_SET):
            args = [self._device_id, self._set, slot]
            if slot < len(indexes):
                i = indexes[slot]
                args += [i] + control(params[i], mapped.get(i, True))
            else:
                args += [-1, NO_CONTROL, 0.0, "", "", 0, 0]
            out += self._changed("/livevr/device/control", slot, args)
        return out

    def _read_shape(self, device, thorough):
        """Changes when the device gets other parameters, as when a plug-in is configured."""
        if device is None:
            return None
        count = len(device.parameters)
        macros = int(getattr(device, "visible_macro_count", 0)) if is_rack(device) else 0
        old = self._shape
        if not thorough and old is not None and _same(device, self._device) and old[:2] == (count, macros):
            return old
        return count, macros, tuple(_original_name(p) for p in device.parameters)

    def _named(self):
        if self._banks is None:
            self._banks = _live_banks()
        return self._banks

    # -- what the panel's buttons do --------------------------------------

    def step(self, song, step):
        """The arrows: the next (1) or previous (-1) track, or chain inside a rack, going round at the ends."""
        track, chain, rack, _, _ = self._find(song)
        items = self._tracks(song) if chain is None else chains_of(rack)
        here = _index(items, track if chain is None else chain)
        if not items:
            return
        to = items[(here + step) % len(items) if here >= 0 else (0 if step > 0 else -1)]
        if chain is None:
            self._chain = None
            song.view.selected_track = to
        else:
            self._enter(song, rack, to)

    def select(self, song, list_id, index):
        """A button in the row of devices. The selected rack opens; -1 goes back to the rack around the row."""
        if list_id != self._list_id:
            return
        _, _, rack, devices, device = self._find(song)
        if index == -1:
            if rack is not None:
                self._chain = None
                song.view.select_device(rack)
        elif 0 <= index < len(devices):
            to = devices[index]
            chains = chains_of(to) if is_rack(to) and _same(to, device) else []
            if chains:
                last = getattr(getattr(to, "view", None), "selected_chain", None)
                k = _index(chains, last)
                self._enter(song, to, chains[k] if k >= 0 else chains[0])
            else:
                self._chain = None
                song.view.select_device(to)

    def _enter(self, song, rack, chain):
        self._chain = None
        devices = list(chain.devices)
        if devices:
            song.view.select_device(devices[0])
            return
        try:
            rack.view.selected_chain = chain
        except Exception as exc:  # the panel shows it all the same
            logger.info("Could not select chain %s: %s", chain.name, exc)
        track = song.view.selected_track
        self._chain, self._chain_for = chain, (track, track.view.selected_device, rack)

    def open_set(self, device_id, index):
        if device_id == self._device_id and 0 <= index < len(self._sets):
            self._set = index

    def _param(self, device_id, index):
        """The id guards a drag that outlives its device: Live's selection may just have changed."""
        if device_id != self._device_id or self._device is None:
            return None
        params = self._device.parameters
        if self._shape is None or len(params) != self._shape[0] or not 0 <= index < len(params):
            return None
        param = params[index]
        return param if getattr(param, "is_enabled", True) else None  # off while a macro controls it

    def set_value(self, device_id, index, value):
        param = self._param(device_id, index)
        if param is None or not -1 < value < 100000:  # NaN fails too
            return
        count = choice_count(param)
        if count > 1:
            choice = int(round(value))
            if 0 <= choice < count:
                param.value = param.min + choice
        else:
            param.value = param.min + max(0.0, min(1.0, value)) * (param.max - param.min)

    def set_default(self, device_id, index):
        param = self._param(device_id, index)
        if param is not None and choice_count(param) <= 1:  # Live has no default for the others
            param.value = param.default_value

    def set_on(self, device_id, on):
        if self._param(device_id, 0) is None:
            return
        switch = on_switch(self._device)
        if switch is not None:
            switch.value = switch.max if on else switch.min

    def choices(self, device_id, index, first):
        """A page of a list's names, or None."""
        if device_id != self._device_id or self._device is None or first < 0:
            return None
        params = self._device.parameters
        if not 0 <= index < len(params):
            return None
        return [device_id, index, first] + choice_names(params[index], first, CHOICES_PER_PACKET)
