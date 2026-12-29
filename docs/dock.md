# Dock and compact mixer (Phase 1)

Two ways to save room: a dock that hides panels and brings them back, and a mixer that
stays small until you reach for it.

```
 [ macros            ]   [ clip launcher   ]
 [                   ]   [                 ]
                         [                 ]
 [ compact mixer     ]   [                 ]
 [ names, faders,    ]   [                 ]
 [ meters            ]      (== handle ==)
    (== handle ==)       [Mixer][Session][Macros]   <- dock
```

## The dock

| Part | Behavior |
| --- | --- |
| Icons | Mixer, Session (the clip launcher), Macros (in Produce [Device](device.md)), [Pads](pads.md), in Produce Steps (the [step sequencer](sequencer.md)), and [Transport](transport.md), 48 mm each. One press hides the panel; one more brings it back **where it was**. It shrinks into its icon and grows out of it in about 0.3 s. |
| Showing or hidden | A panel that shows has a lit tile with a cyan bar. A hidden one is only an outline. |
| Before you touch | The icon under your finger gets a cyan rim. |
| Remembered | What is hidden stays hidden the next time you open the app, separately for Perform and Produce. A [saved layout](layouts.md) keeps it, too. |
| Place | Opens just below the clip launcher the first time. It has the same [move handle](move-panels.md) and remembered place as the panels, and stays put in the room. |
| Without Live | The dock still works. |

## The compact mixer

| Part | Behavior |
| --- | --- |
| Compact | Track names, volume faders and level meters, 574 x 163 mm. The faders work as they are. |
| Opening | Hold a hand over it, up to 10 cm above, for 0.15 s. It grows into the full 574 x 317 mm mixer. **The faders stay where they are**, so none moves away from your finger. A hand passing over it quickly doesn't open it. |
| Closing | 0.8 s after your hand has left. Never while you hold a fader. While the faders set a [send](mixer.md#sends), it waits 10 s, so you can pull back and listen, or 0.8 s once your hand settles on a panel it covers. It then goes back to volume. |
| Pin | At the bottom right of the open mixer. Cyan **Pinned** keeps it open when your hand leaves; press again to let it close. It is remembered, and a pinned mixer comes back open from the dock. |
| Edge | Turns cyan when a hand is near and the mixer is about to open or is in use. |
| Over other panels | The open mixer covers the lower edge of the macros or device panel. What it covers is hidden and can't be pressed until the mixer closes, and the rest of that panel dims to half. With the mixer pinned, the rest stays bright. A panel that reaches over the mixer from above, like the corner of the clip launcher, keeps working. |

The macros panel now starts above the compact mixer rather than to the right of the clip
launcher, so everything needs less turning of your head.

**Settings** on **LiveVR App**: **Show Dock**, and **Compact Mixer** (off: always the full mixer,
without a pin, and macros to the right of the clip launcher).

The timings and the 10 cm come from a mockup used with a mouse. They still need a try with real
hands; they are the constants at the top of `Interaction/HoverOpen.cs`.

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

Live's Remote Script hasn't changed.

### 2. Unity

1. Switch to Unity and wait for it to compile. The Console should have no red errors.
2. Open the `LiveVR Perform` scene. There is nothing to add: **LiveVR App** now has
   **Show Dock** and **Compact Mixer** ticked.
3. **File > Build Profiles > Build And Run**.

### 3. In the headset

Your panels come back where you left them. **Hold a left pinch for 1.5 s**, away from the
panels, to see the new layout.

1. The mixer shows only names, faders and meters. Hold a hand over it: it opens, and the
   faders stay where they were.
2. Take your hand away: it closes after a moment. Sweep a hand across it: it stays compact.
3. Reach straight for a fader on the compact mixer and drag it. The mixer opens around your
   finger and stays open while you hold the fader, even if your hand drifts off.
4. With the mixer open, press where it covers the macros panel: only the mixer reacts.
5. Press **Pin**, take your hand away: it stays open. Press **Pinned**: it closes after a moment.
6. Press each dock icon twice: the panel goes and comes back in the same place.
7. Hide the mixer, quit the app and open it again: it is still hidden. Bring it back.
8. Hide a panel, recenter, then bring it back: it takes its place in the new layout.
9. Move the dock by its handle, restart: it is where you put it.

Most useful to hear back: does the mixer **open when you want it to**, does it ever open or
close **when you don't**, and is 0.8 s before it closes too short or too long?
