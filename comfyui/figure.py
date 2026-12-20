"""Where the figure is in a picture, to find what See-through left out of every part (a veil, a cloak).

Uses the subject mask that macOS has built in, through a small Swift program that is compiled once.
"""
import functools
import os
import shutil
import subprocess
import sys
import tempfile

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.realpath(__file__))


@functools.lru_cache(None)
def _tool():
    source, tool = os.path.join(HERE, "figure.swift"), os.path.join(HERE, "figure")
    if sys.platform != "darwin":
        return None
    if not os.path.isfile(tool) or os.path.getmtime(tool) < os.path.getmtime(source):
        if not shutil.which("swiftc") or subprocess.run(["swiftc", "-O", source, "-o", tool], capture_output=True).returncode:
            return None
    return tool


def mask(image):
    """image: HxWx3 float 0..1. Returns HxW float 0..1, or None where there is no way to tell."""
    if not _tool():
        return None
    with tempfile.TemporaryDirectory() as folder:
        a, b = os.path.join(folder, "a.png"), os.path.join(folder, "b.png")
        Image.fromarray(np.rint(np.clip(image, 0, 1) * 255).astype(np.uint8)).save(a)
        if subprocess.run([_tool(), a, b], capture_output=True).returncode:
            return None
        out = np.asarray(Image.open(b).convert("L").resize((image.shape[1], image.shape[0])), np.float32) / 255
    return out if 0.02 < (out > 0.5).mean() < 0.95 else None
