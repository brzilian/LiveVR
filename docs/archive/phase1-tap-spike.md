# Phase 1 spike: faster taps, fewer misses

> Kept as written in December 2026. For current setup steps, see [the latency test rig](../latency-rig.md).

Phase 0 left two problems (see [the latency plan](phase0-latency-plan.md#results)):

- **About 115 ms from finger to sound** (Test 3). Press depth 0 didn't change it, so
  about 106 ms of it is hand tracking: the app sees the fingertip late.
- **About 11% of fast taps missed** (Test 4: 7 of 64 eighth notes at 120 BPM).

This spike attacks both, and everything is tunable in the Inspector.

## What changed

| Change | Where | What it does |
| --- | --- | --- |
| **Early firing from fingertip speed** | `TapDetector.cs` (`TapTracker`), used by `PokeTarget` | While the fingertip is within 20 mm of a pad and moving down, the app extrapolates where it will be 40 ms from now (plus however stale the latest hand sample already is). If that point is at the press depth, the note fires now. |
| **Re-arm from the lowest point** | same | After a hit, the next tap counts once the fingertip rises 5 mm from the lowest point it reached. Before, it had to come back above the pad surface. Tracking smooths fast taps, so the tracked finger often never got back up, and the next tap was lost. |
| **No double hits from jitter** | same | 5 mm of travel both ways, plus at least 60 ms between hits from one finger (16th notes at 120 BPM are 125 ms apart). |
| **Fast Motion Mode** (high-frequency hand tracking) | `IsdkHandFingertips.cs` | Asks the Quest for about 60 Hz hand tracking instead of 30, with `OVRPlugin.RequestFastMotionMode`. It is only a hint; the project setting below makes it stick. |
| **90 Hz display** | same | Requests a 90 Hz refresh (Quest 3 runs 72 by default), so the app checks the hands more often. |
| **Readout** | `LatencyHud.cs` | New lines: hand data rate (`data NN Hz`), what the Quest answered to the two requests, and counts of hits, early hits and "early but shallow" hits (fired early, but the fingertip then stayed 8 mm or more above the pad: probably a note you didn't mean). |

Clip tiles stay on contact-only firing: a wrong clip launch is worse than a late one.

### The settings (SpikeRig, in the Inspector)

| Setting | Default | Turn it up | Turn it down |
| --- | --- | --- | --- |
| Predict Early | on | | off = Phase 1 re-arm only, for comparing |
| Lead Time Ms | 65 | earlier notes, more false ones when a finger stops just above a pad | later notes, fewer false ones |
| Min Speed | 0.1 m/s | only fast strokes fire early | slow, gentle presses also fire early |
| Predict Window Mm | 20 | prediction starts higher above the pad | prediction only near the surface |
| Rearm Mm | 5 | safer against jitter double hits | catches smaller, faster taps |
| Retrigger Ms | 60 | | |
| Fast Motion Mode | on | | |
| Display Refresh Hz | 90 | 120 is allowed on Quest 3 (more battery) | 0 = leave it alone |

The tap settings apply while the app runs, so with Quest Link you can tune them live
in the Editor. Hand tracking settings apply at start.

## What the simulator says

`tools/tap-sim` runs the real `TapTracker` against made-up finger motion seen through a
delayed, smoothed, noisy hand tracker, calibrated so that contact firing lands near
Test 3's number. Run it with `dotnet run --project tools/tap-sim`. It is a model, not
the headset: trust the comparisons more than the absolute numbers.

| Hand tracking | Detector | 8ths, 3 cm lift | 16ths, 1 cm lift | False notes when a fast finger stops 10 mm above a pad |
| --- | --- | --- | --- | --- |
| 30 Hz | Phase 0 | 122 ms, 5% missed | 112 ms, 12% missed | 0% |
| 30 Hz | **this spike** | **72 ms, 0% missed** | **90 ms, 0% missed** | 27% |
| 60 Hz | Phase 0 | 99 ms, 0% missed | 99 ms, 0% missed | 0% |
| 60 Hz | **this spike** | **55 ms, 0% missed** | **74 ms, 0.3% missed** | 52% |

The cost is the last column: a finger that swoops down fast and stops about a
centimeter above a pad can still fire, because with ~100 ms of tracking lag that looks
exactly like a tap until it's too late. Stopping 2 cm above didn't fire in the model.
If it happens a lot in practice, lower **Lead Time Ms** (20 ms gave 0 to 1% false notes
and still cut 20 to 35 ms).

## Turn on high-frequency hand tracking in the project (once)

1. In the Hierarchy, select the camera rig (the **Camera Rig** building block or
   **OVRCameraRig**) and find its **OVR Manager** component.
2. Under **Quest Features** (General tab), set **Hand Tracking Frequency** to **High**.
   (Meta's docs say High and Max behave the same.)
3. Save the scene.

Meta notes that Fast Motion Mode can add a little jitter and tracks worse in dim
light, because the cameras use shorter exposures. Keep the room lit for the tests.

**A/B without rebuilding:** on the headset, **Settings > System > Advanced > Developer**,
turn on **Enable custom setting**, then set **Hand Tracking Frequency Override** to
**High** (forces it on), **Low** (forces it off) or **None** (the app decides). The
readout's `data NN Hz` should move between about 30 and about 60. If it shows the
display rate (72 or 90) instead, the SDK is interpolating poses every frame; the
setting still works, the readout just can't see it.

## Retest

### 1. Update the scripts (Mac, zsh)

After the pull request is merged, on GitHub open the repo and choose
**Code > Download ZIP**. Then in Terminal, with your Unity project's folder in place
of the example path:

```zsh
cd ~/Downloads
rm -rf LiveVR-main && unzip -q LiveVR-main.zip
UNITY_PROJECT=~/Unity/LiveVRQuest   # change to your project folder
cp -R LiveVR-main/unity/Assets/LiveVR/ "$UNITY_PROJECT/Assets/LiveVR/"
```

`cp -R` overwrites the scripts but keeps Unity's `.meta` files, so the SpikeRig
component in your scene stays connected. (If the ZIP unzipped to a different folder
name, use that name.)

### 2. Build

1. Switch to Unity and wait for it to compile. The Console should have no red errors.
2. Select **LiveVR** and check SpikeRig: **Press Depth Mm** 0 for the desk tests,
   and the new **Tap detection** and **Hand tracking** sections at their defaults.
3. Set **Hand Tracking Frequency** to **High** (above), save the scene.
4. **File > Build Profiles > Build And Run**.
5. In the headset, check the readout: `data` near 60 Hz, a line starting
   `Fast motion request: Success`, and `display 90 Hz`.

### 3. Test 3 again (finger to sound)

Same as [Test 3](phase0-latency-plan.md#test-3-acoustic-end-to-end-includes-hand-tracking-10-minutes):
pads on the desk with the left-hand pinch, phone recording, 20 to 30 firm taps about
once a second, measure knock to sound in Audacity. Note the readout's `Hits`, `early`
and `early but shallow` counts afterwards.

Expect the median to drop from 115 ms. The model says around 70 ms at 30 Hz and 55 ms at
60 Hz, but the real number is what we need. If the sound now comes **before** the
knock on some taps, lead time is too long; that's useful to know too.

### 4. Test 4 again (fast taps)

Same as [Test 4](phase0-latency-plan.md#test-4-fast-taps-and-misses-nfr-4-5-minutes):
Live at 120 BPM, metronome on, record 8 bars of eighth notes (64 taps), count notes.
If eighths are clean, repeat with sixteenths (128 taps in 8 bars). Count extra notes as
well as missing ones.

### 5. Optional: split the gains

To see how much came from prediction and how much from Fast Motion Mode, repeat
Test 3 with the headset's **Hand Tracking Frequency Override** set to **Low** (no
rebuild), and once with **Predict Early** unticked (rebuild).

### What to send back

Test 3 median and range, Test 4 missed and extra notes (eighths, and sixteenths if
run), the readout's `data` rate and `Hits / early / early but shallow` counts, and
whether any notes felt like they fired without a tap.

## Results

Test 3 recordings were measured by script, not by ear. The knock is the loud,
low-frequency burst. Live's sound is found at 3 to 12 kHz, where the knock is quiet:
"start" is where it first rises clearly, and "loudest" is its main peak. The Phase 0
result (115 ms) was taken on Live's main bump, so compare it with "loudest".

| Run | Taps | Live's sound, loudest | Live's sound, start | Missed (Test 4) |
| --- | --- | --- | --- | --- |
| Phase 0, press depth 0 | 32 | 115 ms median (94 to 171) | not measured | 7 of 64 |
| Phase 1, Lead Time 40 ms | 28 | 125 ms median, p95 145 | 92 ms median, p95 126 | **0 of 64** |
| Phase 1, Lead Time 65 ms | 45 | 109 ms median, p95 130 | 97 ms median, p95 112 | |

Missed taps are fixed. Latency barely moved: from 40 to 65 ms of lead, the loudest
point came 16 ms earlier, the start didn't move, and neither is clearly better than
Phase 0. The readout showed only 1 "early but shallow" hit at 65 ms. The simulator
predicted 55 to 70 ms, so on the headset the prediction gains much less than the model
says. Per-tap numbers: project files `journal/latency-test3-phase1-lead40-20261221.csv`
and `...-lead65-...csv`.

Readout: `Fast motion request: Success`. The display showed 72 Hz because the first
build read the rate back before the 90 Hz request took effect; `data 90 Hz` shows the
display really ran at 90. The readout now shows the rate live.

## Reading the "fired before tracked contact" line

Added after the Lead Time 65 run, so prediction can be tuned on the headset without a
recording. The readout line looks like:

`Fired before tracked contact  last 31.0  median 28.0 ms   n=24   finger speed at hit 0.42 m/s`

- **median ... ms**: for early hits, how long the note fired before the tracked
  fingertip reached the pad. This is the time prediction saves; the rest of the delay is
  hand tracking itself. The simulator expects about 30 to 55 ms at Lead Time 40.
- **n**: early hits that later reached the pad in tracking. If it stays far below the
  `early` count on the line above, the tracked finger often stops above the pad (tipRadius or
  pad height off by a few mm), so contact firing alone would miss those taps.
- **finger speed at hit**: tracked downward speed when the note fired. Real desk taps are
  about 0.5 to 1 m/s. If this reads far lower, tracking smooths the stroke, and longer lead
  time can't help much; that would point at the hand data itself.

How to use it: tap 20 times, read the line, change **Lead Time Ms** (it applies while
playing, so no rebuild is needed when using Quest Link), and repeat. Keep "early but shallow"
near 0.

### Readout runs (2026-12-21)

| Lead Time | Predict Window | Fired before tracked contact (median) | Finger speed at hit |
| --- | --- | --- | --- |
| 65 ms | 20 mm | 22 ms (n=24) | 0.57 m/s |
| 65 ms | 40 mm | 22 ms (n=21) | 0.85 m/s |

Doubling the window changed nothing, so the window isn't the limit. The tracked finger
seems to speed up only in the last two or three frames before contact, so there is
little to predict from. Prediction saves about 20 ms.

## Decision (2026-12-21)

Sergio chose to accept the current latency and move on to Phase 1 features. Kept:
early firing with **Lead Time 65 ms** (now the default) and the re-arm fix that ended missed
taps. Finger to sound stays near 105 to 110 ms. Not tried yet, for when latency comes back:
reading the unfiltered hand (the app may pick a smoothed or poke-adjusted Interaction SDK hand)
and reading fingertips in LateUpdate (up to one frame, 11 ms).
