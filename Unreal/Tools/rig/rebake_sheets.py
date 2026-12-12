"""Re-bakes every sprite sheet from the captures that are already on disk.

    python rebake_sheets.py [tan|white ...]

Useful when only the matte (not the captures) has to change.
"""
import json
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

from rig_anims import ANIMS, ORDER

OUT = r"D:\gem\LinePuppyDuo.Windows\src\LinePuppyDuo.Rendering\Assets\3d"
CAPTURES = os.path.join(HERE, "_captures")
JOB = os.path.join(HERE, "_bake_job.json")


def bake(char, state):
    frames = ANIMS[state]["frames"]
    pairs = []
    for i in range(frames):
        blue = os.path.join(CAPTURES, "%s_%s_%02d_blue.png" % (char, state, i))
        black = os.path.join(CAPTURES, "%s_%s_%02d_black.png" % (char, state, i))
        if not (os.path.exists(blue) and os.path.exists(black)):
            print("skip", char, state, "missing captures")
            return False
        pairs.append({"blue": blue, "black": black})

    job = {"pairs": pairs, "size": 192, "char_height_m": 0.928 if char == "tan" else 0.812,
           "char_height_px": 144, "ground_px": 8,
           "out": os.path.join(OUT, "%s_%s.png" % (char, state))}
    with open(JOB, "w", encoding="utf-8") as fh:
        json.dump(job, fh)
    subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass",
                    "-File", os.path.join(HERE, "bake_sprites.ps1"), "-Job", JOB],
                   check=True)
    print("baked", char, state)
    return True


def main():
    chars = sys.argv[1:] or ["tan", "white"]
    failed = []
    for char in chars:
        for state in ORDER:
            if not bake(char, state):
                failed.append("%s %s" % (char, state))
    if failed:
        print("!! failed:", ", ".join(failed))


if __name__ == "__main__":
    main()
