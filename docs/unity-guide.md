# How the Unity project works

This guide is for someone who knows Unity through scenes, prefabs and the Inspector. LiveVR is
built another way: **the scene is almost empty, and scripts build everything when the app starts.**
Read this page for the overall picture. To look up one script, go to
[unity-scripts.md](unity-scripts.md), which has an entry for each of them.

- [The short version](#the-short-version)
- [The whole system](#the-whole-system)
- [What is in the scene](#what-is-in-the-scene)
- [What appears when you press Play](#what-appears-when-you-press-play)
- [How the scripts are organized](#how-the-scripts-are-organized)
- [What happens when you touch something](#what-happens-when-you-touch-something)
- [Prefab habits, and what replaces them here](#prefab-habits-and-what-replaces-them-here)
- [Where to change things](#where-to-change-things)
- [Adding a panel](#adding-a-panel)
- [What this approach costs and gains](#what-this-approach-costs-and-gains)

## The short version

1. You put **one component, `LiveVRApp`**, on an empty GameObject, next to Meta's camera rig and hands.
2. On Play it adds the networking and hand-reading components to itself, then creates one
   GameObject per panel: clip launcher, mixer, pads and so on.
3. Each panel script then creates its own glass, buttons, faders and labels as child objects.
4. Every frame, each panel reads what Live last reported and redraws itself. When you press
   something, the panel sends a message to the Mac.

There are no prefabs in the project. The only asset in the repo besides scripts is the click sound.
`LiveVRApp` also makes one material for the glass, in your project's `Assets/LiveVR/Materials`.

## The whole system

The headset talks to the Mac over Wi-Fi in two separate ways. Notes need to be fast, so they go
through a small Python program (the bridge) that plays them as MIDI. Everything else goes to a script
that runs inside Live, which can read and change the set but answers only about ten times a second.

```mermaid
flowchart TD
    subgraph quest["Quest 3: the Unity app"]
        hands["Meta hand tracking"] --> ui["Panels and their controls"]
        ui -- "pad pressed" --> bc["BridgeClient"]
        ui -- "clip, fader, tempo ..." --> lc["LiveClient"]
        lc -. "what Live shows now" .-> ui
    end
    subgraph mac["Mac"]
        bridge["Bridge<br/>(Python app)"] -- "MIDI, IAC bus" --> set
        script["LiveVR Remote Script<br/>(runs inside Live)"] <--> set["Your Live set"]
    end
    bc -- "notes<br/>UDP 9000" --> bridge
    lc -- "commands<br/>OSC 9010" --> script
    script -. "state<br/>OSC 9011" .-> lc
```

- **The headset is a remote control.** It stores no music. If a tile is lit, that is because Live
  said the clip is playing, not because you pressed it.
- **`LiveClient` is the mirror of Live.** It holds the latest tracks, clips, levels and so on. All
  panels read from that one object, so they always agree with each other.
- **Finding the Mac** uses one more port, UDP 9002. `BridgeClient` calls out on the network, the bridge
  answers, and `LiveClient` uses the address that `BridgeClient` found.

The Mac side is described in [connection.md](connection.md) and in the comment at the top of
[`surface.py`](../remote_script/LiveVR/surface.py), which lists every message.

## What is in the scene

The scene file is in your own Unity project, not in this repo. If you followed
[setup.md](setup.md), it holds this:

| Object | Where it comes from | What LiveVR uses it for |
| --- | --- | --- |
| Camera rig | Meta building block | Where your head is. The scripts find it through the **MainCamera** tag. |
| Passthrough | Meta building block | Shows your room. |
| Interaction rig (hands) | Meta Interaction SDK | Tracks your hands. LiveVR reads only the joint positions and the pinch. |
| **LiveVR App**, an empty GameObject | You | Holds the `LiveVRApp` component. Everything else grows from here. |

`LiveVRApp` is the one LiveVR component whose Inspector settings are saved in your scene, so it is
the one to click on when you want to change something without code.

`SpikeRig` is a second, smaller entry point: a test rig for measuring latency. Use it or
`LiveVRApp`, never both at once, because both open the same network ports.

## What appears when you press Play

Press Play and look at the Hierarchy. You see something like this (Perform workspace, already
paired with a Mac):

```
LiveVR App                  LiveVRApp, plus the components it adds to itself:
                            BridgeClient, LiveClient, IsdkHandFingertips,
                            AudioSource (button clicks), RoomDim, EditorPointer
Clip launcher               ClipLauncherPanel + PanelPlacement
├─ Glass, Edge x4           the dark slab and its light edge
├─ Move handle              the bar you pinch to move the panel
├─ Title, Status            text
├─ Clip 0,0 ... Clip 7,7    64 tiles, each PokeTarget + ClipTile
│  ├─ Visual                the block you see
│  └─ Face                  icon, name and outline, riding on top of the block
├─ Scene 0 ... Scene 7      buttons, each PokeTarget + PanelButton
└─ Stop 0 ..., Tracks +1 ...
Mixer                       MixerPanel
Device macros               MacrosPanel
Pads                        PadsPanel
Transport                   TransportPanel
Dock                        DockPanel
Palm menu                   PalmMenu (invisible until you turn your palm to your face)
```

Stop Play mode and it is all gone. That is normal: nothing was ever saved in the scene.

This is who creates what. An arrow means "creates":

```mermaid
flowchart TD
    you(["You, in the Editor"]) --> app["LiveVRApp<br/>on the LiveVR App object"]

    app --> services["Added to the same object<br/>BridgeClient, LiveClient,<br/>IsdkHandFingertips, RoomDim,<br/>EditorPointer, AudioSource"]
    app --> panels["One new object per panel<br/>ClipLauncherPanel, MixerPanel, PadsPanel,<br/>TransportPanel, DockPanel, ..."]
    app --> menu["Palm menu"]
    app --> popups["Only when needed<br/>ConnectionPanel, SettingsPanel,<br/>ConnectionBanner"]

    panels --> frame["Shared parts, from GlassPanel<br/>glass, edge, title,<br/>MoveHandle, PanelPlacement"]
    panels --> controls["Controls<br/>PanelButton, ClipTile, PlayPad,<br/>StepTile, TouchSlider, TouchDial"]
    controls --> drawn["What you see<br/>blocks, icons from ShapeMesh,<br/>text from Look.Label"]

    classDef start fill:#8FE3E8,stroke:#2a6f74,color:#101114
    class app start
```

### Starting up

```mermaid
flowchart LR
    play(["Play"]) --> awake["LiveVRApp.Awake<br/>loads settings,<br/>adds the services"]
    awake --> paired{"Paired with<br/>a Mac before?"}
    paired -- no --> connect["ConnectionPanel<br/>find the Mac, type the code"]
    connect --> build
    paired -- yes --> build["StartPanels<br/>builds the workspace's panels,<br/>the dock and the palm menu"]
    build --> place["PanelPlacement<br/>puts each panel where you left it,<br/>or in front of you"]
```

**Switching between Perform and Produce destroys the panels and builds new ones.** Panels work out
their size once, in `Start`, so making new ones is simpler than resizing. What
the panels show is kept in `LiveClient`, and most of what you chose is kept in PlayerPrefs, so both are
still there. A few momentary choices start over: Accent on the pads, the mode on the sequencer, and which
send the mixer is on.

| | Perform | Produce |
| --- | --- | --- |
| Both | Clip launcher, mixer, pads, transport, dock | The same, with smaller clip tiles |
| Only there | Macros panel | Step sequencer, device panel (in place of macros), Duplicate, Quantize and Delete on the clip launcher |

## How the scripts are organized

All scripts are in `unity/Assets/LiveVR/Scripts`. An arrow means "uses":

```mermaid
flowchart TD
    app["LiveVRApp<br/>starts and connects everything"]
    panels["Panels/<br/>what each panel contains<br/>and what its controls do"]
    interaction["Interaction/<br/>buttons, pads, faders,<br/>and the rules of each gesture"]
    ui["UI/<br/>colors, text, icons,<br/>placing and moving panels"]
    input["Input/<br/>where the fingertips are"]
    net["Net/<br/>messages to and from the Mac,<br/>and the mirror of Live"]
    music["Music/<br/>scales, pad notes, steps"]

    app --> panels
    app --> net
    app --> input
    panels --> interaction
    panels --> ui
    panels --> net
    panels --> music
    interaction --> input
    interaction --> ui
    net --> music

    classDef start fill:#8FE3E8,stroke:#2a6f74,color:#101114
    class app start
```

The diagram shows the main lines; a few scripts also reach across. If you wonder which folder to
open: *what is on this panel* is in Panels, *how does this button feel* is in Interaction, and
*what does it look like* is in UI.

**Many scripts aren't components.** About half are plain C# classes that you never see in the
Inspector. Several hold only the rules of a gesture, such as `TapDetector` (when does a finger
count as pressing) or `HoverOpen` (when does the mixer open). A component feeds them positions and
times and acts on the answer. They are separate so that the programs in `tools/` can test them
without Unity or a headset.

**A few scripts are global.** `Look`, `Workspace`, `AppSettings`, `Fingertips` and `ClickSound`
exist once and any script can use them by name. They do the job that a manager object or a shared
ScriptableObject does in other projects.

## What happens when you touch something

Every frame starts with `IsdkHandFingertips` asking the Meta SDK for both index fingertips and
writing them into `Fingertips`. Controls then check for themselves whether a fingertip is over them.
There are no Unity colliders, triggers or physics involved in this, and no Meta poke components.
(Colliders exist only so that the mouse works in the Editor.)

**Playing a pad.** The goal is speed, so the note leaves in the same frame the press is noticed.

```mermaid
sequenceDiagram
    participant F as Fingertips
    participant P as PokeTarget (one pad)
    participant D as PadsPanel
    participant B as BridgeClient
    participant M as Bridge on the Mac
    participant L as Live
    F->>P: fingertip position
    Note over P: TapDetector: moving down fast enough<br/>to hit within 65 ms? Fire already.
    P->>D: Pressed
    D->>B: SendNote (which note, how hard)
    B->>M: note, UDP
    M->>L: MIDI
    M-->>B: confirmation, used to measure latency
```

**Launching a clip.** Here the headset waits for Live, so the tile shows the truth.

```mermaid
sequenceDiagram
    participant P as PokeTarget (one tile)
    participant T as ClipTile
    participant C as LiveClient
    participant S as Remote Script in Live
    P->>T: Pressed (only on real contact, never early)
    T->>C: PressClip (column, row)
    C->>S: /livevr/clip/fire
    S-->>C: /livevr/clip, state: queued
    Note over T: reads the state every frame: blinks
    S-->>C: /livevr/clip, state: playing
    Note over T: lights up, the ring starts to fill
```

**Some controls don't wait.** Where waiting would feel slow, the app shows your change at once and Live
has the last word:

- A fader or dial shows your finger's value while you hold it. A moment after you let go it shows
  Live's again.
- Sequencer steps, the tempo, launch quantization, and the switches and lists on the device panel change
  right away. If Live doesn't confirm the change within a second or two, they go back to what Live has.

## Prefab habits, and what replaces them here

| In a prefab project | Here |
| --- | --- |
| A button prefab | `PanelButton.Create(...)`. Change that method and every button in the app changes, as with a prefab. |
| A panel prefab | A panel script, such as `MixerPanel`. Its `Start` method is the "prefab". On the larger panels, `Start` calls one method per part, such as `BuildHeader` or `BuildPads`. |
| A base prefab with variants | A base class: every panel builds on `GlassPanel`, and `TouchDial` is a `TouchSlider` that draws itself differently. |
| Overriding a value on an instance | Setting it just after creating the object, e.g. `target.size = ...` |
| Dragging a reference into a slot | An assignment in code, e.g. `panel.live = _live` in `LiveVRApp.OpenPanel` |
| OnClick in the Inspector | `button.Clicked += () => live.StopAllClips();` |
| Arranging children in the Scene view | Positions worked out in code, in meters. Some panels use millimeters from the top left corner, like the mockups. |
| A theme or a color asset | `Look.cs` |
| Icon sprites or meshes | `ShapeMesh.cs`, which draws each icon from lines and boxes |
| `Instantiate(prefab)` | `new GameObject("Name").AddComponent<Script>()` |

One Unity detail makes this work. When a script adds a component, `Awake` runs at once, but `Start`
runs only a little later, before that component's first `Update`. In between, the code fills in the public fields. So for most
components here, "set the fields, then `Start` builds the object" is the same as filling in the
Inspector before pressing Play.

## Where to change things

### In the Inspector, on LiveVRApp

| Setting | When a change takes effect |
| --- | --- |
| **Workspace** | At once, also during Play |
| **Press Depth Mm**, **Fader Slow Gain** | At once, also during Play. The best ones to tune by feel. |
| **Show ...** (which panels exist), **Compact Mixer**, **Mixer Pan** | At the next Play, or the next workspace switch. Show Palm Menu only at the next Play. |
| **Mac Address**, **Fast Motion Mode**, **Display Refresh Hz** | At the next Play |
| **Tile Material**, **Glass Material** | At the next Play |

### In the scripts

| I want to change... | Look in |
| --- | --- |
| Colors | `UI/Look.cs`, the list at the top, for those that many panels share. A color with one meaning is at the top of its own script, e.g. mute yellow in `MixerPanel`, the accent's amber in `PadsPanel`, a step's grays in `StepTile`. The cyan is in two places: `Look.cs` and `PokeTarget.cs`. |
| Clip tile and button sizes, text size | `Workspace.cs`, `For(...)`, one line for Perform and one for Produce |
| Sizes and positions on one panel | That panel's script in `Panels/`: the constants at the top, then `Start` and the methods whose names begin with `Build` |
| Words on a panel | That panel's script; search for the words |
| An icon | `UI/ShapeMesh.cs`, one method per icon |
| How far a button lifts and sinks, its flash and hover tint | `Interaction/PokeTarget.cs`, `UpdateVisual` |
| How early pads fire, and double hits | The default values in `TapSettings`, in `Interaction/TapDetector.cs`. `SpikeRig` has the same settings as sliders you can move during Play, so find good values there first. |
| How clip states look | `Interaction/ClipTile.cs`, `Update` |
| How faders feel | **Fader Slow Gain** first, then the constants in `Interaction/SliderDrag.cs` |
| Where panels first open, and how they tilt | `UI/PanelPlacement.cs`, the fields at the top. Which panel stands beside which: `LiveVRApp.BuildPanels`. |
| The order of the dock's icons | `LiveVRApp.BuildPanels`, the `_dock.Add` lines |
| How the palm menu opens | `Interaction/PalmOpen.cs`, the constants |
| The choices on the settings panel and their defaults | `AppSettings.cs`, and `Panels/SettingsPanel.cs` for the rows |
| The click sound | Replace `Resources/LiveVR Click.wav`, same name |
| The font | The default font in TextMesh Pro's project settings; no label sets its own |

### Five things that will surprise you

1. **Changes made to a panel during Play are lost, and some don't even hold for a frame.** You can
   click a tile in the Hierarchy and edit it, which is useful for trying things out. But colors,
   press depth and similar fields are set again by the panel every frame. When you like a value,
   put it in the script.
2. **For `LiveVRApp` it is the other way round.** Its values are saved in your scene, so
   changing a default in `LiveVRApp.cs` does nothing to a scene that already has the component.
   Change it in the Inspector.
3. **A new starting position may seem to have no effect,** because each panel returns to where you last left
   it. Press **Recenter** on the palm menu to use the new one.
4. **The color of a material is ignored.** `Look` sets the color on each object. Other material
   properties, such as smoothness, do count. The default Tile Material belongs to the URP package and can't
   be edited, so make your own URP Lit material and drag it onto **Tile Material**.
5. **What you see may be remembered.** Panel places, layouts, settings, hidden panels, the pairing, choices
   on a panel (such as scale, step size or the mixer's pin) and which first-time hints you no longer need
   are in PlayerPrefs. In the Editor, **Edit > Clear All PlayerPrefs** gives you a first launch
   again. It also removes the pairing and anything else the project keeps there. The Editor and the
   headset each have their own.

### Looking around without the headset

Press Play in the Editor, click tiles and drag faders with the mouse, and press **M** for the palm
menu. While it runs you can select objects in the Hierarchy and look at them in the Scene view. This is the
closest thing to opening a prefab. The Editor pairs with the Mac separately, so the
first time you see only the connection panel.

## Adding a panel

A panel is one new script and a few lines in `LiveVRApp`. This is a complete one, with a single
button that stops all clips:

```csharp
using LiveVR.Interaction;
using LiveVR.UI;
using UnityEngine;

namespace LiveVR.Panels
{
    public class PanicPanel : GlassPanel
    {
        PanelButton _stopAll;

        void Start()    // builds the panel once: this is the "prefab"
        {
            S = Workspace.For(workspace);
            Width = 0.26f;                       // meters
            Depth = 0.07f;
            BuildChrome("Panic", -Width / 2f + Pad, Depth / 2f - TopPad);   // glass, title, move handle

            _stopAll = PanelButton.Create(transform, "Stop all", new Vector3(0, 0, -0.010f), new Vector2(0.10f, 0.03f))
                .WithLabel(S.LabelCap);
            _stopAll.Text.text = "Stop all clips";
            _stopAll.Clicked += () => live.StopAllClips();

            Targets = new[] { _stopAll.Target }; // every button, so they share the press depth
            AddPlacement("Panic");               // movable, and remembered under this name
        }

        void Update()   // shows the current state every frame
        {
            if (_stopAll == null) return;
            float dim = UpdateChrome(live.Connected);
            _stopAll.Target.interactable = live.Connected;
            _stopAll.Target.baseColor = Look.ButtonBody * dim;
        }
    }
}
```

On a panel, x runs to the right and z runs away from you, both from the middle. Y points out of the
glass, toward your finger.

Then, in `LiveVRApp.cs`:

1. Add a field: `PanicPanel _panic;`
2. In `BuildPanels`, before the dock: `_panic = OpenPanel<PanicPanel>("Panic");` and say where it
   opens the first time, e.g. `_panic.rightOf = _pads;`
3. In `BuildPanels`, with the other icons: `_dock.Add(_panic, "Panic", "Panic", ShapeMesh.CloseIcon(DockPanel.IconSize));`
4. In `Panels()`: `if (_panic != null) yield return _panic;` This makes workspace switches and
   saved layouts include it.
5. In `UpdateWorkspace`, with the others: `_panic = null;`
6. In `Update`, with the others: `if (_panic != null) _panic.pressDepth = pressDepthMm / 1000f;`

## What this approach costs and gains

**What you give up**

- You can't see or arrange a panel until you press Play. Moving a button means changing a number,
  waiting for Unity to compile, and looking again.
- Visual work by hand, such as modeled shapes, textures or animation clips, has no natural
  place to go.
- `LiveVRApp` has to know every panel, so adding one touches several places, as above.

**What you get**

- Every change is readable text. On GitHub you can see exactly what moved and by how much, which
  is hard with scene and prefab files.
- Sizes can be calculated. The same scripts make the Perform and the Produce size,
  three pad sizes, and a grid of any number of tiles.
- There are no references to lose. A missing script or an empty slot in a prefab can't happen,
  apart from the two materials on `LiveVRApp`.
- The scripts can be checked without opening Unity, which is how much of this project was made.

**Mixing the two is possible.** A panel script can create a prefab for one part and go on building the
rest itself. The best place to start would be the look of a tile: `PokeTarget.Start` makes a plain cube
called *Visual*, and it could instead `Instantiate` a prefab assigned on `LiveVRApp`, next to the two
materials. Touch wouldn't change, because it doesn't use the cube. The app doesn't do this today; it is
worth considering if you want modeled or textured tiles.
