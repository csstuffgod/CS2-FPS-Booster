"""Offline cross-check of public CS2 data. See docs/FPS-RESEARCH.md for input URLs."""
import csv
import hashlib
import re
import statistics
import sys
from pathlib import Path

HASHES = {
    "lab-runs.csv": "4b9467298b5a5f0a4872335cb340b670df3880a65144131e2904f4901796a9aa",
    "convars.txt": "f0c05b28fe4cace1233a8d47bdac82a6a35f1027416471db975f77cdb6089be5",
    "commands.txt": "8688fb33c6f043c4356b78ccba00c09fea37bdd183493a5b01f488a1158594ab",
}


def load(name):
    data = (Path(sys.argv[1]) / name).read_bytes()
    if hashlib.sha256(data).hexdigest() != HASHES[name]:
        raise ValueError(f"Input mismatch: {name}")
    return data.decode("utf-8").splitlines()


def screen():
    exclude = re.compile(r"\b(gamedll|cheat|defensive|developmentonly|serverdll|hidden)\b", re.I)
    for name in ("convars.txt", "commands.txt"):
        rows = [s for s in load(name) if s and not s[0].isspace()]
        eligible = [s for s in rows if not exclude.search(s)]
        archive = sum(bool(re.search(r"\barchive\b", s)) for s in eligible)
        print(name, "headers", len(rows), "after flag filter", len(eligible), "archived", archive)


def compare():
    rows = list(csv.DictReader(load("lab-runs.csv")))
    series = {r["label"]: r for r in rows}
    if len(series) != len(rows):
        raise ValueError("Duplicate series")
    print(len(rows), "series,", sum(int(row["passes"]) for row in rows), "passes")
    print("Test | A -> B avg (delta) | A -> B slowest 1% (delta)")
    for label, left, right in [
        ("Shadows max to base", ["v-shadows-max"], ["base-pbo-1", "base-pbo-2"]),
        ("Particles low", ["base-pbo-3", "base-pbo-4"], ["v-particles-low"]),
        ("Textures low", ["base-pbo-2", "base-pbo-3"], ["v-texture-low"]),
        ("Shaders low", ["base-pbo-3", "base-pbo-4"], ["v-shader-low"]),
        ("AO off", ["base-pbo-3", "base-pbo-4"], ["v-ao-off"]),
        ("Reflex boost", ["base-pbo-2", "base-pbo-3"], ["v-reflex-boost"]),
        ("Priority high", ["base-pbo-4", "base-pbo-5"], ["p-priority-high"]),
        ("Game Mode off", ["base-pbo-5", "base-pbo-6"], ["o-gamemode-off"]),
        ("Game DVR off", ["base-pbo-5", "base-pbo-6"], ["o-gamedvr-off"]),
        ("High performance", ["base-pbo-5", "base-pbo-6"], ["o-plan-highperf"]),
        ("NVIDIA normal", ["base-pbo-6", "base-pbo-7"], ["n-power-normal"]),
        ("FSO off", ["fs-fso-on-1", "fs-fso-on-2"], ["fs-fso-off-1", "fs-fso-off-2"]),
        ("MSAA 2x to off", ["z-final-1", "z-final-2"], ["z-final-nomsaa"]),
        ("1440x1080 to 1280x960", ["q-1440-1", "q-1440-2"], ["q-1280-1", "q-1280-2"]),
    ]:
        values = []
        for metric in ("avg_fps", "low1_fps"):
            a, b = [statistics.mean(float(series[x][metric]) for x in group) for group in (left, right)]
            values.append(f"{a:.2f} -> {b:.2f} ({100 * (b / a - 1):+.2f}%)")
        print(" | ".join([label, *values]))


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Usage: python tools/research_cs2.py DIRECTORY")
    screen()
    compare()
