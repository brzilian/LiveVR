"""The bridge, the Remote Script and the changelog carry one version number."""

import re
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]


def find(path: str, pattern: str) -> str:
    return re.search(pattern, (REPO / path).read_text(encoding="utf-8"), re.M).group(1)


def test_one_version_number():
    version = find("bridge/livevr_bridge/__init__.py", r'^__version__ = "(.+)"')
    assert find("bridge/pyproject.toml", r'^version = "(.+)"') == version
    assert find("remote_script/LiveVR/__init__.py", r'^__version__ = "(.+)"') == version
    assert find("CHANGELOG.md", r"^## (\d\S+)") == version
