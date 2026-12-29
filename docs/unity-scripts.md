# Every Unity script, one by one

A lookup list for `unity/Assets/LiveVR/Scripts`, by folder. For how the scripts work together, with
diagrams, read [unity-guide.md](unity-guide.md) first.

The **Kind** column says where you will meet a script:

| Kind | Meaning |
| --- | --- |
| **You add it** | A component you put on a GameObject yourself |
| **Component** | A component that other scripts add while the app runs. You see it in the Hierarchy only during Play. |
| **Class** | A plain C# class, held by another script. Never in the Inspector. |
| **Rules** | A class with only the logic of a gesture or a piece of music. The programs in `tools/` test it without Unity. |
| **Global** | Exists once; any script can use it by name |

Folders: [top level](#top-level) · [Panels](#panels) · [Interaction](#interaction) · [UI](#ui) ·
[Input](#input) · [Net](#net) · [Music](#music)

## Top level

| Script | Kind | What it does | Open it to change |
| --- | --- | --- | --- |
| `LiveVRApp` | You add it | The app. Adds the networking and hand components, creates the panels for the current workspace, and rebuilds them when you switch. Also decides when the connection panel, the settings and the "Reconnecting" banner appear. | Which panels exist, which stands beside which, the dock's order |
| `SpikeRig` | You add it | The latency test rig: four drum pads, a small clip grid and a readout of the timing. Use it instead of `LiveVRApp`, not together with it. | How the test rig is laid out. Its tap settings can be tuned in the Inspector during Play. |
| `Workspace` | Global | Knows whether you are in Perform or Produce, and holds the sizes that differ between them. | Clip tile, button and text sizes |
| `AppSettings` | Global | The choices on the settings panel: pad size and velocity, glass opacity, dimmed room, pressing hand, click sound. Remembers them. | Defaults and allowed values |

## Panels

One script per panel, plus the parts they share. Every panel except the palm menu builds on `GlassPanel`.
In each, `Start` builds the panel and `Update` refreshes what it shows.

| Script | Kind | What it does | Open it to change |
| --- | --- | --- | --- |
| `GlassPanel` | Component (base) | What all panels have in common: the glass and its edge, the title row, the move handle, the arrow buttons, dimming while Live is away, and shrinking into the dock. | The frame of every panel at once, and the show and hide animation |
| `ClipLauncherPanel` | Component | Live's Session view: 8 by 8 clips, scenes, stop buttons and arrows. [More](clip-launcher.md) | The grid's layout |
| `EditColumn` | Class | The Duplicate, Quantize, Delete and Undo column on the clip launcher, in Produce only. [More](editing.md) | Its buttons, grid choices and messages |
| `MixerPanel` | Component | Eight tracks and the master: volume, pan, mute, solo, arm, stop, meters and sends. When you choose a send, the faders set that send and the master strip becomes its return track. Small until a hand stays over it, unless pinned. [More](mixer.md) | Strip layout, meter colors, opening animation |
| `MacrosPanel` | Component | The macros of the rack selected in Live, as eight dials. Perform only. [More](macros.md) | Dial size and spacing |
| `DevicePanel` | Component | Every control of the device selected in Live, eight at a time: dials, switches, and lists to choose from. Also moves between tracks, devices and racks. Produce only. [More](device.md) | Its layout, and what a switch or list looks like. Dials are in `TouchDial`. |
| `PadsPanel` | Component | Drum pads and note pads, with accent, velocity, octave and the key picker. Decides which note a pad sends and when it ends, and arms the track on the first press. [More](pads.md) | Pad layout and colors, the key picker |
| `SequencerPanel` | Component | 32 steps of one MIDI clip, one sound at a time; also the clip's length, doubling and quantize. You pick the clip on the clip launcher. Produce only. [More](sequencer.md) | Its layout, the four modes and their hints |
| `TransportPanel` | Component | Play, hold to stop, tempo and the beat; behind More: song position, recording, overdub, metronome, tap, undo, launch quantization. [More](transport.md) | Its layout and colors |
| `DockPanel` | Component | One icon per panel, to hide it or bring it back. Remembers what is hidden. [More](dock.md) | Icon tile size and look. The list of icons is in `LiveVRApp`. |
| `PalmMenu` | Component | The menu beside your palm: Perform, Produce, Recenter, Settings, Save and three layouts. If it doesn't open, says why. Not a `GlassPanel`, because it follows the hand. [More](palm-menu.md) | Its buttons and size |
| `PanelLayouts` | Class | Saves how the panels are arranged and brings an arrangement back. [More](layouts.md) | What a saved layout includes |
| `SettingsPanel` | Component | The settings, opened from the palm menu, and a way to the connection panel. [More](palm-menu.md) | Its rows and words |
| `ConnectionPanel` | Component | Finds the Mac, takes the pairing code or a typed address, and says what to check when something doesn't answer. One panel with several pages. [More](connection.md) | Its pages, words and advice |
| `PanelCover` | Class | When a panel opens on top of others, hides what lies under it and stops it from reacting to touch. | How close counts as "under" |

## Interaction

The controls you touch, and the rules behind them.

### Controls

| Script | Kind | What it does | Open it to change |
| --- | --- | --- | --- |
| `PokeTarget` | Component | The base of everything you press. Watches the fingertips, says when it is hovered, pressed and released, and draws the block that lifts, sinks and flashes. | How a press looks |
| `PanelButton` | Component | A button: a `PokeTarget` with an icon or a label, which clicks. Made with `PanelButton.Create`. | All buttons at once |
| `ClipTile` | Component | One clip slot. Draws its state in Live (empty, stopped, queued, playing, recording) and launches it. | How clip states look |
| `PlayPad` | Component | One drum or note pad: name, velocity bar and glow. `PadsPanel` tells it what to show. | How a pad looks |
| `StepTile` | Component | One sequencer step: how full it is shows the velocity, stripes show chance, a band shows a long note. | How a step looks |
| `TouchSlider` | Component | A fader, or a sideways slider for pan and settings, that you press and drag with one finger. Shows your value while you hold it, Live's otherwise. | How faders look |
| `TouchDial` | Component | A round `TouchSlider`, for macros and device controls. | How dials look |
| `VelocityDrag` | Component | An invisible `TouchSlider` lying over a pad or a step, to set velocity, chance or length by dragging. | Rarely needed |
| `NotePad` | Component | A simple pad with one fixed note. Only `SpikeRig` uses it; the app's pads are `PlayPad`. | Rarely needed |
| `SliderSender` | Class | Sends a fader's moves to Live, at most 30 times a second, and repeats the last one in case the network lost it. | How often values are sent |

### Rules

| Script | Kind | What it decides | Tested by |
| --- | --- | --- | --- |
| `TapDetector` | Rules | When a finger counts as pressing, when to fire early, and when the next tap may count. Contains `TapSettings`, the numbers for it. | `tap-sim` |
| `SliderDrag` | Rules | How a finger takes hold of a fader, how far the value moves, and how letting go avoids nudging it. | `slider-check` |
| `QuickTaps` | Rules | What counts as a double tap on a dial, which resets it. | `device-check` |
| `HoverOpen` | Rules | When the compact mixer opens and closes for a hand. | `hover-check` |
| `SendChoice` | Rules | Whether the mixer's faders set volume or a send, and which one. | `hover-check` |
| `PalmOpen` | Rules | When a turned palm opens the palm menu, when the menu stands still, where it goes beside the hand, and why it stays closed. | `palm-check` |
| `PanelCarry` | Rules | Where a panel goes while one or two hands hold it: its tilt by height, and its turn. | `carry-check` |
| `EyeLevel` | Rules | Where the connection panel stands: straight ahead, until you have looked at it. | `connection-check` |
| `ConnectionWatch` | Rules | When a dropped connection shows a banner, and when the whole panel. | `connection-check` |
| `EditActions` | Rules | Which editing action is lit, how long Delete must be held, and asking Live again if it doesn't answer. | `edit-check` |
| `TransportLogic` | Rules | Hold to stop, the tempo buttons, tap tempo, and the launch quantization steps. | `transport-check` |
| `LayoutBook` | Rules | What the layout and Save buttons do, and the small maps on them. | `layout-check` |
| `RecentStats` | Class | The last few values of a measurement and their median, for the latency readout. | none |

## UI

| Script | Kind | What it does | Open it to change |
| --- | --- | --- | --- |
| `Look` | Global | The visual style in one place: colors, materials, and the methods that make a flat shape or a line of text. | Shared colors, text. Colors with one meaning are in the script that uses them. |
| `ShapeMesh` | Global | Draws every icon, outline and ring as a mesh, so no art files are needed. | Icons |
| `PanelPlacement` | Component | Puts a panel in its place, lets hands move it, and remembers where it was. Also does Recenter and its undo. [More](move-panels.md) | First position, distance and tilt |
| `MoveHandle` | Component | The bar under each panel that you pinch. It opens wider while held, for a second hand that turns the panel. It only draws and says whether a pinch is on it; `PanelPlacement` does the moving. | How the bar looks, its hint words |
| `ConnectionBanner` | Component | The small "Reconnecting" sign over a panel. | Its size and look. The words are in `LiveVRApp`. |
| `RoomDim` | Component | Darkens the room behind the panels, if the settings say so. | How dark, how fast |
| `ClickSound` | Global | Plays the button click, and works out why it can't be heard. | The two volume levels |
| `LatencyHud` | Component | The text readout with connection state and timing. In `SpikeRig`, or with **Show Readout** on `LiveVRApp`. | What it lists |

## Input

| Script | Kind | What it does | Open it to change |
| --- | --- | --- | --- |
| `Fingertips` | Global | Where both index fingertips are this frame, and which control holds which finger, so that a finger on a fader doesn't also press a button. | Rarely needed |
| `IsdkHandFingertips` | Component | Reads the hands from Meta's Interaction SDK: fingertips, pinch and palm. **The only script that depends on the Meta SDK**, so it is the one to fix if an SDK update breaks something. | Which fingers count |
| `EditorPointer` | Component | Mouse and keyboard in place of hands, in the Editor: click, drag, M for the palm menu. | Editor shortcuts |
| `TransformFingertips` | You add it | A fallback that treats any objects as fingertips. The app doesn't use it. | Rarely needed |

## Net

| Script | Kind | What it does |
| --- | --- | --- |
| `LiveClient` | Component | The link to Live, and the mirror of what Live shows: tracks, clips, mixer, transport and more. Every panel reads from it and sends its commands through it. |
| `BridgeClient` | Component | The link to the bridge on the Mac: finds it, pairs with it, sends notes and measures how long they take. |
| `DeviceModel` | Rules | The part of the mirror for the device panel: the row of devices and the controls of the selected one. |
| `BridgeProtocol` | Global | The exact bytes of each message to and from the bridge. Must match `bridge/livevr_bridge/protocol.py`. |
| `Osc` | Global | Packs and unpacks OSC, the message format used with Live. Must match `remote_script/LiveVR/osc.py`. |
| `UdpEndpoint` | Class | One network socket. Receives in the background, so that no message waits for a frame to be timed. |
| `PairedMac` | Class | The Mac this headset is paired with, remembered between starts, including the secret key. Also defines a Mac found on the network. |
| `ClockSync` | Class | Estimates the difference between the headset's clock and the Mac's, to measure latency across both. |
| `LatencyStats` | Class | Collects timings and gives the median and the slowest 5 percent. |
| `MonoClock` | Global | A precise clock that never jumps. |

To make a panel show or do something new in Live, you usually need both sides: a message in `LiveClient`,
and its counterpart in the Remote Script on the Mac. Two folders in `tools/` test this code: `connection-check`
and `reconnect-check`. `device-check` tests `DeviceModel`.

## Music

| Script | Kind | What it does | Tested by |
| --- | --- | --- | --- |
| `PadLayout` | Rules | Which note each pad plays, note names, and the list of scales. | `pads-check` |
| `StepClip` | Rules | The clip open in the sequencer: its notes as Live sent them, with your newest changes on top until Live confirms them. | `steps-check` |
| `StepGrid` | Rules | The 32 steps as a window on that clip: which part, how fine, which sound. Also words such as "Bars 1-2 of 4". | `steps-check` |

## If you write a new script

- Unity 6.7 can keep static fields from one Play to the next. Give every static field that changes
  `[AutoStaticsCleanup]` and make its class `partial`, as `Workspace.cs` does.
- After a change, `dotnet build tools/csharp-check/check.csproj` finds typing and type errors without
  opening Unity. It doesn't show whether the script works in the headset.
