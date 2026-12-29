# LiveVR

**0.9 beta.** A Meta Quest 3 mixed reality controller for Ableton Live 12 on a Mac. Clips, faders,
dials, drum pads and a step sequencer float in your room on smoked glass panels, and you play them
with your bare hands over home Wi-Fi.

![The Perform workspace: the clip launcher in front of you with the transport bar above it and the dock below, macros and mixer on the left, drum pads on the right](docs/images/perform.png)

*The Perform workspace. The pictures on this page are design mockups, not captures from the headset.
The panels are drawn closer together than they open around you.*

What changed in each version is in the [changelog](CHANGELOG.md).

## What you can do with it

There are two workspaces, each with its own arrangement of panels. **Perform** is for playing live
and locks everything that edits clips. **Produce** is for building tracks.

![The Produce workspace: the step sequencer in front of you with the open transport bar above it and the dock below, device panel and mixer on the left, the clip launcher with its editing buttons on the right](docs/images/produce.png)

*The Produce workspace, with the step sequencer in the middle and the editing buttons beside the clips.*

| Panel | What it does | Where |
| --- | --- | --- |
| [Clip launcher](docs/clip-launcher.md) | Launch, stop and record clips and scenes, 8 tracks by 8 scenes at a time | Both |
| [Editing actions](docs/editing.md) | Duplicate, quantize and delete clips and scenes | Produce |
| [Mixer](docs/mixer.md) | Volume, pan, mute, solo, arm, meters and sends. Small until your hand is over it | Both |
| [Macros](docs/macros.md) | The macros of the selected rack | Perform |
| [Device panel](docs/device.md) | Every control of the selected device | Produce |
| [Pads](docs/pads.md) | 16 drum pads, or 32 note pads in any of Live's scales | Both |
| [Step sequencer](docs/sequencer.md) | The notes of one MIDI clip: add, remove, velocity, length, chance | Produce |
| [Transport bar](docs/transport.md) | Play, stop, tempo, recording, metronome, tap tempo, undo | Both |
| [Dock](docs/dock.md) | Hides panels and brings them back | Both |
| [Palm menu and settings](docs/palm-menu.md) | Switch workspace, recenter, settings | Both |
| [Saved layouts](docs/layouts.md) | Three panel arrangements per workspace | Both |
| [Connection](docs/connection.md) | Finds your Mac, pairs once with a code, says what is wrong when it drops | Both |

Every panel can be [moved, tilted and turned](docs/move-panels.md), and stays where you put it.

<p>
  <img src="docs/images/mixer-sends.png" width="49%" alt="A hand on the open mixer: the faders set how much of each track goes to the reverb">
  <img src="docs/images/palm-menu.png" width="49%" alt="An open palm with the palm menu beside it: Perform, Produce, Recenter, Settings and the saved layouts">
</p>

*Left: the mixer opens when your hand is over it, and its faders can set sends too. Right: turn your
palm to your face to switch workspace or open a saved layout.*

## Install

You need a Mac with Ableton Live 12, a Quest 3 in developer mode, both on the same Wi-Fi, and
Unity 6.7 or newer.

- **First time:** follow the [setup guide](docs/setup.md).
- **You have it already:** follow [Update to a new version](docs/update.md).

There is no ready-made app to install on the Quest yet: you build it from Unity.

## How it fits together

```
 Quest 3 (Unity)                         Mac
 ┌──────────────────────┐   UDP 9000    ┌──────────────────┐  IAC Driver  ┌──────────────┐
 │ pads ────────────────┼──────────────▶│ bridge (Python)  │─────────────▶│              │
 │                      │◀── acks ──────│ notes -> MIDI    │   MIDI bus   │  Ableton     │
 │ finding, pairing ◀───┼── UDP 9002 ──▶│ pairing          │              │  Live 12     │
 │                      │               └──────────────────┘              │              │
 │ all other panels ────┼──────────────── OSC 9010 ──────────────────────▶│ LiveVR       │
 │                      │◀─────────────── OSC 9011 ───────────────────────│ Remote Script│
 └──────────────────────┘                                                 └──────────────┘
```

- **Notes** skip Live's Remote Script, because scripts only run on Live's ~100 ms display tick. The
  headset sends small UDP packets to a bridge on the Mac, which plays them on an IAC virtual MIDI bus
  into the armed track.
- **Everything else** goes over OSC to a custom Remote Script inside Live, and Live's state comes back
  the same way. Every message is listed at the top of
  [`surface.py`](remote_script/LiveVR/surface.py).
- **Only paired headsets are answered**, by the bridge and by the script.

How the Unity side works, with diagrams, is in the [Unity guide](docs/unity-guide.md); the
[script reference](docs/unity-scripts.md) has an entry for each script.

## What is where

| Folder | What it is |
| --- | --- |
| [`unity/Assets/LiveVR/`](unity/Assets/LiveVR/) | The app's scripts, to copy into a Unity project. The **LiveVRApp** component builds the whole app when it starts, so there are no prefabs to place |
| [`remote_script/LiveVR/`](remote_script/LiveVR/) | The Remote Script for Live 12 |
| [`bridge/`](bridge/) | The Mac bridge: notes to MIDI, finding and pairing |
| [`docs/`](docs/) | Setup, updating, and a page for each panel with what every part does and how to check it |
| [`docs/archive/`](docs/archive/) | The latency tests from before the app, with their results |
| [`tools/`](tools/) | Checks that run without a headset, and [latency tools](docs/latency-rig.md) |

Unity makes a `.meta` file next to each script in *your* project, and your scenes depend on those.
They aren't in this repo, so when you update, copy the new files over the old ones and don't delete
the `LiveVR` folder first.

## Known limits

- Your finger reaches a pad about 105 to 110 ms before you hear it. Nearly all of that is the Quest's
  hand tracking; the path from the headset to Live takes about 5 ms. See the
  [test results](docs/archive/).
- One note per hand at a time, played with the index fingers, at a set velocity.
- Wi-Fi only, one headset at a time, and a Mac with Live 12.

## Tests

```zsh
pip install pytest
python -m pytest bridge/tests remote_script/tests    # bridge, and the Remote Script with a fake Live
dotnet build tools/csharp-check/check.csproj         # do the Unity scripts compile (no Unity needed)
```

More checks run the app's own logic against made-up hands and messages; they are listed in
[tools](tools/README.md). GitHub runs all of them on every push.
