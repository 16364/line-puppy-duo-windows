"""Writes the sprite manifest the desktop pet reads.

    python make_sprite_manifest.py

The manifest lists every state of every character with the number of frames
and the length of one loop; the sheets themselves are the PNG files next to
it.  Missing sheets are reported - the pet simply keeps the flat artwork for
a state it has no sheet for.
"""
import json
import os
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from rig_anims import ANIMS, ORDER

ASSETS = r"D:\gem\LinePuppyDuo.Windows\src\LinePuppyDuo.Rendering\Assets\3d"
MANIFEST = os.path.join(ASSETS, "sprites.json")

# the character of the desktop pet -> the file prefix of its sheets
CHARACTERS = {
    "Maltese": "white",
    "GoldenRetriever": "tan",
}


def main():
    os.makedirs(ASSETS, exist_ok=True)
    manifest = {
        "frameSize": 192,
        "characterHeightPx": 144,
        "groundPx": 8,
        "characters": {},
    }
    missing = []
    for character, prefix in CHARACTERS.items():
        states = {}
        for state in ORDER:
            anim = ANIMS[state]
            file = "%s_%s.png" % (prefix, state)
            states[state] = {
                "file": file,
                "frames": anim["frames"],
                "loop": anim["loop"],
            }
            if not os.path.exists(os.path.join(ASSETS, file)):
                missing.append(file)
        manifest["characters"][character] = {"states": states}

    with open(MANIFEST, "w", encoding="utf-8") as fh:
        json.dump(manifest, fh, indent=2, ensure_ascii=False)

    total = sum(ANIMS[s]["frames"] for s in ORDER)
    print("wrote", MANIFEST)
    print("frames per character:", total, " sheets:", len(CHARACTERS) * len(ORDER))
    if missing:
        print("missing sheets:", ", ".join(missing))
    else:
        print("all sheets present")


if __name__ == "__main__":
    main()
