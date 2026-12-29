# Palm menu and settings (Phase 1)

Turn your left palm to your face and a small menu appears high and to the right of your hand. Press its
buttons with your right hand: switch between Perform and Produce, recenter, open the settings, or open
and save [layouts](layouts.md).

```
              [ Perform   ] [ Produce      ] | [ Layout 1 ] [ Layout 2 ]
              [ Play live ] [ Build tracks ] |
              [ Recenter  ] [ Settings     ] | [ Layout 3 ] [ Save     ]
   (palm)
```

## The menu

| Part | Behavior |
| --- | --- |
| Opens | With your palm facing you, fingers open, near the middle of your view, for 0.3 s. Never within 5 cm of a panel (the settings don't count), and never while that hand holds a fader, dial or move handle, so playing doesn't open it. A line under the dock says how until you have done it once. |
| Doesn't open | Hold your palm up for 0.8 s and a line in front of it says why, for example **Move your hand away from the panel** or, on the wrong hand, **The menu is on your left palm**. |
| While open | It follows your hand and **stands still** when your other index finger comes within 8 cm. |
| Closes | 0.4 s after you turn your palm away or lower your hand, never while a finger is on it. |
| Perform, Produce | Cyan is the one you are in. Changes the panels in about 0.3 s; the menu stays, so you can go straight back. Playback and recording carry on. A note you are holding ends. |
| Recenter | Puts the panels back in the standard layout in front of you. For 8 s the button is then **Undo**, which puts them back where they were. A panel you have moved by hand in between stays put. Undo also shows after a layout button that made something unsaved go away. |
| Layouts, Save | Three arrangements of your panels for each workspace. See [Saved layouts](layouts.md). |
| Settings | Opens the settings where the menu was, and closes the menu. While they are open the button says **Close**. |
| Without Live | The menu and the settings still work. |

**Press with the other hand.** A pinch with your palm turned to you is the Quest's own gesture and
can open its menu. While the palm menu is open, a long pinch doesn't recenter. Away from it, holding
a left pinch for 1.5 s still recenters, and Undo works for that, too.

**Perform and Produce** each remember where their panels are, which ones the dock hides, the
mixer's pin, and whether the transport bar is open. The settings, the pads' mode, scale and
velocities, and the tracks and scenes in view are shared. Produce has smaller clips, the
[step sequencer](sequencer.md) and the [editing actions](editing.md). The app starts in the
workspace set on **LiveVR App**.

## The settings

Changes apply at once, are remembered, and are the same in both workspaces. The tick on a slider is
its starting value, and the slider catches on it.

| Setting | Choices | What it does |
| --- | --- | --- |
| Pad size | 36, **40**, 46 mm | The whole pads panel resizes; its left edge stays put. |
| Pad velocity | 1 to 127, starts at **100** | For pads you haven't set yourself. Drums you have set keep their own, and Accent stays at 127. |
| Panel opacity | 60 to 100 %, starts at **75** | How much of the room shows through the glass. |
| Room | **Clear**, Dimmed | Dimmed darkens the room by about half behind the panels. |
| I press with | Left hand, **Right hand** | Moves the menu and the long recenter pinch to your other hand. Panels stay where they are. |
| Click sound | Off, **Soft**, Loud | In the headset, for buttons. Pads and clips never click. When you choose Soft or Loud, the top of the panel says whether the click is playing and how loud the headset is set, or what is wrong. |
| Connection | Details | The Mac it is connected to, and a page with both links, their speed and **Use another Mac**. See [Connection](connection.md). |

The panel stays where it opened when you lower your hand, and has the usual
[move handle](move-panels.md). Where it lies over another panel, that part is hidden and can't be
pressed. Close it with its cross, or from the menu.

If you had set velocities before this version, those pads keep them, also if you left them at 100.

The times, distances and angles are first guesses. They are at the top of
`Interaction/PalmOpen.cs`, checked by `tools/palm-check`; the size of the menu is in
`Panels/PalmMenu.cs`. **Show Palm Menu** on **LiveVR App** turns it off.

## Try it

### 1. Get the files (Mac, zsh)

After the pull request is merged, on GitHub open the repo and choose
**Code > Download ZIP**. Then in Terminal:

```zsh
cd ~/Downloads
rm -rf LiveVR-main && unzip -q LiveVR-main.zip
UNITY_PROJECT="/Volumes/1Tb/Unity Projects/livevrtest"
cp -R LiveVR-main/unity/Assets/LiveVR/ "$UNITY_PROJECT/Assets/LiveVR/"
```

If your bridge or Live's Remote Script is from before pairing, copy those too, as in
[Connection](connection.md#1-get-the-files-mac-zsh).

### 2. Unity

1. Switch to Unity and wait for it to compile. The Console should have no red errors.
2. Open the `LiveVR Perform` scene. There is nothing to add: **LiveVR App** now has
   **Show Palm Menu** ticked.
3. Optional, without the headset: press Play, click the Game view, and press **M** to open the menu.
   Click its buttons with the mouse.
4. **File > Build Profiles > Build And Run**.

### 3. In the headset

1. Hold your left hand away from the panels and turn the palm to your face, fingers open. The menu
   opens above and to the right of it, and the line under the dock is gone.
2. Bring your right index finger close: the menu stands still. Lower your left hand: it closes.
3. Play the pads and clips for a while with both hands. The menu must stay closed.
4. Start a clip, then press **Produce**: the clips get smaller and the music goes on. Move a panel,
   press **Perform**, then **Produce** again: the panel is where you left it.
5. Move a few panels, press **Recenter**, then **Undo** within 8 s: they go back.
6. Press **Settings** and lower your hand: the panel stays. Try each row and watch the pads, the
   glass and the room. Listen to **Soft** and **Loud**.
7. Choose **Left hand**: the menu now opens on your right palm, above and to the left of it.
8. Close the settings, quit the app and open it again: your choices are still there.

Most useful to hear back: does the menu open **when you want it to**, does it ever open **while you
play**, and is it **easy to hit**?
