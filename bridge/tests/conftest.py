import sys
from pathlib import Path

# Make livevr_bridge importable when pytest runs from the repo root.
sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
