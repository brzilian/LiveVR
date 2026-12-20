"""Just enough OSC 1.0 for LiveVR: int32, float32 and string arguments, no bundles.

Pure Python with no dependencies, because Live's embedded Python cannot pip install.
The C# side is unity/Assets/LiveVR/Scripts/Net/Osc.cs.
"""

import struct


def _pad(b):
    return b + b"\0" * (4 - len(b) % 4)


def _osc_string(s):
    return _pad(s.encode("utf-8"))


def encode(address, *args):
    tags = ","
    payload = b""
    for a in args:
        if isinstance(a, bool):
            a = int(a)
        if isinstance(a, int):
            tags += "i"
            payload += struct.pack(">i", a)
        elif isinstance(a, float):
            tags += "f"
            payload += struct.pack(">f", a)
        elif isinstance(a, str):
            tags += "s"
            payload += _osc_string(a)
        else:
            raise TypeError("unsupported OSC argument %r" % (a,))
    return _osc_string(address) + _osc_string(tags) + payload


def _read_string(data, pos):
    end = data.index(b"\0", pos)
    s = data[pos:end].decode("utf-8", "replace")
    pos = end + 1
    pos += (-pos) % 4
    return s, pos


def decode(data):
    """Returns (address, [args]). Raises ValueError on malformed input."""
    try:
        address, pos = _read_string(data, 0)
        if not address.startswith("/"):
            raise ValueError("not an OSC message")
        if pos >= len(data):
            return address, []
        tags, pos = _read_string(data, pos)
        args = []
        for t in tags[1:]:
            if t == "i":
                args.append(struct.unpack_from(">i", data, pos)[0])
                pos += 4
            elif t == "f":
                args.append(struct.unpack_from(">f", data, pos)[0])
                pos += 4
            elif t == "s":
                s, pos = _read_string(data, pos)
                args.append(s)
            elif t in "TF":
                args.append(t == "T")
            else:
                raise ValueError("unsupported OSC type tag %r" % t)
        return address, args
    except (struct.error, IndexError) as exc:
        raise ValueError("truncated OSC message") from exc
