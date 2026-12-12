"""Render a skinned pose of one character for visual checks.

    python rig_preview_pose.py <tan|white> <out.png> [--pose NAME] [--anim NAME --t SECONDS]
                              [--views front,side,top,q] [--centre x,y,z] [--scale N]
                              [--colors texture|parts|weights] [--nobones]
"""
import os
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from preview import render_sheet
from rig_build_skin import OUT, load_mesh
from rig_config import CHARACTERS
from rig_pose import posed_bone_points, skin_matrices, skin_positions
from rig_skin import Skin

TEST_POSES = {
    "bind": {},
    "tpose": {
        "upperarm_L": (0, 0, 35), "upperarm_R": (0, 0, -35),
        "lowerarm_L": (0, 0, 25), "lowerarm_R": (0, 0, -25),
        "thigh_L": (-35, 0, 0), "thigh_R": (35, 0, 0),
        "calf_L": (40, 0, 0), "calf_R": (40, 0, 0),
        "head": (0, 35, 20), "spine_01": (15, 0, 0), "spine_02": (10, 0, 0),
        "tail_01": (0, 40, 0), "tail_02": (0, 40, 0), "tail_03": (0, 40, 0),
        "ear_L_01": (0, 0, 25), "ear_R_01": (0, 0, -25),
        "prop_L_01": (0, 0, 20), "prop_R_01": (0, 0, -20),
    },
    "bend": {
        "spine_01": (20, 0, 0), "spine_02": (20, 0, 0), "neck": (10, 0, 0), "head": (15, 0, 0),
        "upperarm_L": (-40, 0, 0), "upperarm_R": (-40, 0, 0),
        "thigh_L": (-30, 0, 0), "calf_L": (60, 0, 0), "foot_L": (-30, 0, 0),
        "pelvis.pos": (0, -0.02, 0),
    },
    "lean": {
        "pelvis": (0, 0, 12), "spine_01": (0, 0, 10), "spine_02": (0, 20, 10), "head": (0, 25, 15),
        "ear_L_01": (-25, 0, 0), "ear_R_01": (-25, 0, 0),
        "tail_01": (0, -40, 0), "tail_02": (0, -40, 0),
    },
}


def main():
    args = sys.argv[1:]
    key = args[0]
    out = args[1]
    cfg = CHARACTERS[key]
    mesh = load_mesh(key)
    skin = Skin.load(mesh, cfg, OUT)

    def opt(name, default=None):
        return args[args.index(name) + 1] if name in args else default

    pose = {}
    if opt("--pose"):
        pose = dict(TEST_POSES[opt("--pose")])
    elif opt("--anim"):
        import rig_anims
        anim = rig_anims.ANIMS[opt("--anim")]
        t = float(opt("--t", "0"))
        pose = anim["fn"](t % anim["loop"], cfg)
    if opt("--extra"):
        for item in opt("--extra").split(";"):
            if not item:
                continue
            name, vals = item.split("=")
            pose[name] = tuple(float(v) for v in vals.split(","))

    mats, world = skin_matrices(cfg, pose)
    pos = skin_positions(mesh.upos, skin.uj, skin.uw, mats)
    mode = opt("--colors", "texture")
    if mode == "parts":
        cols = skin.part_colors()
    elif mode == "weights":
        cols = skin.weight_colors()
    else:
        cols = mesh.ucol
    views = tuple(opt("--views", "front,side,top,q").split(","))
    centre = tuple(float(v) for v in opt("--centre", "0,0.45,0").split(","))
    scale = float(opt("--scale", "470"))
    bones = None if "--nobones" in args else posed_bone_points(cfg, world)
    render_sheet(pos, mesh.unrm, cols, out, views, centre, scale, 420, bones, cols_n=min(len(views), 2))
    print("wrote", out)


if __name__ == "__main__":
    main()
