# Archive

Test plans and results from before the app was built, kept as they were written. Their setup steps
are out of date: use [the latency test rig](../latency-rig.md) to run the tests again.

| Document | Question | Answer |
| --- | --- | --- |
| [Phase 0 latency plan](phase0-latency-plan.md), 2026-12-20 | Does a tap reach Live fast enough? | From headset to Live, yes: 4.5 ms median, 17.9 ms p95 over 387 taps. From finger to sound it is about 115 ms, nearly all of it hand tracking. |
| [Phase 1 tap spike](phase1-tap-spike.md), 2026-12-21 | Can the app make up for hand tracking? | Missed fast taps went from 7 to 0 of 64. Finger to sound barely moved, to about 105 to 110 ms, which was accepted. |
