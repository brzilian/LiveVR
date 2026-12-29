# Device macros panel (Phase 1)

The third default panel: the macros of the rack selected in Live, eight dials in a row
on the same smoked glass. Spec: WSP-5. In Produce the
[device panel](device.md) takes its place, with every control of the device; the macros are its first set.

```
 Macros  Perform                                            Live  120.0 BPM
 Bass  Wobble Rack
 Cutoff    Reso      Drive     Macro 4   ...
 1.2 kHz   35 %      64        0         ...
 (dial)    (dial)    (dial)    (dial)    ...
 [<] [>] Rack    Press a dial with one finger...          [1-8] [9-16]

                       (==== move handle ====)
```

## What it does

| Part | Behavior |
| --- | --- |
| Dial | Press down on it anywhere with **one finger**, as deep as for a button (6 mm), and drag **up or down**. It is the same gesture as a mixer fader: brushing it does nothing, it never jumps, slow movement counts for about a third, and a fast 10 cm stroke covers the full range. No pinching or turning. |
| How to use it, before you touch | Two small arrows on each dial point the ways to drag. With a finger above a dial, its arrows and rim turn cyan; while held, the whole knob is cyan. A line at the bottom says how it works until you have turned a dial once. |
| Names and values | Above the dials, so your hand doesn't cover them. Both are Live's own text. The value trails your finger by about a tenth of a second. |
| Which rack | The device selected in Live if it is a rack; otherwise the rack that device is inside; otherwise the first rack on the selected track. |
| Rack arrows | Select the previous or next rack in the set, in Live too, going round at the ends. They count racks that sit directly on a track. For a rack inside another rack, select it in Live. |
| 9 to 16 | The page buttons appear when the rack shows more than eight macros. A rack with fewer than eight shows only those. |
| Dimmed dials | Unmapped macros are half as bright. A macro that another rack controls is dimmed too and can't be turned, as in Live. If the rack is off, all its dials dim to 40% and still work. |
| Changing rack or page mid-drag | The dial lets go, and nothing reaches the new rack. |
| Place | Opens above the compact mixer the first time, or to the right of the clip launcher if **LiveVRApp > Compact Mixer** is off. Move handle, remembered place and Recenter work as on the other panels. |

**Perform lock.** Nothing here is locked in Perform.

**Different from the spec.** The spec has you pinch and twist a dial, pull away for fine
steps, and double-pinch to reset. Pressing with one finger was easier than pinching in the
mixer's headset test, so dials use that instead. There is no reset gesture here; in Produce,
two quick taps do that on the [device panel](device.md). A tap on a dial doesn't move the value.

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
2. Use a set with two or three racks on different tracks. Map a few macros on one, and give
   one rack more than eight macros (the **+** button beside its macros).
3. Select a rack and check it without the headset:

   ```zsh
   cd ~/Downloads/LiveVR-main && python3 tools/osc_probe.py --seconds 10
   ```

   You should see a `/livevr/rack` line with the track and rack name, and a `/livevr/macro`
   line per macro. Turn a macro in Live: a new line appears.

### 3. Unity

1. Switch to Unity and wait for it to compile. The Console should have no red errors.
2. Open the `LiveVR Perform` scene. There is nothing to add: **LiveVR App** now has
   **Show Macros** ticked.
3. **File > Build Profiles > Build And Run**.

### 4. In the headset

The panel opens above the mixer, to the left of the clip launcher. If you have placed it before,
it is where you left it; hold a left pinch for 1.5 s to see the new layout.

1. Rack name, macro names and values match Live.
2. Hold a finger over a dial: the arrows and rim turn cyan. Press down and drag up, then down.
   Live's macro follows.
3. Lift off slowly, then quickly. The value should stay where you left it.
4. Drag up past the names, and sideways over the next dial: nothing else reacts.
5. Turn a macro in Live with the mouse: the dial follows.
6. Press the rack arrows: Live selects the next rack and the dials change with it.
7. Select a rack with more than eight macros and press **9-16**.
8. Select a track with no rack: the panel says so, and the arrows still work.

Most useful to hear back: is it **clear that you press and drag**, and is up and down the
direction your hand expects? **Fader Slow Gain** on **LiveVR App** also sets how calm the
dials are.
