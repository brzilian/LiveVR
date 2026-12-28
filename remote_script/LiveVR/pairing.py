"""Which headsets may control Live: the ones paired with the bridge on this Mac.

The bridge writes the file (bridge/livevr_bridge/pairing.py); this only reads it. Keep the two in step.
"""

import hmac
import json
import os

PATH = os.path.join(os.path.expanduser("~"), "Library", "Application Support", "LiveVR", "paired.json")


def is_paired(key, path=None):
    """key: hex, as the headset sends it. Raises OSError or ValueError if the file can't be read."""
    if not key:
        return False
    try:
        with open(path or PATH, encoding="utf-8") as f:
            devices = json.load(f).get("devices", [])
    except FileNotFoundError:
        return False  # nothing was ever paired
    given = str(key).encode("utf-8")
    return any(hmac.compare_digest(str(d.get("key", "")).encode("utf-8"), given) for d in devices)
