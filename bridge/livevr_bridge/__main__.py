"""Run the bridge: python -m livevr_bridge [--port IAC] [--virtual] [--dry-run]."""

from __future__ import annotations

import argparse
import logging
import socket
from pathlib import Path

from . import __version__
from . import protocol as p
from .midi_out import DryRunSink, MidiSink, RtMidiSink
from .pairing import PairingStore
from .server import DEFAULT_LOG_DIR, Bridge, BridgeConfig


def local_ips() -> list[str]:
    ips: set[str] = set()
    try:
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as s:
            s.connect(("10.255.255.255", 1))  # no packet is sent; picks the outbound interface
            ips.add(s.getsockname()[0])
    except OSError:
        pass
    try:
        for info in socket.getaddrinfo(socket.gethostname(), None, socket.AF_INET):
            ips.add(info[4][0])
    except OSError:
        pass
    return sorted(ip for ip in ips if not ip.startswith("127."))


def main(argv: list[str] | None = None) -> None:
    ap = argparse.ArgumentParser(prog="livevr-bridge", description=__doc__)
    ap.add_argument("--port", default="IAC", help="MIDI output port name, or part of it (default: IAC)")
    ap.add_argument("--virtual", metavar="NAME", nargs="?", const="LiveVR Bridge",
                    help="create a virtual MIDI port instead of using the IAC bus")
    ap.add_argument("--dry-run", action="store_true", help="do not open any MIDI port; log only")
    ap.add_argument("--notes-port", type=int, default=p.DEFAULT_NOTES_PORT)
    ap.add_argument("--discovery-port", type=int, default=p.DEFAULT_DISCOVERY_PORT)
    ap.add_argument("--osc-port", type=int, default=p.DEFAULT_OSC_PORT,
                    help="port the Live Remote Script listens on; told to the headset")
    ap.add_argument("--log-dir", type=Path, default=DEFAULT_LOG_DIR,
                    help="where latency CSVs go (default: bridge/logs, wherever you run from)")
    ap.add_argument("--no-log", action="store_true", help="do not write a CSV")
    ap.add_argument("--forget", action="store_true",
                    help="unpair every headset, then stop. They need a new code after that")
    ap.add_argument("-v", "--verbose", action="store_true", help="print every note")
    args = ap.parse_args(argv)

    logging.basicConfig(level=logging.DEBUG if args.verbose else logging.INFO,
                        format="%(asctime)s %(message)s", datefmt="%H:%M:%S")
    log = logging.getLogger("livevr.bridge")

    if args.forget:
        log.info("Forgot %d paired device(s). Restart the bridge and Live, so that they let go of them.", PairingStore().forget_all())
        return

    sink: MidiSink
    if args.dry_run:
        sink = DryRunSink()
    else:
        sink = RtMidiSink(port_substring=args.port, virtual_name=args.virtual)

    cfg = BridgeConfig(notes_port=args.notes_port, discovery_port=args.discovery_port,
                       osc_port=args.osc_port, log_dir=None if args.no_log else args.log_dir)
    bridge = Bridge(cfg, sink)
    log.info("LiveVR bridge %s | MIDI out: %s", __version__, sink.name)
    log.info("Listening for notes on UDP %d, discovery on UDP %d. This Mac: %s",
             cfg.notes_port, cfg.discovery_port, ", ".join(local_ips()) or "unknown IP")
    if not bridge.store.devices:
        log.info("No headset is paired yet. Choose this Mac in the headset, and a code appears here.")
    log.info("Waiting for the headset. Ctrl+C to stop and print the summary.")
    try:
        bridge.serve()
    except KeyboardInterrupt:
        pass
    finally:
        log.info(bridge.summary_line())
        if bridge.csv_path:
            log.info("Latency log: %s", bridge.csv_path)
            log.info("Analyze it with: python3 tools/analyze_latency.py \"%s\"", bridge.csv_path)
        bridge.close()


if __name__ == "__main__":
    main()
