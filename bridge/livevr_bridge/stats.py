"""Small latency statistics helpers (no numpy, so the bridge has one dependency)."""

from __future__ import annotations

import math
from collections.abc import Sequence


def percentile(values: Sequence[float], p: float) -> float:
    """Percentile with linear interpolation between closest ranks (same as numpy's default)."""
    if not values:
        return math.nan
    s = sorted(values)
    if len(s) == 1:
        return float(s[0])
    k = (len(s) - 1) * p / 100.0
    lo = math.floor(k)
    hi = math.ceil(k)
    if lo == hi:
        return float(s[lo])
    return s[lo] + (s[hi] - s[lo]) * (k - lo)


def summarize(values_ms: Sequence[float]) -> dict[str, float]:
    return {
        "n": len(values_ms),
        "median": percentile(values_ms, 50),
        "p95": percentile(values_ms, 95),
        "min": min(values_ms) if values_ms else math.nan,
        "max": max(values_ms) if values_ms else math.nan,
    }


# Phase 0 exit gate and NFR-1 from the spec.
GATE_MEDIAN_MS = 20.0
GATE_P95_MS = 35.0


def verdict(summary: dict[str, float]) -> str:
    if not summary["n"]:
        return "no data"
    ok_med = summary["median"] < GATE_MEDIAN_MS
    ok_p95 = summary["p95"] < GATE_P95_MS
    if ok_med and ok_p95:
        return "PASS (median < 20 ms, p95 < 35 ms)"
    parts = []
    if not ok_med:
        parts.append(f"median {summary['median']:.1f} ms >= 20")
    if not ok_p95:
        parts.append(f"p95 {summary['p95']:.1f} ms >= 35")
    return "FAIL (" + ", ".join(parts) + ")"
