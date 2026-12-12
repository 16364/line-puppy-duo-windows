"""Contact sheet of one animation: K frames of one loop, side by side.

    python rig_sheet.py <tan|white> <Anim> <out.png> [--frames 6] [--view q] [--step 3]
"""
import os
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from preview import VIEWS, draw_bones, draw_grid, make_cam, text
from rig_anims import ANIMS
from rig_build_skin import OUT, load_mesh
from rig_common import Canvas, render_points, write_png
from rig_config import CHARACTERS
from rig_pose import posed_bone_points, skin_matrices, skin_positions
from rig_skin import Skin


def main():
    args = sys.argv[1:]
    key, name, out = args[0], args[1], args[2]

    def opt(n, d=None):
        return args[args.index(n) + 1] if n in args else d

    k = int(opt("--frames", "6"))
    view = opt("--view", "q")
    step = int(opt("--step", "3"))
    size = int(opt("--size", "250"))
    scale = float(opt("--scale", "215"))
    centre = tuple(float(v) for v in opt("--centre", "0,0.52,0").split(","))
    cfg = CHARACTERS[key]
    mesh = load_mesh(key)
    skin = Skin.load(mesh, cfg, OUT)
    a = ANIMS[name]
    yaw, pitch, _ = VIEWS[view]
    cam = make_cam(yaw, pitch, centre)
    sheet = Canvas(size * k, size)
    keep = list(range(0, mesh.ucount, step))
    pos0 = [mesh.upos[i] for i in keep]
    nrm = [mesh.unrm[i] for i in keep]
    col = [mesh.ucol[i] for i in keep]
    uj = [skin.uj[i] for i in keep]
    uw = [skin.uw[i] for i in keep]
    for f in range(k):
        t = a["loop"] * f / k
        pose = a["fn"](t, cfg)
        mats, world = skin_matrices(cfg, pose)
        pos = skin_positions(pos0, uj, uw, mats)
        cv = render_points(pos, nrm, col, cam, size, size, scale, centre)
        draw_grid(cv, scale, "")
        draw_bones(cv, cam, scale, posed_bone_points(cfg, world))
        text(cv, 6, 6, "%s %.2f" % (name.upper()[:8], t), (120, 220, 255))
        sheet.blit(cv, f * size, 0)
    write_png(out, sheet.w, sheet.h, bytes(sheet.rgb))
    print("wrote", out)


if __name__ == "__main__":
    main()
