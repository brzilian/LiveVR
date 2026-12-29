"""LiveVR Remote Script for Ableton Live 12.

Copy this LiveVR folder to ~/Music/Ableton/User Library/Remote Scripts/ and pick
"LiveVR" as a Control Surface in Live's Link, Tempo & MIDI settings.
"""

__version__ = "0.9.0"

try:
    from .surface import LiveVRSurface
except ImportError:  # imported outside Live, e.g. by the tests
    LiveVRSurface = None


def create_instance(c_instance):
    return LiveVRSurface(c_instance)
