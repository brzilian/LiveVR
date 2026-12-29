# LiveVR

A Meta Quest 3 mixed reality controller for Ableton Live 12 on a Mac: hand-tracked
pads, clip tiles and dials floating in your room, over home Wi-Fi.

Phase 0 (the latency spike) and the Phase 1 tap spike are done. Phase 1 is now
building the MVP panels: the [clip launcher](docs/clip-launcher.md), the [mixer](docs/mixer.md),
the [device macros](docs/macros.md), a [device panel](docs/device.md) with every control of the selected device, the [drum and note pads](docs/pads.md), the [transport bar](docs/transport.md), a [step sequencer](docs/sequencer.md) and [editing actions](docs/editing.md) for clips and scenes so far, with a [dock](docs/dock.md) to hide and show them and a [palm menu](docs/palm-menu.md) for workspaces, settings and [saved layouts](docs/layouts.md), and a [connection screen](docs/connection.md) that finds and pairs with your Mac.

## How it fits together

```
 Quest 3 (Unity)                         Mac
 ┌──────────────────────┐   UDP 9000    ┌──────────────────┐  IAC Driver  ┌──────────────┐
 │ hand-tracked pads ───┼──────────────▶│ bridge (Python)  │─────────────▶│              │
 │                      │◀── acks ──────│ notes -> MIDI    │   MIDI bus   │  Ableton     │
 │ latency readout      │               └──────────────────┘              │  Live 12     │
 │                      │   OSC 9010                                      │              │
 │ clip tiles ──────────┼────────────────────────────────────────────────▶│ LiveVR       │
 │                      │◀───────────── clip states, tempo (OSC 9011) ────│ Remote Script│
 └──────────────────────┘                                                 └──────────────┘
```

- **Notes** skip Live's Remote Script, because scripts only run on Live's ~100 ms
  display tick. The headset sends tiny UDP packets to a bridge on the Mac, which
  plays them out of an IAC virtual MIDI bus into the armed track.
- **Control and state** go over OSC to a custom Remote Script inside Live. In this
  spike it reports tempo, play state, beat and a 4x4 window of clip states, and can
  launch clips.
- **Latency is measured on every note.** The headset and bridge keep a shared clock
  estimate, so the bridge can log the time from the moment the headset detected the
  press to the moment the MIDI left for Live.

## What is here

| Folder | What it is |
| --- | --- |
| [`bridge/`](bridge/) | Mac bridge app: UDP notes to IAC MIDI, discovery, pairing by code, clock pings, stuck-note protection, CSV latency log |
| [`remote_script/LiveVR/`](remote_script/LiveVR/) | Live 12 Remote Script: OSC in and out, the 8x8 session ring (clips, tracks, scenes, loop progress), launch and stop, ring banking, mixer with sends, return tracks and meters, the selected rack's macros, the selected device's controls and its neighbors, the pads' track with its drums and scale, the step sequencer's clip and changes to its notes, transport, tempo and recording, Perform edit lock |
| [`unity/Assets/LiveVR/`](unity/Assets/LiveVR/) | Unity scripts. `LiveVRApp` runs the app (clip launcher, mixer, device macros, device, pads and step sequencer panels, the transport bar, the dock, the palm menu with its settings and saved layouts, and the connection screen); `SpikeRig` is the Phase 0 test rig with four drum pads, a 4x4 clip window and a latency readout |
| [`tools/`](tools/) | `fake_headset.py` (test without the Quest), `osc_probe.py` (test the Remote Script), `analyze_latency.py` (gate verdict from a log), a compile check for the Unity scripts, `tap-sim` (tap detection simulator), `slider-check` (fader gesture checks), `hover-check` (when the compact mixer opens and closes, and which send its faders set), `pads-check` (which note each pad plays), `steps-check` (what each sequencer step shows and changes), `carry-check` (how a panel follows one or two hands), `transport-check` (hold to stop, tempo buttons, tap tempo), `palm-check` (when the palm menu opens and closes), `layout-check` (what saved layouts keep, and what their buttons do), `connection-check` (the headset's network code against the real bridge: finding, pairing, dropping) |
| [`docs/`](docs/) | [Setup and test steps](docs/setup.md), [latency measurement plan](docs/phase0-latency-plan.md), [Phase 1 tap spike and retest steps](docs/phase1-tap-spike.md), [clip launcher panel](docs/clip-launcher.md), [mixer panel](docs/mixer.md), [device macros panel](docs/macros.md), [device panel](docs/device.md), [drum and note pads](docs/pads.md), [step sequencer](docs/sequencer.md), [editing actions](docs/editing.md), [transport bar](docs/transport.md), [dock and compact mixer](docs/dock.md), [moving, tilting and turning panels](docs/move-panels.md), [palm menu and settings](docs/palm-menu.md), [saved layouts](docs/layouts.md), [connection](docs/connection.md) |

## Quick start

Full steps, including where each setting lives, are in
[docs/setup.md](docs/setup.md). The short version:

1. **Bridge:** `cd bridge && python3 -m venv .venv && . .venv/bin/activate && pip install -r requirements.txt && python -m livevr_bridge`
2. **Live:** copy `remote_script/LiveVR` to `~/Music/Ableton/User Library/Remote Scripts/`, pick *LiveVR* as a control surface, turn on *Track* input for *IAC Driver Bus 1*, and arm a Drum Rack track.
3. **Check without the headset:** `python3 tools/fake_headset.py` should play the drum 100 times and print the latency.
4. **Unity:** add the scripts to a Unity 6.7 project with the Meta XR SDK, put a `LiveVRApp` on an empty GameObject, build to the Quest, and [pair it with your Mac](docs/connection.md).
5. **Measure:** follow [the latency plan](docs/phase0-latency-plan.md) and fill in its results table.

## Tests

```
pip install pytest
python -m pytest bridge/tests remote_script/tests     # protocol, bridge loop, Remote Script with a fake Live
dotnet build tools/csharp-check/check.csproj         # Unity scripts compile check (no Unity needed)
dotnet run --project tools/slider-check              # fader gesture against made-up finger paths
dotnet run --project tools/hover-check               # compact mixer opening and closing, the same way
dotnet run --project tools/pads-check               # which note each pad plays, in every layout
dotnet run --project tools/steps-check              # what each sequencer step shows and changes
dotnet run --project tools/carry-check               # how a panel moves, tilts and turns with one or two hands
dotnet run --project tools/transport-check           # hold to stop, tempo buttons, tap tempo, launch quantization
dotnet run --project tools/palm-check                # when the palm menu opens, closes and stands still
dotnet run --project tools/layout-check              # what saved layouts keep, and what their buttons do
dotnet run --project tools/connection-check          # finding, pairing and dropping, against the real bridge (needs python3)
```

The spec lives in the project's product spec doc (draft v0.2). Phase 0 exit gate:
median tap-to-Live latency under 20 ms (NFR-1 also asks for p95 under 35 ms).
