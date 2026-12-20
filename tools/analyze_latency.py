#!/usr/bin/env python3
"""Summarize a bridge latency CSV (bridge/logs/latency-*.csv) against the Phase 0 gate.

    python3 tools/analyze_latency.py                      # newest log in bridge/logs
    python3 tools/analyze_latency.py bridge/logs/latency-20261220-210000.csv [--live-ms 6.3]

--live-ms adds Live's own MIDI-to-sound latency (the "Overall Latency" shown in
Live's Audio preferences) to estimate the full tap-to-sound time.
"""

from __future__ import annotations

import argparse
import csv
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "bridge"))

from livevr_bridge.stats import percentile, summarize, verdict  # noqa: E402


def histogram(values: list[float], width: int = 40, bin_ms: float = 2.0) -> str:
    if not values:
        return ""
    top = max(values)
    bins = [0] * (int(top // bin_ms) + 1)
    for v in values:
        bins[max(0, int(v // bin_ms))] += 1
    peak = max(bins)
    lines = []
    for i, c in enumerate(bins):
        if c:
            lines.append(f"{i * bin_ms:5.0f}-{(i + 1) * bin_ms:<4.0f} ms | {'#' * max(1, round(c / peak * width))} {c}")
    return "\n".join(lines)


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("csv", type=Path, nargs="*", help="CSV file(s); default: the newest in bridge/logs")
    ap.add_argument("--live-ms", type=float, default=0.0, help="Live's overall output latency in ms")
    args = ap.parse_args()

    if not args.csv:
        log_dir = Path(__file__).resolve().parent.parent / "bridge" / "logs"
        logs = sorted(log_dir.glob("latency-*.csv"))
        if not logs:
            raise SystemExit(f"No latency logs in {log_dir}. The bridge writes one per run, once the "
                             "first note arrives; it prints the file's path when you stop it.")
        args.csv = [logs[-1]]
        print(f"Using {logs[-1]}")

    press, bridge = [], []
    for path in args.csv:
        with open(path, newline="") as f:
            for row in csv.DictReader(f):
                if row["velocity"] == "0" or not row["press_to_midi_ms"]:
                    continue
                press.append(float(row["press_to_midi_ms"]))
                bridge.append(float(row["bridge_ms"]))

    s = summarize(press)
    if not s["n"]:
        raise SystemExit("No timed note-ons in the file(s).")
    b = summarize(bridge)
    print(f"Note-ons: {s['n']}")
    print(f"Press -> MIDI out:  median {s['median']:.1f}  p95 {s['p95']:.1f}  p99 {percentile(press, 99):.1f}  "
          f"min {s['min']:.1f}  max {s['max']:.1f} ms")
    print(f"Inside the bridge:  median {b['median']:.2f}  p95 {b['p95']:.2f} ms")
    print(f"Phase 0 gate (press -> MIDI): {verdict(s)}")
    if args.live_ms:
        est = [v + args.live_ms for v in press]
        e = summarize(est)
        print(f"Estimated press -> sound (+{args.live_ms:.1f} ms Live): median {e['median']:.1f}  p95 {e['p95']:.1f} ms")
    print("\n" + histogram(press))


if __name__ == "__main__":
    main()
