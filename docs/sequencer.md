# Step sequencer (Phase 2, Produce)

One panel for the notes of one MIDI clip: pick a sound on the left, then tap steps to add and remove
its notes. It is only in the Produce workspace, straight in front of you.

```
 Sequencer  Produce                                          Live  120.0 BPM
 [Pick clip]  Drums  Beat A        [<]  Bars 1-2 of 2  [>]        [Follow]
 Drums   [v] [^]          [Notes] [Velocity] [Length] [Chance]
 [ ] [ ] [ ] [ ]     1    [ ] [ ] [ ] [ ]  [ ] [ ] [ ] [ ]
 [ ] [ ] [ ] [ ]     1.3  [ ] [ ] [ ] [ ]  [ ] [ ] [ ] [ ]
 [ ] [ ] [ ] [ ]     2    [ ] [ ] [ ] [ ]  [ ] [ ] [ ] [ ]
 [ ] [ ] [ ] [ ]     2.3  [ ] [ ] [ ] [ ]  [ ] [ ] [ ] [ ]
 [1/4] [1/8] [1/16] [1/32]   Clip [-] 2 bars [+] [Double] [Quantize]  Step 5: velocity 90
                   (==== move handle ====)
```

## What it does

| Part | Behavior |
| --- | --- |
| Pick clip | Press it, then a clip in the clip launcher. The clip opens here and doesn't start. An empty slot on a MIDI track gets a new clip of one bar. Audio tracks are refused. Press **Pick clip** again to go back to launching. |
| Clips from Live | A MIDI clip you select in Live's Session view opens too. Clips you launch from the headset don't. |
| Sounds | A Drum Rack's pads with their names and colors, or 16 notes of the set's scale. A dot marks sounds with notes in this clip. The arrows go to the next 16 drums, or an octave. |
| Notes | Tap a step to add a note, tap again to remove it. A new note is one step long, at the pad velocity from the [settings](palm-menu.md). |
| Velocity, Chance | Press a step and drag up or down. 10 cm is the full range; a slow drag counts for less, as on the faders. |
| Length | Press a step and drag sideways. 1 cm is one step. A note ends at the next note of the same sound at the latest. |
| 1/4 to 1/32 | How long one step is. Notes don't move. A note between two steps shows on the nearer one. |
| Clip - and + | One bar shorter or longer, from 1 to 16. Notes past the end are kept and come back when the clip gets longer. |
| Double | Twice as long, with the notes copied. |
| Quantize | Moves the chosen sound's notes onto the steps, at the step size that is lit. For a whole clip, use the [editing actions](editing.md). |
| Follow | The steps turn the page with the playhead, but wait while a finger is near them. Turning a page yourself switches it off. |

On a step, the height of the color is the velocity, stripes mean a chance under 100%, a band is a
longer note, a white dot is another sound's note, and the cyan line at the top is the playhead.
Outlined steps are past the end of the clip.

A drag reaches Live when you lift the finger, so that it is one Undo step. **Undo** is on the
[transport bar](transport.md).

**Where things are in Produce.** The clips are now on the right, about 65 degrees round, and the mixer
and macros on the left, about 80 degrees. The pads start hidden; their dock icon brings them.
**The first time you open Produce after this update, its panels start from this layout**, because
a panel you had put straight ahead would lie under the sequencer. Perform is unchanged.

**Perform lock.** Perform has no sequencer, and the Remote Script refuses its changes there.

**Limits.** No triplets. Notes outside the set's scale play and show as white dots, but you can't
choose them on the left. In a clip longer than 256 bars of 4/4, only the start shows.

## Try it

You need the new app **and** the new Remote Script. The bridge is unchanged.

### 1. Get the files (Mac, zsh)

On GitHub, open the repo and choose **Code > Download ZIP**. Then in Terminal:

```zsh
cd ~/Downloads
rm -rf LiveVR-main && unzip -q LiveVR-main.zip
UNITY_PROJECT="/Volumes/1Tb/Unity Projects/livevrtest"
cp -R LiveVR-main/unity/Assets/LiveVR/ "$UNITY_PROJECT/Assets/LiveVR/"
cp -R LiveVR-main/remote_script/LiveVR/ ~/Music/Ableton/User\ Library/Remote\ Scripts/LiveVR/
```

`rm -rf` removes the old `LiveVR-main` folder. If your bridge runs from there, set it up again as in
[the setup guide](setup.md#2-mac-the-bridge).

### 2. Live and Unity

1. Quit and reopen Live, so it loads the new script. Use a copy of a set: this panel changes clips.
2. Switch to Unity and wait for it to compile. The Console should have no red errors.
3. **File > Build Profiles > Build And Run**.

### 3. In the headset

1. Open the palm menu and press **Produce**.
2. Press **Pick clip**, then a drum clip on the right. It opens and doesn't start.
3. Launch the clip. The cyan line moves over the steps.
4. Pick a drum, add and remove a few steps. Check that Live shows the same notes.
5. Press **Velocity**, **Length** and **Chance** in turn and drag on a step. After each, press
   **Undo** once: the whole drag should be undone.
6. Press **+** and **Double**, then `>`. Press **Follow** and hold a finger over the steps: the page waits.
7. Pick an empty slot on a MIDI track and add steps.

Most useful to hear back: do you hit the step you aim for, and does one Undo take back one change?
If something doesn't work, the script's log is
`~/Music/Ableton/User Library/Remote Scripts/LiveVR/logs/livevr.log`.
