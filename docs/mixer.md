# Mixer panel (Phase 1)

The second Phase 1 panel: a strip for each of the eight tracks the clip launcher
shows, plus the master, on the same smoked glass. Spec: MIX-1, MIX-2, MIX-3.

```
 Mix  Perform                                               Live  120.0 BPM
 Drums     Bass      Keys      Vox      ...                       Master
   C        20L        C         C                                  C
 [--|--]   [-|---]   [--|--]   [--|--]                            [--|--]
 -6.0 dB   0.0 dB   -12.0 dB  -inf dB                             0.0 dB
 [fader]|  [fader]|  [fader]|  [fader]|  ...   (| = meter)        [fader]|
 [M] [S]   [M] [S]   [M] [S]   [M] [S]
 [o] [#]   [o] [#]   [o] [#]   [o] [#]         (o = arm, # = stop)
 [<<][<][>][>>] 1-8 of 12  [Volume]  [A Reverb][B Delay][C ...][D ...]  [Pin]

                       (==== move handle ====)
```

**It rests compact**, with only names, faders and meters, and opens into the layout above when
a hand stays over it. See [the dock and the compact mixer](dock.md).

## What it does

| Part | Behavior |
| --- | --- |
| Fader | Press down on it anywhere with one finger, as deep as for a button (6 mm), and slide. Brushing it does nothing, and it **never jumps to where you pressed**. Slow movement counts for about a third, for fine changes; a fast stroke counts in full. No pinch needed. The lit column is in the track's color, and goes dark when the track is silent (muted, or another track is soloed). It sticks lightly at 0 dB, where the tick is. The dB value above it is Live's own text, so it trails the cap by about a tenth of a second. |
| Pan | The same gesture, sideways. It moves more slowly than your finger, for finer steps, and sticks lightly at center. |
| Letting go | Lift your finger. The value freezes as you start to lift and the touch ends 12 mm above where it began. If you drop your hand down through the panel instead, the drop is taken back. |
| While you drag | That finger works only the fader: sliding off its edge presses nothing, and it can't trigger Recenter. |
| Mute, Solo, Arm | Yellow, blue and red when on. Solo and Arm follow Live's **Exclusive Solo** and **Exclusive Arm** settings, as clicking in Live does. |
| Stop | Stops the track's clips, as on the clip launcher. |
| Spacing | Buttons are 18 mm with 10 mm between them, and tracks stand 14 mm apart. The panel is 57 cm wide. |
| Meters | Beside each fader, green, turning yellow near the top. Live updates its script about 10 times a second, so the headset smooths the fall. The spec asks for 15 (MIX-3), so fast hits can be missed. |
| MIDI track without an instrument | Shows *No audio* and no fader, because Live has none there either. Mute, solo and arm still work. |
| Arrows | Move the same window as the clip launcher's, so both panels always show the same tracks. A drag in progress lets go when the window moves. |
| Place | Opens to the left of the clip launcher the first time. Its move handle (below the panel, in the middle) and remembered place work the same way. Recenter (left pinch, 1.5 s) brings back all panels. |

## Sends

The buttons in the bottom row of the open mixer choose what the faders set.

| Part | Behavior |
| --- | --- |
| Volume | The faders set volume. The mixer always opens on this. |
| A, B, C, D | One button for each return track in the set, with its name and color. Press **A Reverb** and the eight faders set how much of each track goes to the reverb. All the way down is off, all the way up is 0 dB. |
| Seeing where you are | The columns take the return track's color, the caps carry its letter, and the title says *Sends to A Reverb*. |
| The last strip | While you are on a send, it is that return track instead of the master: its volume, pan, mute, solo and meter. |
| Pan, mute, solo, arm, stop | Work as on Volume. A muted track's column is dark here too. |
| More than four return tracks | The buttons get narrower and an arrow shows the next four, and goes round. Live allows twelve. |
| Closing | On a send, the mixer waits 10 seconds after your hand has left, so you can pull back and listen. It closes after 0.8 seconds if your hand settles on the panel it covers. Closed, it always sets volume. Pinned, it stays open on the send you chose. |
| A return track is deleted in Live | The faders go back to volume, because the letters may now mean other returns. |
| No return tracks | The row says so instead. |

It works the same in Perform and Produce. Adding and naming return tracks, and Live's Pre and Post
switches, stay on the Mac.

**Perform lock.** Nothing here is locked in Perform. The spec locks delete, duplicate,
quantize and clip length only.

**Different from the spec.** The spec keeps pan for the Produce workspace and as a dial.
Here it is a slider, because a 48 mm dial is wider than the 46 mm strip, and it shows in Perform
too. Untick **LiveVRApp > Mixer Pan** to hide it. Sends use the faders, one send at a time, instead of
four small dials on every track, which would need 78 mm more depth and cover most of the device panel. Meters were planned for Phase 2.

**Not in this panel yet:** a fine mode for faders.

**Not checked with real Live yet:** the sends and return tracks. Ableton documents that a track has one send
per return track; that a send ends at 0 dB is how Live's own mixer shows it.

## Try it

### 1. Get the files (Mac, zsh)

After the pull request is merged, on GitHub open the repo and choose
**Code > Download ZIP**. Then in Terminal:

```zsh
cd ~/Downloads
rm -rf LiveVR-main && unzip -q LiveVR-main.zip
UNITY_PROJECT="/Volumes/1Tb/Unity Projects/livevrtest"
cp -R LiveVR-main/unity/Assets/LiveVR/ "$UNITY_PROJECT/Assets/LiveVR/"
cp -R LiveVR-main/remote_script/LiveVR/ ~/Music/Ableton/User\ Library/Remote\ Scripts/LiveVR/
```

### 2. Live

1. Quit and reopen Live, so it loads the new Remote Script.
2. Use your clip launcher test set (more than 8 tracks). Include one MIDI track with no
   instrument, and one group if you like. **Turn your speakers down a little** for the first try.
3. Check it without the headset:

   ```zsh
   cd ~/Downloads/LiveVR-main && python3 tools/osc_probe.py --seconds 10 --meters
   ```

   You should see a `/livevr/mixer` line per track with its dB value, a last one for the
   master, and `meters` lines that move while something plays. Move a fader in Live: a new
   `/livevr/mixer` line appears. `/livevr/return` lines list the return tracks, and turning a send
   in Live prints a new `/livevr/sends` line.

### 3. Unity

1. Switch to Unity and wait for it to compile. The Console should have no red errors.
2. Open the `LiveVR Perform` scene. There is nothing to add: **LiveVR App** now has
   **Show Mixer** ticked.
3. **File > Build Profiles > Build And Run**.

Quick check in the Editor (optional): untick **Show Clip Launcher** so the mixer opens
straight ahead, set **Mac Address** to `127.0.0.1`, and press Play. Drag faders with the
mouse. Undo both changes before building.

### 4. In the headset

Hold a hand over the mixer to open it, and press **Pin** if you want it to stay open for these steps.

The mixer opens to the left of the clip launcher; turn your head about 80 degrees, or
pinch the handle below it and put it where you like.

If you placed the mixer before it got wider, it may now overlap the clip launcher: move it
by its handle, or hold a left pinch for 1.5 s to put both panels back side by side.

1. Names, colors, dB values and lit buttons match Live.
2. Brush a fader: nothing moves. Press down on it away from its cap and hold still: the cap
   turns cyan and stays put. Slide slowly for a small change, then fast for a full sweep.
   Live's fader follows.
3. Lift off slowly, then quickly, then drop your hand through the panel. The value should
   stay where you left it each time.
4. Slide sideways off a fader onto the next strip, and down past the buttons: nothing else reacts.
5. Drag up to 0 dB: it sticks at the tick. Pan: it sticks at center.
6. Tap M, S, arm and stop. With Exclusive Solo on in Live, a second solo clears the first.
7. Move a fader and a mute in Live with the mouse: the panel follows.
8. Play some clips: the meters move with the sound.
9. Press an arrow on either panel: both move to the same tracks.
10. Hold a left pinch for 1.5 s away from the panels: both come back, side by side.

**Sends** (use a set with at least two return tracks, such as a reverb and a delay):

1. Open the mixer and press **A**. The caps glide to each track's send, with an A on them, and match Live.
2. Drag one up while the track plays: you hear more reverb, and Live's Send A follows. The track's
   volume stays where it was.
3. Drag the last strip: Live's return track A follows. Mute and solo it.
4. Take your hand away and listen: the mixer stays open for 10 seconds, then closes and shows volume.
5. On a send, move your hand to the panel above: the mixer closes after a moment.
6. Pin the mixer on a send and take your hand away: it stays on that send.
7. Move one send fader and press Undo in Live **once**. Does the whole move go back?
8. Try the same in the other workspace.

Most useful to hear back: does a fader **grab when you want it to** and **stay put when you
let go**? Two settings on **LiveVR App** change the feel:

- **Fader Slow Gain** (0.35): how much of a slow finger movement counts. Lower is calmer; 1
  makes the fader follow your finger exactly.
- **Press Depth Mm** (6): how deep to press before a fader takes hold. It also applies to
  tiles and buttons.
