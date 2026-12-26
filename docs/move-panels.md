# Moving, tilting and turning panels

Every panel, and the dock, has the same bar below its near edge. It works the same on all of them.

| You do | What happens |
| --- | --- |
| Pinch the bar with **one hand** and move | The panel follows, keeps facing you as you carry it round you, and **tilts to suit its height**. |
| Keep holding, and pinch the bar with the **other hand** too | Two hands **turn** the panel left or right, like a steering wheel lying flat. They can carry it at the same time. |
| Let go with one hand | The turn stays. The other hand carries on. |
| Let go with both | The place, tilt and turn are saved for this workspace. |

**Tilt.** It depends on how high the panel's middle is compared with your eyes:

| Height of the panel's middle | Tilt |
| --- | --- |
| 26 cm below your eyes or lower (where panels open) | leans back 50°, as when it opens |
| Eye level | upright |
| 26 cm above your eyes or higher | leans forward 30°, face down toward you |

In between it changes gradually. It changes only while you hold the bar, so a panel stays as you
left it when you nod or stand up. A panel whose tilt doesn't fit its height, such as one placed
before this version or one that opened above another, keeps its tilt until you move it, and is
corrected over the first 6 cm.

The panel turns about its bar, because the bar stays in your hand. So if you lift it straight up
from low down, its middle comes nearer to your face. Move your hand away from you a little as you lift.

**Turn.** The bar is 110 mm long, which is cramped for two hands. It opens to 320 mm while one hand
holds it and shows a grip with a turn arrow at each end. *Other hand here to turn* appears under the free
grip until you have turned a panel once. A panel turns 60° at most, and within 4° of
straight it faces you exactly. Recenter (on the [palm menu](palm-menu.md), or a left pinch, 1.5 s, away from the bars) also undoes the turn.

Settings are on each panel's **PanelPlacement** component while the app runs: *Tilt Degrees*
(first placement, and the tilt low down; 0 is flat), *Below Eyes*, *Forward Degrees* and *Above Eyes*.
The logic is in `Interaction/PanelCarry.cs`; `tools/carry-check` tests it with made-up hands.

## Test it on the Quest

1. Switch to Unity and wait for it to compile. The Console should have no red errors.
2. Pinch the clip launcher's bar and let go without moving: the panel must not move.
3. Lift the panel slowly from low to high. It should be upright at eye level and lean toward you above it.
4. Hold the bar with one hand. It opens, with a grip at each end. Pinch the free grip: the panel must not jump.
5. Turn it left and right with both hands, then back to straight.
6. Turn it, let go with one hand, and carry it on: the turn stays. Try letting go with either hand first.
7. Quit the app and start it again: place, tilt and turn are as you left them.
8. Hold a panel with the right hand and pinch the bar with the left for more than 1.5 s: the other panels must not recenter.

Most useful to hear back: does a panel come **too close to your face** on the way up, does it
**shake or let go** while two hands turn it, and are 50° and 30° the right angles?
