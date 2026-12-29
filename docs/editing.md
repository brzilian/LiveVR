# Editing actions

Duplicate, quantize and delete clips and scenes from the [clip launcher](clip-launcher.md). They are
in a column at its left edge, only in the Produce workspace.

```
 Session  Produce                                          Live  120.0 BPM
 [Duplicate]  |  Drums     Bass      Keys      ...               Scenes
 [Quantize ]  |  [clip]    [clip]    [clip]    ...               [> Intro ]
 [Delete   ]  |  [clip]    [clip]    [     ]   ...               [> Verse ]
 Copied Line  |  ...
 to scene 3   |  [ stop ]  [ stop ]  [ stop ]  ...               [Stop all]
 [Undo     ]  |  [<<][<][>][>>]     Tracks 1-8 of 12             [^^][^][v][vv]
```

## What it does

Press an action, then a clip or a scene. Cyan outlines mark what the action can work on; the rest
dims, and nothing launches. The button goes out after one action, when you press it again, or when
your hand has been away for 10 seconds. After that, clips launch again.

| Part | Behavior |
| --- | --- |
| Duplicate a clip | The copy goes into the next free slot below, as with Live's own Duplicate. If there is none, Live adds a scene. The copy flashes white and doesn't start. If it lands outside the window, the window moves to it. |
| Duplicate a scene | The whole row is copied right below it. |
| Quantize a clip | MIDI clips only. While the button is lit, choose the grid (1/4 to 1/32, 1/8T, 1/16T) and how far the notes move (50% or 100%). Both are remembered. The clip keeps playing. |
| Delete a clip | Hold it for half a second, until it has filled with cyan. Let go earlier and nothing happens. A clip that plays stops. |
| Delete a scene | Hold it for a full second. The column says how many clips go with it, including those on tracks outside the window. A set keeps at least one scene. |
| Undo | The same as on the [transport bar](transport.md): it takes back the last change in Live, whatever that was. |
| Quantize in the [sequencer](sequencer.md) | One press moves the chosen sound's notes onto the steps, at the step size that is lit. |

**How quantize works.** Notes move to the nearest line of the grid. One just before the end of the
loop goes to the last line in it, because at the end itself it would never sound. If two notes of
one pitch land together, the louder one stays. Unlike Live's own Quantize, it doesn't add the set's
swing.

**Safety.** The headset names the clip by its place *and* its name. If something else is there by
the time the message arrives, the script changes nothing and the column says so. The headset asks
again when it hears no answer, but the script does each request only once. In Perform there is no
column, and the script refuses these changes too.

**Limits.** Tracks can't be deleted or duplicated. Group slots and the notes of audio clips are left
alone. You can't choose where a copy goes.

## Check it in the headset

**Use a copy of a set**: these buttons change and delete clips.

1. Open the palm menu and press **Produce**. The column is left of the clips.
2. Press **Duplicate**, then a clip. The copy flashes in the next free slot below. Press **Undo**
   once: the copy should be gone, and nothing else.
3. Do the same with a scene, and with **Quantize** on a MIDI clip you played loosely.
4. Press **Delete** and tap a clip: nothing goes. Hold it until it is full: it goes. **Undo** once.
5. Press **Delete** and hold a scene. Compare the number of clips on the left with Live. **Undo** once.
6. Press **Delete**, then **Delete** again: clips launch as before.
7. In the sequencer, pick a drum with notes off the grid and press **Quantize**.

If something doesn't work, the script's log is
`~/Music/Ableton/User Library/Remote Scripts/LiveVR/logs/livevr.log`.
