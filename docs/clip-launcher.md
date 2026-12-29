# Clip launcher panel

Live's Session view as an 8-track by 8-scene grid on a
smoked glass panel in the Perform workspace. Spec: Session mode, SES-1 to SES-6,
WSP-2 (Perform locks editing), SPA-2 and SPA-3 (movable panels, remembered place).

```
 Session  Perform                                        Live  120.0 BPM
 Drums     Bass      Keys      Vox      ...                    Scenes
 [clip]    [clip]    [     ]   [  +  ]  ...                    [> Intro  ]
 ...                                                           ...
 [ stop ]  [ stop ]  [ stop ]  [ stop ] ...                    [ Stop all]
 [<<][<][>][>>]     Tracks 1-8 of 12     Scenes 1-8 of 20      [^^][^][v][vv]

                       (==== move handle ====)
```

## What it does

| Part | Behavior |
| --- | --- |
| Clip tile | Tap to launch with Live's launch quantization. Shows the clip's color and name. **Empty**: outline only, with a faint plus on an armed track, where a tap starts recording. **Stopped**: 45% brightness, play mark. **Queued**: blinks on the beat with a white outline. **Playing**: full brightness and a white ring that fills once per loop. **Recording**: red with a white dot. Hover (finger within 5 cm): lifts 4 mm with a cyan rim. Press: sinks 7 mm and flashes white. |
| Empty slot, track not armed | A tap stops the track, as clicking an empty slot does in Live. |
| Group track slot | Launches the group's clips, like in Live. It draws as empty for now. |
| Track header | Track name in its color, with a color bar. |
| Stop button | Stops the track. Lit in the track color while a clip plays; blinks once a stop is queued. |
| Scene column | Scene name and color; tap to launch the row. Blinks while queued. **Stop all** stops every clip. |
| Arrows | Single arrows move the window one track or scene, double arrows a bank of eight. They grey out at the edge of the set. Live draws the same window as a colored box in its Session view. |
| Live drops | The panel dims to 40%, ignores touches, and the header says *Reconnecting to Live...* in amber until the script answers again. |
| Move handle | The bar just below the panel, in the middle, like the one under a Quest window. Pinch it with either hand to move the panel. With a hand within 8 cm it brightens, grows and says *Pinch and move*; the words stop once you have moved a panel. Tapping it does nothing, and a pinch over the panel itself never moves it. The panel tilts to suit its height and turns as you carry it round you; with both hands on the bar you turn it left or right (see [move-panels.md](move-panels.md)). The handle and the edge turn cyan while held. Let go and the place is saved for this workspace. |
| Recenter | Press **Recenter** on the [palm menu](palm-menu.md), or hold a left-hand pinch for 1.5 s (anywhere but the move handle), to bring the panels back in front of you. |

**Perform lock.** In Perform, nothing on this panel edits clips. In Produce it has a
column with Duplicate, Quantize, Delete and Undo (see [editing.md](editing.md)). The
Remote Script refuses editing commands while the headset says it is in Perform. The [palm menu](palm-menu.md) switches the workspace;
the app starts in the one set on the **LiveVRApp** component (Perform by default). Produce
uses smaller tiles.

**Not in this panel yet:** pinch-and-swipe to scroll the ring (SES-4 asks for arrows
*and* a gesture; arrows are here), the light-column fader under each track (see the [mixer](mixer.md)),
track selection, spatial anchors (places are saved in the headset's tracking space,
which holds while the Quest keeps the same boundary), the spec's fonts (it uses
TextMeshPro's default font), and rounded panel corners.

## Check it in the headset

Use a set with more than 8 tracks and 8 scenes, so the arrows have somewhere to go: clips in different
colors, a few named scenes, one armed track. `python3 tools/osc_probe.py --seconds 5` shows what Live
sends without the headset, and Live draws a colored box around the 8 x 8 window.

1. Tiles match Live: colors, names, empty slots as outlines, the armed track's empty
   slots with a plus.
2. Tap a stopped clip: it blinks on the beat until the next bar, then plays with the
   ring filling once per loop. Live does the same.
3. Tap a scene: the whole row launches. Tap **Stop all**: everything stops.
4. Tap a track's stop button while it plays: it blinks, then the clip stops.
5. Tap an empty slot on the armed track: Live starts recording a new clip there (red,
   white dot). Tap an empty slot on an unarmed track while it plays: the track stops, like in Live.
6. Arrows: single arrows move one step, double arrows eight. The box in Live's Session
   view moves with them, and the header line shows where you are.
7. Change something in Live with the mouse (launch a clip, rename a track, recolor a
   clip): the panel follows within about a tenth of a second.
8. Bring a hand toward the handle below the panel: it brightens before you touch it.
   Work the arrows and stop buttons above it: the panel must not move. Then pinch the
   handle and move the panel somewhere comfortable. Quit the app and start it again: the
   panel comes back where you left it. Hold a left pinch for 1.5 s to bring it back in
   front of you.
9. Quit Live while the app runs: the panel dims, says *Reconnecting to Live...*, and
   ignores taps. Reopen Live: it lights up again within a few seconds.
