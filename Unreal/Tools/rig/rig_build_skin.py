"""Compute + cache the skin of one character and render a part preview.

    python rig_build_skin.py <tan|white> [--preview out.png] [--views ...]
"""
import os
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from preview import render_sheet
from rig_common import Mesh
from rig_config import CHARACTERS
from rig_skin import bone_segments, compute_skin

OUT = r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\_out\rig"
SOURCES = {
    "tan": r"C:\Users\zjl\.minimax\v2\assets\2026\12\12\11-22-40-854-asset_20261212-112240-854_68c0b42ed30f_d03f131f-bear_hearts_model_98094336.glb",
    "white": r"C:\Users\zjl\.minimax\v2\assets\2026\12\07\20-42-34-094-asset_20261207-204234-094_594479fcee17_36b567ec-generated_model_01994240.glb",
}


def load_mesh(key):
    return Mesh(SOURCES[key], os.path.join(OUT, "%s_vcol.bin" % key))


def main():
    args = sys.argv[1:]
    key = args[0]
    cfg = CHARACTERS[key]
    mesh = load_mesh(key)
    skin = compute_skin(mesh, cfg)
    skin.save(OUT)
    if "--preview" in args:
        out = args[args.index("--preview") + 1]
        views = ("front", "side", "top", "q")
        if "--views" in args:
            views = tuple(args[args.index("--views") + 1].split(","))
        centre = (0.0, 0.45, 0.0)
        scale = 470.0
        if "--centre" in args:
            centre = tuple(float(v) for v in args[args.index("--centre") + 1].split(","))
        if "--scale" in args:
            scale = float(args[args.index("--scale") + 1])
        bones = bone_segments(cfg) if "--bones" in args else None
        cols = skin.weight_colors() if "--weights" in args else skin.part_colors()
        render_sheet(mesh.upos, mesh.unrm, cols, out, views, centre, scale, 420, bones,
                     cols_n=min(len(views), 2))
        print("wrote", out)


if __name__ == "__main__":
    main()
