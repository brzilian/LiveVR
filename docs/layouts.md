# Saved layouts (Phase 3)

Keep up to three arrangements of your panels for Perform and three for Produce, and switch between
them with one press on the [palm menu](palm-menu.md).

```
              [ Perform   ] [ Produce      ] | [ (map)       ] [ (map)   ]
              [ Play live ] [ Build tracks ] | [ 1 Session   ] [ 2 Mixer ]
              [ Recenter  ] [ Settings     ] | [ + Save here ] [ Save    ]
   (palm)
```

The four buttons you know are where they were, next to your hand. When you press with your left hand,
the menu is on your right palm and the layouts are to the left of them.

## The buttons

| Button | What a press does |
| --- | --- |
| Dashed, with a plus: **3 Save here** | Saves what you see there, at once. |
| A map and a name: **1 Session** | Opens that layout. The panels glide there in 0.3 s. |
| Cyan | The layout you are in. |
| Cyan rim: **1 Changed** | You are in this layout and have moved, hidden or opened something since. The saved layout is still as it was; a press **goes back to it**. |
| **Save** | Asks where: the layouts say **Replace** or **Save here**. Press one to save what you see, or **Cancel**. Closing the menu cancels, too. |
| **Undo**, in place of Recenter, for 8 s | Shows only when a press made something go away that isn't saved: you left a changed arrangement, or replaced a layout. |

A layout never changes by itself, only when you save over it. It gets its name from the panel in front
of you (not from the transport bar or the dock). The map shows the panels as you see them, with
that one in white.

## What a layout keeps

| Kept | Not kept |
| --- | --- |
| Where each panel and the dock is, its tilt and its turn | Anything in Live |
| Which panels the dock hides | The [settings](palm-menu.md#the-settings) |
| Whether the mixer is pinned | The tracks and scenes in view |
| Whether the transport bar is open | The pads' mode, scale and velocities |

What you see when you quit is still remembered and comes back, saved as a layout or not.

## Another chair, another room

Layouts are kept from your **front**: where your head was and which way you looked at the last
**Recenter**. In a new spot, press Recenter, then the layout, and it opens around you there.

- Recenter itself still shows the standard layout, and then no layout is lit. It does not change the
  saved ones, and Undo takes it back.
- If you have never recentered, the app works out your front from the panels. It does so again when
  you save more than 75 cm from the last front.
- With another pad size, the pads keep their left edge, as when you change the setting.

The logic is in `Interaction/LayoutBook.cs`, checked by `tools/layout-check`; moving the panels is in
`Panels/PanelLayouts.cs`.

## Try it

Only the app has changed. The bridge and Live's Remote Script stay as they are.

### 1. Get the files (Mac, zsh)

After the pull request is merged, on GitHub open the repo and choose
**Code > Download ZIP**. Then in Terminal:

```zsh
cd ~/Downloads
rm -rf LiveVR-main && unzip -q LiveVR-main.zip
UNITY_PROJECT="/Volumes/1Tb/Unity Projects/livevrtest"
cp -R LiveVR-main/unity/Assets/LiveVR/ "$UNITY_PROJECT/Assets/LiveVR/"
```

### 2. Unity

1. Switch to Unity and wait for it to compile. The Console should have no red errors.
2. Open the `LiveVR Perform` scene. There is nothing to add.
3. Optional, without the headset: press Play, click the Game view, and press **M** to open the menu.
   Click its buttons with the mouse.
4. **File > Build Profiles > Build And Run**.

### 3. In the headset

1. Look straight ahead, open the palm menu and press **Recenter**, so that your front is exact.
2. Arrange the panels, then press the first empty button. It turns cyan and gets a map and a name.
3. Move the mixer to the middle, hide a panel with the dock, and press the second empty button.
4. Press **1**, then **2**: the panels go back and forth, and the dock follows.
5. Move a panel: the button says **Changed**. Press it: the panel goes back. Press **Undo**: it is
   where you had moved it.
6. Press **Save**, then the changed layout, which says **Replace**. It is cyan again.
7. Press **Produce**: it has three buttons of its own. Go back to **Perform**: yours are still there.
8. Turn your chair, press **Recenter**, then **1**: the layout opens around your new front.
9. Quit the app and open it again: the panels and the layouts are as you left them.

Most useful to hear back: is the wider menu **comfortable to reach and hold up**, are the maps
**clear enough** to tell layouts apart, and does a layout ever open **in the wrong place**?
