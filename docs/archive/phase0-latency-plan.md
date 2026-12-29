# Phase 0 latency plan

> Kept as written in December 2026. For current setup steps, see [the latency test rig](../latency-rig.md).

**Question:** does a pad tap reach Live fast enough to play? The spec's Phase 0 exit
gate is a **median tap-to-Live latency under 20 ms**, and NFR-1 adds **p95 under 35 ms**,
on 5 GHz Wi-Fi.

## What "tap to Live" is made of

| # | Leg | How long, roughly | How it is measured here |
| --- | --- | --- | --- |
| A | Finger reaches the pad → the app detects the press | Hand tracking runs at the display rate and lags the real finger; expect 20 to 40 ms | Not instrumented. Only Test 3 (acoustic) sees it |
| B | Press detected → MIDI leaves the bridge for Live | Wi-Fi one way plus the bridge (about 0.05 ms); expect 3 to 10 ms on a good network | **Every note**, by clock-synced timestamps (below) |
| C | MIDI reaches Live → sound out | The IAC bus is under 1 ms; Live adds its buffer, shown as *Overall Latency* in Settings > Audio (about 5 to 10 ms at 128 samples) | Read off Live's settings |

**The gate number is leg B**, press detected to MIDI into Live, because it is the
part this architecture controls and the part Wi-Fi can ruin. Legs A and C are
reported next to it so the full picture is honest: A is the same for any hand-tracked
instrument on Quest, and C is the same as for any MIDI controller.

### How leg B is timed

1. The headset pings the bridge 5 times a second. Each ping carries the headset's
   send time; the bridge answers with its receive and send times. From the four
   timestamps the headset estimates the offset between the two clocks, trusting the
   ping with the shortest round trip (its error is at most half that round trip,
   usually under 2 ms; the readout shows it as `clock +/-`).
2. On a press, the headset stamps the note with the press time and the current
   offset, and sends it.
3. The bridge sends the MIDI, stamps the time right after, and logs
   `press_to_midi_ms = MIDI time - (press time + offset)` to its CSV, and also sends an
   acknowledgment so the headset can show the same number live.

As a cross-check that needs no clock sync, the readout also shows the **note round
trip** (press to acknowledgment back in the headset). Leg B should be close to half of it.

## Tests

Run them in order and write the numbers into the results table below. Before each
headset test, start a fresh bridge run, so each test gets its own CSV log.

### Test 1. Bench check (Mac only, 2 minutes)

`python3 tools/fake_headset.py --taps 100` on the Mac. Expect well under 1 ms. This
proves the bridge, IAC bus and Live are set up and gives a floor for leg B.
Optional: run it from a second computer on Wi-Fi to see the network alone.

### Test 2. Instrumented taps from the headset (main gate test, 10 minutes)

1. Fresh bridge: `python -m livevr_bridge`.
2. In the headset, tap one pad steadily, about 4 times a second, for **200 taps**.
   Use different pads now and then.
3. Stop the bridge with Ctrl+C. Run
   `python3 tools/analyze_latency.py --live-ms <Overall Latency>` (it picks the newest log; the bridge also prints the log's path when you stop it).
4. Note the median, p95, max and the gate verdict, and the readout's `ping` and `clock +/-` values.

Repeat Test 2 under these conditions, one CSV each:

| Run | Condition | Why |
| --- | --- | --- |
| 2a | Mac on **Ethernet**, Quest on 5 GHz, near the router | Best case; one Wi-Fi hop |
| 2b | Mac on **Wi-Fi**, Quest on 5 GHz | Common setup; two Wi-Fi hops |
| 2c | As 2a, standing where you would play, across the room | Real-world distance |
| 2d | As 2a, with SpikeRig's BridgeClient **Ping Rate** raised to 50 | Tests whether keeping the Quest's Wi-Fi radio awake trims spikes (Wi-Fi power saving is a common cause of p95 spikes) |

### Test 3. Acoustic end to end (includes hand tracking, 10 minutes)

This is the only test that sees leg A, the real feel.

1. Load a short, sharp sound on pad 36 (a rimshot or click) and turn up the Mac's speakers.
2. Put your right index fingertip on a hard desk, then **pinch and hold with your left
   hand**: the pads jump to sit on the desk at your fingertip.
3. Put a phone on the desk between your hand and the Mac's speaker, recording audio
   (a voice memo is fine). Keep the speaker within about 1 m: sound takes 3 ms per meter.
4. Tap the pad firmly 20 times, about once a second, so your finger knocks the desk.
5. Open the recording in any editor that shows a waveform (Audacity is free). Each tap
   shows two spikes: the knock, then Live's sound. Measure 20 gaps.
6. Gap = A + B + C. Subtract the median B from Test 2 and C from Live's settings to estimate A.

Note: the knock happens when your finger hits the desk, which is a few millimeters
past the point where the pad fires (6 mm depth), so A comes out slightly low.

### Test 4. Fast taps and misses (NFR-4, 5 minutes)

1. Set Live to 120 BPM with the metronome on. Record-arm the drum track and start
   recording a new clip in Session view.
2. Tap one pad on every eighth note (4 taps a second) for 8 bars: 64 taps.
3. Count the notes in the recorded clip. Missed pokes = 64 - notes. Repeat at
   sixteenth notes (8 a second) if eighths are clean.

### Test 5. Control path (NFR-2, 2 minutes)

Read the readout's `control` value (OSC round trip to the Remote Script) and launch
a few clips. Expect 50 to 120 ms because Live only runs scripts on its display tick.
The spec allows 50 ms for state-to-light, so this mainly records the baseline for
Phase 1.

## Reading the result

- **Gate passes** (Test 2a or 2b median under 20 ms, p95 under 35 ms): the bridge
  architecture is confirmed. Move on to Phase 1.
- **Median passes but p95 fails:** usually Wi-Fi power saving or interference. Try
  run 2d, a less crowded channel, 6 GHz, or the Mac on Ethernet.
- **Median fails:** check the readout's `ping`. If ping is also high, the network is the
  problem, not the design. If ping is low but press-to-MIDI is high, something in the
  app delays the send; that is a bug to find in the spike.
- **Test 3 gap much larger than B + C** (A over about 40 ms): hand tracking lag
  dominates. Options for Phase 1: fire on fingertip speed (predict the crossing), a
  shallower press depth, or the Quest's high-frequency hand tracking mode.

## Results

Fill in one row per run. Wi-Fi band and router model help when comparing later.

| Run | Date | Network (band, router, Mac link) | Taps | Leg B median | Leg B p95 | Leg B max | Ping median | Gate |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 bench | | loopback | 100 | | | | | |
| 2 (first run) | 2026-12-20 | Quest on home Wi-Fi; band and Mac link not recorded | 387 | 4.5 ms | 17.9 ms | 33.3 ms | | **PASS** |
| 2a | | | 200 | | | | | |
| 2b | | | 200 | | | | | |
| 2c | | | 200 | | | | | |
| 2d | | | 200 | | | | | |

| Measure | Value |
| --- | --- |
| Live buffer size and Overall Latency (leg C) | Overall Latency 4.44 ms (buffer size not recorded) |
| Test 3: knock-to-sound gap (A + B + C) | Take 1 (2026-12-20): median 115 ms, range 105 to 121 ms, 16 taps. Take 2: not usable, Live's sound was too quiet under the knock's decay to pair reliably. Take 3 (2026-12-21, Press Depth Mm 0): median 115 ms, p95 138 ms, range 94 to 171 ms, 32 of 35 taps paired (3 knocks had no clear Live sound after them) |
| Estimated hand tracking and detection lag (leg A) | About 106 ms: 115 ms minus 4.5 ms (leg B) minus 4.4 ms (leg C) |
| Test 4: missed pokes at 4 taps/s and 8 taps/s | 7 of 64 at 4 taps/s (about 11%), assumed eighth notes; 8 taps/s not run |
| Test 5: control round trip median | |

**Verdict (first run, 2026-12-20):** the Phase 0 gate passes. Press to MIDI over 387
taps from the Quest: median 4.5 ms (gate: under 20), p95 17.9 ms (NFR-1: under 35),
p99 22.5 ms, max 33.3 ms. The bridge itself takes 0.05 ms median.

The times fall into two groups: most taps at 2 to 4 ms, and a second group at 12 to
16 ms (about a third of taps). That pattern often comes from the Wi-Fi radio's power
saving on the headset or the router. Run 2d (ping rate 50) tests that.

**Test 3 (2026-12-20):** knock to sound is about 115 ms (median of 16 taps, range 105
to 121 ms), so hand tracking and press detection (leg A) take about 106 ms
(115 - 4.5 ms network - 4.4 ms Live). The
network path is not the problem; leg A is, and it is far above the 20 to 40 ms
expected. Two causes to separate in Phase 1:

1. **The spike's press threshold (likely).** In desk mode the pad's surface sits at the
   desk, and a press needs the tracked fingertip to go 6 mm past it, into the desk.
   A real finger stops at the desk, so the press only fires once tracking catches up
   or overshoots. Firing at contact (press depth 0) or from fingertip speed should cut
   this. Retest Test 3 with **SpikeRig > Press Depth Mm** set to 0 (set it in the Editor, save the scene, rebuild).
2. **Hand tracking lag itself.** Try the Quest's high-frequency hand tracking and a
   90 or 120 Hz display rate, then retest.

**Retest with press depth 0 (2026-12-21):** knock to sound is unchanged at a 115 ms
median (32 taps). So the press threshold was not the cause: the ~106 ms is in hand
tracking itself, between the finger moving and the app seeing it. Cause 2 above is
what Phase 1 has to attack, and firing early from fingertip speed (predicting the
contact) is the most promising fix, since it doesn't wait for tracking to catch up.

**Test 4 (2026-12-21):** 7 missed pokes out of 64 taps (assumed the eighth-note run at
4 taps a second), so about 1 tap in 9 is lost. That is too many for drumming. Likely
causes are the press needing the fingertip to go past the release depth before the
next tap can arm, and hand tracking smoothing out short fast taps. Phase 1 should try
a velocity-based trigger and a shorter re-arm, then repeat this test.

**Next:** the Phase 1 spike that targets both problems, with retest steps, is in
[phase1-tap-spike.md](phase1-tap-spike.md).
