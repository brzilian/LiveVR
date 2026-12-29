#!/usr/bin/env python3
"""Talk to the LiveVR Remote Script without the headset.

Registers as the headset, prints every state message Live sends, and measures
the control round trip with pings (bounded by Live's ~100 ms display tick).

    python3 tools/osc_probe.py                     # Live on this Mac
    python3 tools/osc_probe.py --fire 0 0

Run it on the Mac that runs Live: there it can pair itself.
"""

from __future__ import annotations

import argparse
import socket
import sys
import time
from pathlib import Path

REPO = Path(__file__).resolve().parent.parent
# The LiveVR script package lives in remote_script/ in the repo. If that folder was
# moved (not copied) into Live's Remote Scripts folder, use the installed copy.
for candidate in (REPO / "remote_script",
                  Path.home() / "Music" / "Ableton" / "User Library" / "Remote Scripts"):
    if (candidate / "LiveVR" / "osc.py").exists():
        sys.path.insert(0, str(candidate))
        break
else:
    raise SystemExit("Can't find the LiveVR script folder in remote_script/ or in Live's "
                     "User Library/Remote Scripts. Re-download the repo or copy it back.")
sys.path.insert(0, str(REPO / "bridge"))

from LiveVR import osc  # noqa: E402
from LiveVR.state import STATE_NAMES  # noqa: E402
from livevr_bridge.pairing import PairingStore  # noqa: E402
from livevr_bridge.stats import summarize  # noqa: E402


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--host", default="127.0.0.1")
    ap.add_argument("--key", help="a paired device's key, if Live runs on another Mac (default: pair this Mac's test tools)")
    ap.add_argument("--port", type=int, default=9010)
    ap.add_argument("--reply-port", type=int, default=9011)
    ap.add_argument("--fire", nargs=2, type=int, metavar=("COL", "ROW"), help="launch this clip after connecting")
    ap.add_argument("--seconds", type=float, default=10.0, help="how long to listen")
    ap.add_argument("--size", type=int, default=8, help="session ring width and height (the panel uses 8)")
    ap.add_argument("--progress", action="store_true", help="also print playing clips' loop progress and the song position")
    ap.add_argument("--meters", action="store_true", help="also print the output meters")
    ap.add_argument("--device", action="store_true", help="also print the selected device, as the device panel gets it")
    args = ap.parse_args()

    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.bind(("0.0.0.0", args.reply_port))
    sock.settimeout(0.05)
    dest = (args.host, args.port)
    key = args.key or PairingStore().key_for("Test tools on this Mac").hex()
    sock.sendto(osc.encode("/livevr/hello", args.reply_port, args.size, args.size, key), dest)
    if args.device:
        sock.sendto(osc.encode("/livevr/device/show", 1), dest)
    if args.fire:
        sock.sendto(osc.encode("/livevr/clip/fire", *args.fire), dest)

    sent: dict[int, float] = {}
    rtts: list[float] = []
    seq = 0
    end = time.monotonic() + args.seconds
    next_ping = time.monotonic()
    got_any = False
    shown: dict[tuple, list] = {}  # these come again every second; print only changes
    while time.monotonic() < end:
        if time.monotonic() >= next_ping:
            seq += 1
            sent[seq] = time.perf_counter()
            sock.sendto(osc.encode("/livevr/ping", seq), dest)
            next_ping += 0.25
        try:
            data, _ = sock.recvfrom(2048)
        except socket.timeout:
            continue
        got_any = True
        address, a = osc.decode(data)
        if address == "/livevr/pong":
            if a[0] in sent:
                rtts.append((time.perf_counter() - sent.pop(a[0])) * 1000)
        elif address == "/livevr/clip":
            print(f"clip  col {a[0]} row {a[1]}: {STATE_NAMES[a[2]]:9s} {a[3]!r} color #{a[4] & 0xFFFFFF:06X}" if a[4] >= 0
                  else f"clip  col {a[0]} row {a[1]}: {STATE_NAMES[a[2]]}")
        elif address == "/livevr/clip/progress":
            if args.progress:
                print(f"progress col {a[0]} row {a[1]}: {a[2]:.2f} of {a[3]:g} beats")
        elif address in ("/livevr/meters", "/livevr/returns/meters"):
            if args.meters:
                print(address[len("/livevr/"):], " ".join("  - " if v < 0 else f"{v:.2f}" for v in a))
        elif address == "/livevr/position":
            if args.progress:
                print("position", ".".join(str(v) for v in a))
        elif address in ("/livevr/rack", "/livevr/macro", "/livevr/tempo", "/livevr/playing", "/livevr/transport"):
            key = (address, a[1] if address == "/livevr/macro" else 0)
            if shown.get(key) != a:
                shown[key] = a
                print(address, a)
        elif address in ("/livevr/returns", "/livevr/return", "/livevr/sends"):
            key = (address, 0 if address == "/livevr/returns" else a[0])
            if shown.get(key) != a:
                shown[key] = a
                print(address, a)
        elif address.startswith("/livevr/device/"):
            what = address.rsplit("/", 1)[1]
            key = (address, a[{"chip": 1, "sets": 1, "control": 2}[what]] if what in ("chip", "sets", "control") else 0)
            if shown.get(key) != a:
                shown[key] = a
                print(address, a)
        else:
            print(address, a)
    if not got_any:
        raise SystemExit("Nothing came back. Is LiveVR selected as a Control Surface in Live, and is UDP 9010 free?\n"
                         "Has Live been restarted since you copied the new LiveVR script?")
    s = summarize(rtts)
    print(f"\nControl round trip over {s['n']} pings: median {s['median']:.0f} ms, p95 {s['p95']:.0f} ms "
          f"(expect up to ~100 ms: Live's display tick)")


if __name__ == "__main__":
    main()
