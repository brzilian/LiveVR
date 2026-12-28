"""Device macros: which rack is shown, what the mirror reports, and what the commands do."""

import sys
from pathlib import Path
from types import SimpleNamespace

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from LiveVR.state import SetMirror, shown_rack  # noqa: E402
from test_mixer import Param  # noqa: E402
from test_surface_with_fake_live import install_fake_live  # noqa: E402


class NS(SimpleNamespace):
    """Live's objects compare by identity, not by what is in them."""

    __eq__ = object.__eq__
    __hash__ = object.__hash__


def macro(number, name=None, value=0.0, enabled=True):
    p = Param(value, 0.0, 127.0, enabled)
    p.original_name = "Macro %d" % number
    p.name = name or p.original_name
    return p


def device(name):
    return NS(name=name, can_have_chains=False, parameters=[], canonical_parent=None)


def rack(name, visible=8, inside=()):
    on, selector = Param(1.0, 0.0, 1.0), Param(0.0, 0.0, 127.0)
    on.name = on.original_name = "Device On"
    selector.name = selector.original_name = "Chain Selector"
    r = NS(name=name, can_have_chains=True, is_active=True, visible_macro_count=visible, canonical_parent=None,
           macros_mapped=(True,) * 2 + (False,) * 14, parameters=[on] + [macro(i + 1) for i in range(16)] + [selector])
    chain = NS(devices=list(inside), canonical_parent=r)
    for d in inside:
        d.canonical_parent = chain
    return r


def track(name, *devices):
    t = NS(name=name, color=0xFF0000, devices=list(devices), clip_slots=[], view=NS(selected_device=devices[0] if devices else None))
    for d in devices:
        d.canonical_parent = t
    return t


@pytest.fixture
def song():
    tracks = [track("Drums", rack("Kit", inside=[device("Simpler")]), device("EQ")),
              track("Plain", device("Reverb")),
              track("Bass", device("Tuner"), rack("Bass Rack", visible=16))]
    view = NS(selected_track=tracks[0])
    view.select_device = lambda d: setattr(d.canonical_parent.view, "selected_device", d)
    return NS(visible_tracks=tracks, tracks=tracks, return_tracks=[track("A", rack("Echo Rack"))],
              master_track=track("Master"), scenes=[], tempo=120.0, is_playing=False,
              current_song_time=0.0, view=view)


@pytest.fixture
def surface(song):
    install_fake_live()
    from LiveVR.surface import LiveVRSurface
    s = LiveVRSurface(None)
    s._song = song
    s.sent = []
    s._headset = ("127.0.0.1", 9)
    s._allowed[s._headset] = "test"
    s._send = lambda address, args: s.sent.append((address, args))
    list(s._mirror.macros(song))
    yield s
    s.disconnect()


def do(surface, address, *args):
    surface._handle("/livevr/" + address, list(args), ("127.0.0.1", 9))


def test_shown_rack_is_the_selected_one_or_the_one_around_or_first_on_the_track(song):
    drums, plain, bass = song.tracks
    kit = drums.devices[0]
    assert shown_rack(song) is kit
    simpler = device("Simpler")
    simpler.canonical_parent = NS(canonical_parent=kit)
    drums.view.selected_device = simpler
    assert shown_rack(song) is kit
    song.view.selected_track = bass  # its selected device is the Tuner
    assert shown_rack(song).name == "Bass Rack"
    song.view.selected_track = plain
    assert shown_rack(song) is None


def test_mirror_sends_the_rack_then_only_changes(song):
    m = SetMirror()
    kit = song.tracks[0].devices[0]
    kit.parameters[1].name = "Cutoff"
    kit.parameters[1].value = 63.5
    sent = list(m.macros(song))
    assert sent[0] == ("/livevr/rack", [1, 8, "Drums", "Kit", 0xFF0000, 1])
    assert sent[1] == ("/livevr/macro", [1, 0, 0.5, "63.50!", "Cutoff", 1, 1])
    assert [a[-1] for _, a in sent[1:]] == [1, 1, 0, 0, 0, 0, 0, 0]  # mapped
    assert len(sent) == 9  # not Device On, the hidden macros or the chain selector
    assert list(m.macros(song)) == []
    kit.parameters[2].value = 127.0
    assert [a[:3] for _, a in m.macros(song)] == [[1, 1, 1.0]]
    assert len(list(m.macros(song, refresh=True))) == 9


def test_mirror_gives_another_rack_another_id_and_reports_none(song):
    m = SetMirror()
    list(m.macros(song))
    song.view.selected_track = song.tracks[2]
    sent = list(m.macros(song))
    assert sent[0][1][:4] == [2, 16, "Bass", "Bass Rack"] and len(sent) == 17
    song.view.selected_track = song.tracks[1]
    assert list(m.macros(song)) == [("/livevr/rack", [3, 0, "", "", -1, 0])]
    assert list(m.macros(song)) == []


def test_setting_a_macro(surface, song):
    macros = song.tracks[0].devices[0].parameters[1:9]
    do(surface, "macro/set", 1, 0, 0.5)
    do(surface, "macro/set", 1, 7, 1.2)
    assert (macros[0].value, macros[7].value) == (63.5, 127.0)


def test_bad_or_late_values_change_nothing(surface, song):
    kit, other = song.tracks[0].devices[0], song.tracks[2].devices[1]
    do(surface, "macro/set", 1, 0, float("nan"))
    do(surface, "macro/set", 1, 8, 0.5)   # not shown on this rack
    do(surface, "macro/set", 1, -1, 0.5)
    kit.parameters[2].is_enabled = False  # controlled by another rack
    do(surface, "macro/set", 1, 1, 0.5)
    song.view.selected_track = song.tracks[2]
    surface._push_changes()
    do(surface, "macro/set", 1, 0, 0.5)   # a drag that began on the first rack
    assert all(p.value == 0.0 for p in kit.parameters[1:17] + other.parameters[1:17])


def test_arrows_step_through_the_racks_and_go_round(surface, song):
    def names(step, n):
        out = []
        for _ in range(n):
            do(surface, "rack/move", step)
            out.append(shown_rack(song).name)
        return out

    assert names(1, 3) == ["Bass Rack", "Echo Rack", "Kit"]
    assert names(-1, 3) == ["Echo Rack", "Bass Rack", "Kit"]
    song.view.selected_track = song.tracks[1]  # between the two, with no rack of its own
    assert names(1, 1) == ["Bass Rack"]
    song.view.selected_track = song.tracks[1]
    assert names(-1, 1) == ["Kit"]


def test_a_macro_error_does_not_stop_the_mixer_or_the_grid(surface, song):
    del song.tracks[0].devices[0].parameters
    surface._push_changes()
    surface._push_changes()
    assert any(address == "/livevr/tempo" for address, _ in surface.sent)
