# Drum and note pads (Phase 1)

One panel with 40 mm pads (36 or 46 mm if you choose so in the [settings](palm-menu.md)), 12 mm between them. **Drum** plays a Drum Rack on 16 pads,
**Note** plays any other instrument on 32 (8 across and 4 up).

```
 Pads  Perform              Live  120.0 BPM
 [Drum] [Note]   [<] [>]  * Drums  808 Kit
 [Accent   ]        [ ] [ ] [ ] [ ]
 [Velocity ]        [ ] [ ] [ ] [ ]
 [Pads up  ]        [ ] [ ] [ ] [ ]
 [Pads down]        [ ] [ ] [ ] [ ]
           (==== move handle ====)
```

## What it does

| Part | Behavior |
| --- | --- |
| Drum | The 16 pads are the Drum Rack's, with its names and colors. **Pads up** and **Pads down** go to the next 16 drums. The panel is narrower than in Note mode; its left edge stays where it is. |
| Note | All 32 pads are notes. The root has the track's color. |
| `<` `>` | The previous or next track that fits: Drum Racks in Drum, other instruments in Note. |
| Red dot | The track is armed. Live plays only armed tracks, so the arrows, **Drum** and **Note** arm theirs, as Push does, and disarm the one the pads armed before. A track you armed yourself stays armed, unless Live's Exclusive Arm is on. Opening the app arms nothing; if the dot is gray, press any pad once to arm. |
| Key button | In Note mode: root, scale (all of Live's), **In key** or **Chromatic**, and **Follow Live**, which uses the scale set in Live. |
| Grid interval | In the key panel, with **In key**: 3 to 8. It is how many notes up the scale each row starts from the row below. At 4 the second row starts on the 5th note. At 8, the default, no note appears twice. At 3 each row starts a fourth up, as on Push. |
| Chromatic | Each row starts 5 semitones above the row below. |
| Velocity | Press it, then press a pad and drag **up or down**. Lifting plays the pad once. Each drum has its own velocity; all notes share one. Until you set one, the velocity from the [settings](palm-menu.md) counts, 100 at first. Press **Velocity** again to play. |
| Accent | Every pad plays at 127. |
| Octave | Moves the notes up or down in Note mode. Each track remembers its octave. |
| Following Live | A kit loaded onto a track without one shows within a second, unless the pads already play another Drum Rack. After opening another set, the pads follow within a few seconds. |
| Lights | A pad lights up when a clip on that track plays its note, and when another pad with the same note is held. |

The panel opens to the right of the clip launcher and has an icon in the dock. It remembers
its settings, its place, and whether it is hidden.

**Two notes at a time.** The app follows your two index fingertips, so one note per hand.

**Perform lock.** Nothing here is locked in Perform.

**Different from the spec.** 8 x 4 notes instead of 8 x 8, and velocity is a press and drag
instead of a pinch ring. Note names use `#` and `b`, because the default font has no music signs.

## Try it

These steps start from the merged version.

### 1. Get the files (Mac, zsh)

On GitHub, open the repo and choose **Code > Download ZIP**. Then in Terminal:

```zsh
cd ~/Downloads
rm -rf LiveVR-main && unzip -q LiveVR-main.zip
UNITY_PROJECT="/Volumes/1Tb/Unity Projects/livevrtest"
cp -R LiveVR-main/unity/Assets/LiveVR/ "$UNITY_PROJECT/Assets/LiveVR/"
cp -R LiveVR-main/remote_script/LiveVR/ ~/Music/Ableton/User\ Library/Remote\ Scripts/LiveVR/
```

The bridge app works as it did before the pads: any version you have running is fine.
`rm -rf` removes the old `LiveVR-main` folder, with its bridge and the latency logs in
`bridge/logs`. If your bridge runs from there, set it up again as in
[the setup guide](setup.md#2-mac-the-bridge).

### 2. Live

1. Quit and reopen Live, so it loads the new Remote Script.
2. **Settings > Link, Tempo & MIDI**, under **MIDI Ports**: for the **IAC Driver (Bus 1)** input,
   keep **Track** on and **MPE** off. An earlier version of these steps had you turn MPE on for
   16 pitches in Drum mode, which are gone.
3. Use a set with a Drum Rack track and one or two instrument tracks. Set **MIDI From** to
   **All Ins** or **IAC Driver (Bus 1)**.

### 3. Unity

1. Switch to Unity and wait for it to compile. The Console should have no red errors.
2. Open the `LiveVR Perform` scene. There is nothing to add: **LiveVR App** now has
   **Show Pads** ticked.
3. **File > Build Profiles > Build And Run**.

### 4. In the headset

The pads are to the right of the clip launcher.

1. Press **Drum**. The red dot comes on, and the names and colors match the Drum Rack.
2. Play a few drums. If the kit has more than 16, press **Pads up**.
3. Press **Note**: the panel widens to the right. Then press `>` to go through your instruments. Each time, Live arms that track.
4. Press the key button, choose a root and scale, and try the grid intervals. Press **Done**.
5. Press **Velocity**, drag on a pad, and press **Velocity** again.
6. Launch a clip on the pads' track: the pads light up in time with it.
7. Hide and show the panel from the dock while holding a note: the note must stop.

Most useful to hear back: do fast taps on neighboring pads ever play the wrong one, and is
turning to the right to play comfortable?
