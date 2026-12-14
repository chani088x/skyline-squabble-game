"""Compares two runs of the same screenshot scenario, shot by shot (story 061).

For every picture found under the same name in both folders it writes a sheet to the output folder:
the before picture, the after picture, and their difference brightened eight times. It prints how
much of each picture changed, and, given the two runs' logs, each shot's draw counts side by side
(the "[dressing-metrics]" lines the city-dressing scenario writes).

It reports what it sees; it does not judge. Moving things and far grass still differ a little.

    python tools/compare_captures.py BEFORE_DIR AFTER_DIR OUT_DIR [--logs BEFORE_LOG AFTER_LOG]
"""

import argparse
import re
import sys
from pathlib import Path

import numpy as np
from PIL import Image

# A pixel counts as changed when a channel moved by more than this (of 255): past image noise.
CHANGED_ABOVE = 24
# How much the difference is brightened in the sheet, so small changes show.
DIFF_GAIN = 8
METRIC = re.compile(r"\[dressing-metrics\] (\S+) batches=(-?\d+) setpass=(-?\d+) draws=(-?\d+) triangles=(-?\d+)(?: city-renderers=(\d+) city-triangles=(\d+))?")


def metrics(log_path):
    found = {}
    if log_path is None:
        return found
    for line in Path(log_path).read_text(encoding="utf-8", errors="replace").splitlines():
        match = METRIC.search(line)
        if match:
            found[match.group(1)] = tuple(int(value) for value in match.groups()[1:] if value is not None)
    return found


def compare(before_path, after_path, out_path):
    before = np.asarray(Image.open(before_path).convert("RGB"), dtype=np.int16)
    after = np.asarray(Image.open(after_path).convert("RGB"), dtype=np.int16)
    if before.shape != after.shape:
        return None
    difference = np.abs(after - before)
    changed = (difference.max(axis=2) > CHANGED_ABOVE).mean() * 100.0
    mean = difference.mean()
    height, width, _ = before.shape
    sheet = Image.new("RGB", (width * 3, height))
    sheet.paste(Image.fromarray(before.astype(np.uint8)), (0, 0))
    sheet.paste(Image.fromarray(after.astype(np.uint8)), (width, 0))
    sheet.paste(Image.fromarray(np.clip(difference * DIFF_GAIN, 0, 255).astype(np.uint8)), (width * 2, 0))
    sheet.save(out_path)
    return changed, mean


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("before")
    parser.add_argument("after")
    parser.add_argument("out")
    parser.add_argument("--logs", nargs=2, metavar=("BEFORE_LOG", "AFTER_LOG"))
    arguments = parser.parse_args()

    before_dir, after_dir, out_dir = Path(arguments.before), Path(arguments.after), Path(arguments.out)
    out_dir.mkdir(parents=True, exist_ok=True)
    before_metrics = metrics(arguments.logs[0]) if arguments.logs else {}
    after_metrics = metrics(arguments.logs[1]) if arguments.logs else {}

    names = sorted(path.name for path in before_dir.glob("*.png") if (after_dir / path.name).exists())
    if not names:
        print("no pictures under the same name in both folders")
        return 1

    print(f"{'shot':28} {'changed %':>9} {'mean':>6}   batches  setpass  draws  triangles  [city renderers  city triangles] (before -> after)")
    for name in names:
        result = compare(before_dir / name, after_dir / name, out_dir / ("diff-" + name))
        shot = name[:-4]
        counts = ""
        if shot in before_metrics and shot in after_metrics:
            pairs = zip(before_metrics[shot], after_metrics[shot])
            counts = "  ".join(f"{b}->{a}" for b, a in pairs)
        if result is None:
            print(f"{shot:28} sizes differ")
            continue
        changed, mean = result
        print(f"{shot:28} {changed:9.2f} {mean:6.2f}   {counts}")

    only = sorted({path.name for path in before_dir.glob("*.png")} ^ {path.name for path in after_dir.glob("*.png")})
    if only:
        print("in one run only: " + ", ".join(only))
    return 0


if __name__ == "__main__":
    sys.exit(main())
