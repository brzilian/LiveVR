"""Headset-side clock offset estimate (NTP style), used by tools/fake_headset.py.

The Unity app does the same in ClockSync.cs. From one PING/PONG exchange:
    offset = ((t1 - t0) + (t2 - t3)) / 2      bridge clock minus headset clock
    rtt    = (t3 - t0) - (t2 - t1)
The sample with the smallest RTT in a recent window is trusted most, since its
error is at most rtt / 2.
"""

from __future__ import annotations

from collections import deque
from dataclasses import dataclass


@dataclass
class Sample:
    offset_us: float
    rtt_us: float


class ClockSync:
    def __init__(self, window: int = 25) -> None:
        self.samples: deque[Sample] = deque(maxlen=window)

    def add(self, t0: int, t1: int, t2: int, t3: int) -> Sample:
        s = Sample(offset_us=((t1 - t0) + (t2 - t3)) / 2.0, rtt_us=float((t3 - t0) - (t2 - t1)))
        self.samples.append(s)
        return s

    @property
    def valid(self) -> bool:
        return bool(self.samples)

    def best(self) -> Sample | None:
        return min(self.samples, key=lambda s: s.rtt_us) if self.samples else None

    @property
    def offset_us(self) -> int:
        b = self.best()
        return int(round(b.offset_us)) if b else 0
