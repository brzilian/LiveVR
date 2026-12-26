# Transport bar (Phase 1)

A small bar with play, stop and tempo, just above your view of the clip launcher. **More** opens
the rest above it.

```
 Position 17.2.3  Meter 4/4       Clips launch every [<] 1 Bar [>]
 [Record     ][Record  ][Overdub     ]  [Click    ][Tap    ]  [Undo][Redo]
 [Arrangement][New clip][Playing clip]  [Metronome][4 times]
 ---------------------------------------------------------------------------
 [Play]  [Hold to stop]   [-1]   120.00   [+1]  [1  ]   [More]
                                 o o o o        [0.1]
                      (==== move handle ====)
```

## The bar

| Part | Behavior |
| --- | --- |
| Play | One press. Green while playing, when it ignores touches, so a stray one can't start the song again. |
| Stop | **Press and hold for half a second**, while it fills with cyan. A shorter touch does nothing but say *Keep holding*. |
| Tempo | **-** and **+** go one step per press: to the next whole BPM, or the next tenth with **0.1** chosen. Hold one and it repeats, ten steps a second. The number turns cyan while it changes. |
| Dots | One for each beat in the bar, so seven in 7/8. White on the first beat, cyan on the others. |
| More | Opens and closes the part above. The bar and its handle stay where they are. Closed at first in Perform and open in Produce, then remembered for each. A **red dot** on it means something is recording while the part is closed. |

## Behind More

| Part | Behavior |
| --- | --- |
| Position, Meter | Bar, beat and sixteenth as Live shows them, and the time signature. |
| Clips launch every | Live's launch quantization. `<` launches less often, up to 8 bars; `>` more often, down to none. |
| Record, *Arrangement* | Live's Arrangement Record. Red when on: *Ready* while stopped, *Recording* while playing. |
| Record, *New clip* | Records a new clip on the armed tracks and starts Live if it is stopped. Press again and the clip loops. With no track armed it says *Arm a track*. |
| Overdub | Live's Session Overdub: adds what you play to the MIDI clip that is playing. Live may switch it on by itself while it records a new clip. |
| Click | Live's metronome. |
| Tap | Tap four times in time; the fourth sets the tempo, rounded to the step you chose. More taps make it steadier. A pause of 2 s, or a missed tap, starts the count again. |
| Undo, Redo | Live's own, so they take back the last change in the set, whatever it was. Dimmed when there is nothing to take back. |

Everything follows Live, also when you change it on the Mac. Without Live the bar dims and ignores
touches, except **More**. Nothing is locked in Perform.

**Different from the spec.** In Perform, recording a clip and launch quantization are one press
away, behind More. Launch quantization can be changed, not only seen.

**Setting** on **LiveVR App**: **Show Transport**.

The logic is in `Interaction/TransportLogic.cs`; `tools/transport-check` tests it with made-up
presses. The new messages are listed at the top of `remote_script/LiveVR/surface.py`.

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

The bridge app hasn't changed. `rm -rf` removes the old `LiveVR-main` folder, with its bridge and
the latency logs in `bridge/logs`. If your bridge runs from there, set it up again as in
[the setup guide](setup.md#2-mac-the-bridge).

### 2. Live

**Quit and reopen Live**, so it loads the new Remote Script. With the old one, play and stop work
but the tempo buttons do nothing and everything behind More stays empty.

Use a set you can spoil: these steps record into it.

### 3. Unity

1. Switch to Unity and wait for it to compile. The Console should have no red errors.
2. Open the `LiveVR Perform` scene. There is nothing to add: **LiveVR App** now has
   **Show Transport** ticked.
3. **File > Build Profiles > Build And Run**.

### 4. In the headset

The bar opens straight ahead of you, just below eye level. If your panels aren't in front of you
then, hold a left pinch for 1.5 s, away from the panels, to line everything up. That also moves
panels you placed yourself.

1. Press **Play**. It turns green, and the dots follow Live's beat.
2. Touch **Stop** briefly: the music goes on. Hold it: the music stops.
3. Press **+** a few times, then hold it. Choose **0.1** and press **-**. Live shows the same tempo.
4. Press **More**. The part opens above; the bar doesn't move.
5. Tap **Tap** along with some music. After four taps the tempo is set.
6. Press **Undo**: the tempo goes back. Press **Redo**.
7. Press `>` and `<` beside **Clips launch every**, and compare with the menu in Live's control bar.
8. Arm a MIDI track, press **Record / New clip**, play a few pads, and press it again: the clip loops.
9. Press **Overdub** and add some notes to that clip.
10. Turn on **Record / Arrangement** and press **Less**: More shows a red dot.
11. Change the tempo and the metronome on the Mac: the bar follows.
12. Hide and show the bar with **Transport** in the dock.

Most useful to hear back: can you **reach and read** the bar without it being in the way, is half a
second the right **hold for Stop**, and does **tapping** find the tempo?
