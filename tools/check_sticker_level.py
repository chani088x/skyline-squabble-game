"""Checks that the sticker kit's pills stand level (story 059; the user, 2026-11-30: "수평으로 똑바로").

For each pill piece listed in skin.json, fits a line to its navy outline's top and to its bottom across the
straight part between the round ends, and reports how far each line climbs or drops from one end of that
part to the other. Fails (exit 1) when any line does so by more than the allowance. The hand-drawn wobble
along a line (a pixel or two) is not a lean and is not counted.
    python tools/check_sticker_level.py [FOLDER]      (default: Assets/Resources/UI/Sticker/)
"""
import json
import sys

import numpy as np
from PIL import Image

ALLOWANCE = 2.0  # pixels, end to end
SKIN = "Assets/Resources/UI/Sticker/skin.json"


def navy_of(image):
    data = np.array(image).astype(int)
    return (data[..., 0] < 100) & (data[..., 1] < 100) & (data[..., 2] < 150) & (data[..., 3] > 200)


def lean_of(image):
    """How far the outline's top and bottom lines climb or drop across the straight part, in pixels."""
    navy = navy_of(image)
    half = image.height // 2
    xs = [x for x in range(half, image.width - half) if navy[:, x].any()]
    if len(xs) < 8:
        return 0.0, 0.0
    tops = [np.where(navy[:, x])[0][0] for x in xs]
    bottoms = [np.where(navy[:, x])[0][-1] for x in xs]
    span = xs[-1] - xs[0]
    return np.polyfit(xs, tops, 1)[0] * span, np.polyfit(xs, bottoms, 1)[0] * span


def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else "Assets/Resources/UI/Sticker/"
    with open(SKIN, encoding="utf-8") as handle:
        pieces = [p["name"] for p in json.load(handle)["pieces"] if p["kind"] == "pill"]
    failed = 0
    for name in pieces:
        top, bottom = lean_of(Image.open(folder.rstrip("/") + "/" + name + ".png").convert("RGBA"))
        bad = abs(top) > ALLOWANCE or abs(bottom) > ALLOWANCE
        failed += bad
        print("%-13s top %+6.1fpx  bottom %+6.1fpx  %s" % (name, top, bottom, "OFF LEVEL" if bad else "level"))
    print("%d of %d pills off level (allowance %.1fpx end to end)" % (failed, len(pieces), ALLOWANCE))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
