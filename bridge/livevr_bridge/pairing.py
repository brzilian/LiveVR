"""Who may talk to this Mac: the paired headsets, and the code that pairs a new one.

The list is a small file that the LiveVR Remote Script inside Live reads too
(remote_script/LiveVR/pairing.py), so one pairing covers both. Keep the two in step.
"""

from __future__ import annotations

import hmac
import json
import os
import secrets
import time
from pathlib import Path

KEY_BYTES = 16
CODE_DIGITS = 6
TRIES = 5                # wrong codes before there is a new one
TRY_EVERY_S = 1.0        # after a wrong code; keeps a program from running through them all
CODE_LIFETIME_S = 600.0


def default_path() -> Path:
    return Path.home() / "Library" / "Application Support" / "LiveVR" / "paired.json"


class PairingStore:
    """The paired devices, and an id by which they know this bridge again."""

    def __init__(self, path: Path | None = None) -> None:
        self.path = path or default_path()
        self.bridge_id = ""
        self.devices: list[dict] = []
        self.load()
        if not self.bridge_id:
            self.bridge_id = secrets.token_hex(8)
            self.save()

    def load(self) -> None:
        try:
            data = json.loads(self.path.read_text("utf-8"))
        except FileNotFoundError:
            return
        except ValueError:
            # Unreadable: start over. Pairing again takes a minute; a crash here would be worse.
            return
        self.bridge_id = str(data.get("bridge_id", ""))
        self.devices = [d for d in data.get("devices", []) if isinstance(d, dict) and d.get("key")]

    def save(self) -> None:
        self.path.parent.mkdir(parents=True, exist_ok=True)
        new = self.path.with_suffix(".new")
        # Only this user may read the keys. Swapped in whole, since Live may be reading it.
        with open(os.open(new, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600), "w", encoding="utf-8") as f:
            json.dump({"bridge_id": self.bridge_id, "devices": self.devices}, f, indent=1)
        os.replace(new, self.path)

    def add(self, name: str) -> bytes:
        self.load()  # a test tool may have added itself meanwhile
        key = secrets.token_bytes(KEY_BYTES)
        self.devices.append({"name": name, "key": key.hex(), "paired": time.strftime("%Y-%m-%d %H:%M")})
        self.save()
        return key

    def find(self, key: bytes) -> str | None:
        """The name of the device with this key, or None. Reads the file again if it doesn't know it."""
        for fresh in (False, True):
            if fresh:
                self.load()
            for d in self.devices:
                if hmac.compare_digest(str(d["key"]), key.hex()):
                    return str(d.get("name") or "Headset")
        return None

    def key_for(self, name: str) -> bytes:
        """This Mac's own test tools: they can write the file, so they need no code."""
        for d in self.devices:
            if d.get("name") == name:
                return bytes.fromhex(d["key"])
        return self.add(name)

    def forget_all(self) -> int:
        n, self.devices = len(self.devices), []
        self.save()
        return n


class PairingCode:
    """The code on show, if any. Wrong tries wear it out."""

    def __init__(self, clock=time.monotonic) -> None:
        self._clock = clock
        self.code = ""
        self._left = 0
        self._born = 0.0
        self._not_before = 0.0

    @property
    def active(self) -> bool:
        return bool(self.code) and self._clock() - self._born < CODE_LIFETIME_S

    def make(self) -> str:
        self.code = "".join(str(secrets.randbelow(10)) for _ in range(CODE_DIGITS))
        self._left = TRIES
        self._born = self._clock()
        return self.code

    def clear(self) -> None:
        self.code = ""

    def attempt(self, digits: str) -> str | None:
        """'ok', 'wrong', 'new' (wrong, and there is a new code), or None: too soon, not looked at."""
        if not self.active:
            self.make()
            return "new"
        if self._clock() < self._not_before:
            return None
        if hmac.compare_digest(digits.encode(), self.code.encode()):
            self.clear()
            return "ok"
        self._not_before = self._clock() + TRY_EVERY_S
        self._left -= 1
        if self._left > 0:
            return "wrong"
        self.make()
        return "new"
