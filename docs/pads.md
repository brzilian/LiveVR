# Drum and note pads (Phase 1)

One panel with 32 pads, 8 across and 4 up, 40 mm each with 12 mm between them. **Drum**
plays a Drum Rack, **Note** plays any other instrument.

```
 Pads  Perform                                                  Live  120.0 BPM
 [Drum] [Note]   [<] [>]  * Drums  808 Kit     Pads [v] [^]      [ C Minor    ]
 [Accent  ]         16 drum pads         |     Snare at 16 pitches
 [Velocity]      [ ] [ ] [ ] [ ]         |     [ ] [ ] [ ] [ ]
 [Octave ^]      ...                     |     ...
 [Octave v]      [ ] [ ] [ ] [ ]         |     [ ] [ ] [ ] [ ]
                          (==== move handle ====)
```

## What it does

| Part | Behavior |
| --- | --- |
| Drum | The left 16 pads are the Drum Rack's, with its names and colors. Pressing one plays it and selects it (cyan ring). The right 16 play that drum at 16 pitches, as on Ableton Move. The arrows after **Pads** go to the next 16 drums. |
| Note | All 32 pads are notes. The root has the track's color. |
| `<` `>` | The previous or next track that fits: Drum Racks in Drum, other instruments in Note. |
| Red dot | The track is armed. Live plays only armed tracks, so the arrows, **Drum** and **Note** arm theirs, as Push does, and disarm the one the pads armed before. A track you armed yourself stays armed, unless Live's Exclusive Arm is on. Opening the app arms nothing; if the dot is gray, press any pad once to arm. |
| Key button | Root, scale (all of Live's), **In key** or **Chromatic**, and **Follow Live**, which uses the scale set in Live. |
| Grid interval | In the key panel, in Note mode with **In key**: 3 to 8. It is how many notes up the scale each row starts from the row below. At 4 the second row starts on the 5th note. At 8, the default, no note appears twice. At 3 each row starts a fourth up, as on Push. |
| Chromatic | In Note mode each row starts 5 semitones above the row below. In Drum mode the 16 pitches are 16 semitones in a row. |
| Velocity | Press it, then press a pad and drag **up or down**. Lifting plays the pad once. Each drum has its own velocity, which its 16 pitches share; all notes share one. Press **Velocity** again to play. |
| Accent | Every pad plays at 127. |
| Octave | Moves the 16 pitches, or the notes. Each track remembers its octave in Note mode. |
| Lights | A pad lights up when a clip on that track plays its note, and when another pad with the same note is held. |

The panel opens to the right of the clip launcher and has an icon in the dock. It remembers
its settings, its place, and whether it is hidden.

**Two notes at a time.** The app follows your two index fingertips, so one note per hand.

**Perform lock.** Nothing here is locked in Perform.

**Different from the spec.** 8 x 4 notes instead of 8 x 8, and velocity is a press and drag
instead of a pinch ring. Note names use `#` and `b`, because the default font has no music signs.

## How one drum gets 16 pitches

A Drum Rack uses the note's number to pick the drum, so the number can't also set the pitch.
The pitch goes beside it as a bend for that note alone. This is MPE, and Push uses it for the
same layout. It needs two things:

1. **MPE on** for the IAC port in Live (step 2 below).
2. An instrument on the drum pad that **accepts the bend**, with a range of 48 semitones:
   - **Drum Sampler:** right-click its title bar and check that **Enable Per-Note Pitch Bend** is
     ticked. Live's manual says it is on by default.
   - **Simpler:** to see and change its MPE settings, convert it to **Sampler**.
   - 48 is the MPE standard's default, but Live's manual doesn't say which range each instrument
     uses. If the pitches climb by too much or too little, start the bridge with another range,
     for example `--bend-range 24`.

If a drum plays the same pitch on all 16 pads, its instrument ignores the bend.

## Try it

This has been tested with made-up data only: not yet in Unity, on the Quest, or with a real Live.
Step 3 checks the riskiest part without the headset.

### 1. Get the files (Mac, zsh)

The bridge app changed too, so this also sets it up again. Quit the running bridge (Ctrl+C) first.
On GitHub open the repo and choose **Code > Download ZIP**. Then in Terminal:

```zsh
cd ~/Downloads
rm -rf LiveVR-main && unzip -q LiveVR-main.zip
UNITY_PROJECT="/Volumes/1Tb/Unity Projects/livevrtest"
cp -R LiveVR-main/unity/Assets/LiveVR/ "$UNITY_PROJECT/Assets/LiveVR/"
cp -R LiveVR-main/remote_script/LiveVR/ ~/Music/Ableton/User\ Library/Remote\ Scripts/LiveVR/
cd LiveVR-main/bridge
python3 -m venv .venv && source .venv/bin/activate && pip install -r requirements.txt
python -m livevr_bridge
```

`rm -rf` removes the old `LiveVR-main` folder with its latency logs in `bridge/logs`. Copy
them somewhere else first if you want to keep them. Leave the bridge running.

### 2. Live

1. Quit and reopen Live, so it loads the new Remote Script.
2. **Settings > Link, Tempo & MIDI**, under **MIDI Ports**: for the **IAC Driver (Bus 1)** input,
   keep **Track** on and turn **MPE** on.
3. Use a set with a Drum Rack track and one or two instrument tracks. Set **MIDI From** to
   **All Ins** or **IAC Driver (Bus 1)** with **All Channels**, not a single channel.

### 3. Check the 16 pitches without the headset

Arm the Drum Rack track. In a second Terminal:

```zsh
cd ~/Downloads/LiveVR-main && python3 tools/fake_headset.py --pitches --taps 13 --rate 2
```

You should hear the drum on C1 climb a semitone at a time, up to an octave. If it stays at one
pitch, see [the two things it needs](#how-one-drum-gets-16-pitches). `--note 38` tries another drum.

### 4. Unity

1. Switch to Unity and wait for it to compile. The Console should have no red errors.
2. Open the `LiveVR Perform` scene. There is nothing to add: **LiveVR App** now has
   **Show Pads** ticked.
3. **File > Build Profiles > Build And Run**.

### 5. In the headset

The pads are to the right of the clip launcher.

1. Press **Drum**. The red dot comes on, and the names and colors match the Drum Rack.
2. Play a few drums, then the pitches on the right. The pad marked **Original** sounds like the drum itself.
3. Press **Note**, then `>` to go through your instruments. Each time, Live arms that track.
4. Press the key button, choose a root and scale, and try the grid intervals. Press **Done**.
5. Press **Velocity**, drag on a pad, and press **Velocity** again.
6. Launch a clip on the pads' track: the pads light up in time with it.
7. Hide and show the panel from the dock while holding a note: the note must stop.

Most useful to hear back: do fast taps on neighboring pads ever play the wrong one, and is
turning to the right to play comfortable?
