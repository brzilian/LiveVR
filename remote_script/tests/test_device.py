"""The device panel: where it is, which controls it gets, and what its buttons and dials do in Live."""

import sys
import types

import pytest

from test_macros import NS, do, rack, surface, track  # noqa: F401
from test_mixer import Param
from LiveVR import osc
from LiveVR.device import AUTOMATED, HELD_BY_MACRO, LIST, NO_EFFECT, RANGE, SWITCH, DeviceMirror, _live_banks, control_sets


def param(name, value=0.0, low=0.0, high=1.0, items=None, enabled=True, default=0.25, **more):
    if items:
        low, high = 0.0, len(items) - 1.0
    p = Param(value, low, high, enabled)
    p.name = p.original_name = name
    p.is_quantized = bool(items)
    if items:
        p.value_items = items
    else:
        p.default_value = default
    for key, v in more.items():
        setattr(p, key, v)
    return p


def device(name, *params, class_name="", on=1.0):
    switch = param("Device On", on, items=["Off", "On"])
    return NS(name=name, class_name=class_name, can_have_chains=False, is_active=on > 0,
              parameters=[switch] + list(params), canonical_parent=None)


def chain(name, around, *devices):
    c = NS(name=name, devices=list(devices), canonical_parent=around)
    for d in devices:
        d.canonical_parent = c
    return c


BANKS = {"AutoFilter": [("Filter", ["Frequency", "", NS(_name="Resonance", other=("Drive",)), "Gone"]), ("Empty", ["Nope"])]}


@pytest.fixture
def song():
    auto = device("Auto Filter", param("Frequency", 0.5), param("Resonance"), param("Type", 2.0, items=["Low", "High", "Band"]),
                  param("Slope", 1.0, items=["12 dB", "24 dB"]), param("Drive"), class_name="AutoFilter")
    wobble = rack("Wobble")
    wobble.chains = [chain("Sub", wobble, device("Operator")), chain("Air", wobble), chain("Growl", wobble, device("Wavetable"), device("Saturator"))]
    wobble.view = NS(selected_chain=wobble.chains[0])
    tracks = [track("Bass", wobble, auto), track("Vox"), track("Keys", device("Synth", class_name="PluginDevice"))]
    view = NS(selected_track=tracks[0])

    def select(d):
        node = d
        while node not in tracks:
            node = node.canonical_parent
        node.view.selected_device = d

    view.select_device = select
    return NS(visible_tracks=tracks, tracks=tracks, return_tracks=[], master_track=track("Master"), scenes=[],
              tempo=120.0, is_playing=False, current_song_time=0.0, view=view)


@pytest.fixture
def mirror(song):
    m = DeviceMirror(BANKS)
    m.show(True)
    return m


def look(m, song):
    """The latest of everything, by address and place."""
    m._sent = {}
    out = {}
    for address, args in m.diff(song):
        what = address.rsplit("/", 1)[1]
        key = {"chip": 1, "sets": 1, "control": 2}.get(what)
        if key is None:
            out[what] = args
        else:
            out.setdefault(what, {})[args[key]] = args
        assert len(osc.encode(address, *args)) < 1400
    return out


def test_nothing_is_sent_until_the_panel_is_up(song):
    m = DeviceMirror(BANKS)
    assert m.diff(song) == []
    m.show(True)
    assert m.diff(song) != []
    assert m.diff(song) == []           # no change
    m.reset()
    assert m.diff(song) == []


def test_place_devices_and_macros_of_a_rack(mirror, song):
    got = look(mirror, song)
    assert got["place"] == [1, 0, "Bass", 1, 4, 0xFF0000, 2, 0, ""]
    assert [c[2:] for c in got["chip"].values()] == [["Wobble", 1, 1], ["Auto Filter", 0, 1]]
    assert got["shown"] == [1, "Wobble", 1, 1, 1, 1, 0, 2]
    assert got["sets"][0] == [1, 0, "Macros", "More"]
    assert [got["control"][i][7] for i in range(8)] == ["Macro %d" % (i + 1) for i in range(8)]
    assert [got["control"][i][8] for i in range(3)] == [0, 0, NO_EFFECT]  # the third moves nothing
    mirror.open_set(1, 1)
    got = look(mirror, song)
    assert got["control"][0][7] == "Chain Selector" and got["control"][1][3:5] == [-1, 0]


def test_a_rack_with_more_than_eight_macros_has_two_sets():
    assert [(n, len(i)) for n, i in control_sets(rack("Big", visible=12), {})] == [("Macros 1-8", 8), ("Macros 9-16", 4), ("More", 1)]


def test_named_sets_then_everything_else(song):
    auto = song.tracks[0].devices[1]
    assert control_sets(auto, BANKS) == [("Filter", [1, 2]), ("More", [3, 4, 5])]
    assert control_sets(auto, {}) == [("1-5", [1, 2, 3, 4, 5])]
    big = device("Big", *[param("P%d" % i) for i in range(300)], class_name="X")
    sets = control_sets(big, {"X": [("Main", ["P0"])]})
    assert sets[1][0] == "More 1" and sets[-1][0] == "More 38"
    assert sorted(i for _, s in sets for i in s) == list(range(1, 301))
    assert control_sets(big, {})[-1][0] == "297-300"
    assert control_sets(big, {"X": [("Broken", 5)]})[0][0] == "1-8"


def test_control_kinds_and_states(mirror, song):
    auto = song.tracks[0].devices[1]
    song.view.select_device(auto)
    auto.parameters[1].automation_state = 1
    auto.parameters[4].state = 1
    auto.parameters[5].is_enabled = False
    first = look(mirror, song)
    assert first["control"][0][3:] == [1, RANGE, 0.5, "0.50!", "Frequency", AUTOMATED, 0]
    mirror.open_set(first["shown"][0], 1)
    c = look(mirror, song)["control"]
    assert c[0][3:] == [3, LIST, 2.0, "Band", "Type", 0, 3]
    assert c[1][3:] == [4, SWITCH, 1.0, "24 dB", "Slope", NO_EFFECT, 2]
    assert c[2][8] == HELD_BY_MACRO


def test_turning_switching_and_choosing(mirror, song):
    auto = song.tracks[0].devices[1]
    song.view.select_device(auto)
    i = look(mirror, song)["shown"][0]
    mirror.set_value(i, 1, 0.7)
    mirror.set_value(i, 3, 1.0)
    mirror.set_value(i, 4, 0.0)
    assert [auto.parameters[k].value for k in (1, 3, 4)] == [0.7, 1.0, 0.0]
    mirror.set_default(i, 1)
    mirror.set_default(i, 3)                   # a list has none
    assert [auto.parameters[k].value for k in (1, 3)] == [0.25, 1.0]
    mirror.set_on(i, 0)
    assert auto.parameters[0].value == 0.0
    assert mirror.choices(i, 3, 0) == [i, 3, 0, "Low", "High", "Band"]
    assert mirror.choices(i, 3, 14) == [i, 3, 14]


def test_bad_and_late_values_change_nothing(mirror, song):
    auto = song.tracks[0].devices[1]
    song.view.select_device(auto)
    i = look(mirror, song)["shown"][0]
    auto.parameters[5].is_enabled = False
    for args in ((i, 1, float("nan")), (i, 3, 7.0), (i, 5, 0.5), (i, 99, 0.5), (i, -1, 0.5), (i - 1, 1, 0.9)):
        mirror.set_value(*args)
    song.view.select_device(song.tracks[0].devices[0])
    look(mirror, song)
    mirror.set_value(i, 1, 0.9)                # a drag that began on the other device
    mirror.set_on(i, 0)
    assert mirror.choices(i, 3, 0) is None
    assert [p.value for p in auto.parameters] == [1.0, 0.5, 0.0, 2.0, 1.0, 0.0]


def test_list_with_a_name_missing_falls_back_to_lives_text(mirror, song):
    auto = song.tracks[0].devices[1]
    auto.parameters[3].value_items = ["Low"]
    song.view.select_device(auto)
    i = look(mirror, song)["shown"][0]
    assert mirror.choices(i, 3, 0)[3:] == ["0.00!", "1.00!", "2.00!"]


def test_going_into_a_rack_through_its_chains_and_back(mirror, song):
    wobble = song.tracks[0].devices[0]
    lid = look(mirror, song)["place"][0]
    mirror.select(song, lid, 0)                # it is the selected one
    got = look(mirror, song)
    assert got["place"][1:] == [1, "Sub", 1, 3, 0xFF0000, 1, 0, "Wobble"]
    assert got["shown"][1] == "Operator"
    mirror.select(song, lid, 1)                # pressed before the row changed
    assert look(mirror, song)["place"] == got["place"]
    mirror.step(song, 1)                       # a chain without devices
    got = look(mirror, song)
    assert got["place"][1:] == [1, "Air", 2, 3, 0xFF0000, 0, -1, "Wobble"]
    assert got["shown"][1:] == [""] + [0] * 6 and wobble.view.selected_chain.name == "Air"
    mirror.step(song, 1)
    assert look(mirror, song)["shown"][1] == "Wavetable"
    mirror.step(song, 1)
    assert look(mirror, song)["place"][2] == "Sub"
    mirror.step(song, -1)
    mirror.step(song, -1)
    got = look(mirror, song)
    assert got["place"][2] == "Air"
    mirror.select(song, got["place"][0], -1)
    got = look(mirror, song)
    assert got["place"][1:4] == [0, "Bass", 1] and got["shown"][1] == "Wobble"


def test_selecting_in_live_leaves_an_empty_chain(mirror, song):
    mirror.select(song, look(mirror, song)["place"][0], 0)
    mirror.step(song, 1)
    assert look(mirror, song)["place"][2] == "Air"
    song.view.select_device(song.tracks[0].devices[1])
    assert look(mirror, song)["shown"][1] == "Auto Filter"


def test_arrows_go_round_the_tracks(mirror, song):
    names = []
    for step in (1, 1, 1, 1, -1):
        mirror.step(song, step)
        names.append(look(mirror, song)["place"][2])
    assert names == ["Vox", "Keys", "Master", "Bass", "Master"]
    mirror.step(song, -1)
    got = look(mirror, song)
    assert got["chip"][0][3] == 2 and got["shown"][7] == 0  # a plug-in with nothing configured


def test_configuring_a_plugin_brings_its_controls(mirror, song):
    song.view.selected_track = song.tracks[2]
    old = look(mirror, song)["shown"]
    song.tracks[2].devices[0].parameters.append(param("Cutoff"))
    got = {a: args for a, args in mirror.diff(song)}
    assert got["/livevr/device/shown"][0] == old[0] + 1 and got["/livevr/device/sets"][2:] == ["1"]


def test_a_drum_rack_steps_through_its_drums(mirror, song):
    kit = song.tracks[0].devices[0]
    kit.can_have_drum_pads = True
    mirror.select(song, look(mirror, song)["place"][0], 0)
    assert look(mirror, song)["place"][1] == 2


def test_through_the_surface(surface, song):
    do(surface, "device/show", 1)
    surface._device._banks = BANKS
    surface._push_changes()
    assert any(a == "/livevr/device/shown" for a, _ in surface.sent)
    do(surface, "device/value", 1, 1, 0.5)
    assert song.tracks[0].devices[0].parameters[1].value == 63.5
    do(surface, "device/select", surface._device._list_id, 1)
    surface._push_changes()
    i = surface._device._device_id
    do(surface, "device/choices", i, 3, 0)
    assert surface.sent[-1] == ("/livevr/device/choices", [i, 3, 0, "Low", "High", "Band"])
    song.tracks[0].devices[1].parameters[1].is_enabled = False
    do(surface, "device/value", i, 1, 0.5)
    do(surface, "device/value", i)             # too short
    do(surface, "device/step", 1)
    assert song.view.selected_track.name == "Vox"


def test_reading_lives_sets_from_either_table(monkeypatch):
    for name in list(sys.modules):
        if name.startswith(("ableton.v2.control_surface.default", "ableton.v3", "_Generic")):
            monkeypatch.delitem(sys.modules, name)
    assert _live_banks() == {}
    old = types.ModuleType("_Generic.Devices")
    old.DEVICE_DICT = {"Eq8": (("1 On", "1 Gain"),), "Odd": ((), ())}
    old.BANK_NAME_DICT = {"Eq8": ("Band 1",), "Odd": ("One",)}
    monkeypatch.setitem(sys.modules, "_Generic", types.ModuleType("_Generic"))
    monkeypatch.setitem(sys.modules, "_Generic.Devices", old)
    assert _live_banks() == {"Eq8": [("Band 1", ["1 On", "1 Gain"])]}
    new = types.ModuleType("default")
    new.BANK_DEFINITIONS = {"Eq8": {"Main": {"Options": ("x",), "Parameters": ("1 On", "2 On")}}}
    for name in ("ableton", "ableton.v2", "ableton.v2.control_surface"):
        if name not in sys.modules:
            monkeypatch.setitem(sys.modules, name, types.ModuleType(name))
    monkeypatch.setitem(sys.modules, "ableton.v2.control_surface.default_bank_definitions", new)
    assert _live_banks() == {"Eq8": [("Main", ["1 On", "2 On"])]}
