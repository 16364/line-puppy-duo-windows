"""Point-splat preview renderer (pure stdlib) for the rigging pipeline.

Renders orthographic views of the source mesh (or of a posed / skinned copy)
with a 0.1 m grid, so bone and joint placement can be checked by eye.

CLI:
    python preview.py <glb> <vcol.bin> <out.png> [--views front,side,top,q]
                      [--centre x,y,z] [--scale px_per_m] [--size px]
"""
import math
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from rig_common import (
    Canvas, Mesh, m_apply, m_from_trs, m_mul, q_axis_angle, render_points, write_png,
)

FONT = {
    "0": "111101101101111", "1": "010110010010111", "2": "111001111100111",
    "3": "111001111001111", "4": "101101111001001", "5": "111100111001111",
    "6": "111100111101111", "7": "111001001001001", "8": "111101111101111",
    "9": "111101111001111", "-": "000000111000000", ".": "000000000000010",
    "X": "101101010101101", "Y": "101101010010010", "Z": "111001010100111",
    " ": "000000000000000", "m": "000000111101101",
}

VIEWS = {
    # name: (yaw, pitch, axis labels of the image plane)
    "front": (0.0, 0.0, "XY"),
    "side": (90.0, 0.0, "-ZY"),
    "back": (180.0, 0.0, "-XY"),
    "top": (0.0, 90.0, "XZ"),
    "q": (35.0, -12.0, ""),
    "qr": (-35.0, -12.0, ""),
    "qb": (145.0, -12.0, ""),
}


def make_cam(yaw, pitch, centre):
    m = m_from_trs((0, 0, 0), q_axis_angle((0, 1, 0), yaw), (1, 1, 1))
    if pitch:
        m = m_mul(m, m_from_trs((0, 0, 0), q_axis_angle((1, 0, 0), pitch), (1, 1, 1)))
    r = m
    c = centre
    t = (-(r[0] * c[0] + r[1] * c[1] + r[2] * c[2]),
         -(r[4] * c[0] + r[5] * c[1] + r[6] * c[2]),
         -(r[8] * c[0] + r[9] * c[1] + r[10] * c[2]))
    return (r[0], r[1], r[2], t[0], r[4], r[5], r[6], t[1], r[8], r[9], r[10], t[2])


def text(cv, x, y, s, color=(230, 230, 120), scale=2):
    for ch in s:
        g = FONT.get(ch, FONT[" "])
        for row in range(5):
            for col in range(3):
                if g[row * 3 + col] == "1":
                    for oy in range(scale):
                        for ox in range(scale):
                            xx = x + col * scale + ox
                            yy = y + row * scale + oy
                            if 0 <= xx < cv.w and 0 <= yy < cv.h:
                                o = (yy * cv.w + xx) * 3
                                cv.rgb[o:o + 3] = bytes(color)
        x += 4 * scale


def draw_grid(cv, scale, labels):
    """0.1 m grid on background pixels; labels are offsets from the centre."""
    hw = cv.w * 0.5
    hh = cv.h * 0.5
    k0 = int(-hw / (scale * 0.1)) - 1
    k1 = int(hw / (scale * 0.1)) + 1
    for k in range(k0, k1 + 1):
        x = int(round(k * 0.1 * scale + hw))
        if 0 <= x < cv.w:
            col = (96, 96, 110) if k == 0 else (58, 58, 68)
            for y in range(cv.h):
                o = y * cv.w + x
                if cv.depth[o] < -1e29:
                    cv.rgb[o * 3:o * 3 + 3] = bytes(col)
            if labels and k % 2 == 0:
                text(cv, x + 3, cv.h - 14, ("%.1f" % (k * 0.1)).rstrip("0").rstrip(".") if k else "0")
    k0 = int(-hh / (scale * 0.1)) - 1
    k1 = int(hh / (scale * 0.1)) + 1
    for k in range(k0, k1 + 1):
        y = int(round(hh - k * 0.1 * scale))
        if 0 <= y < cv.h:
            col = (96, 96, 110) if k == 0 else (58, 58, 68)
            for x in range(cv.w):
                o = y * cv.w + x
                if cv.depth[o] < -1e29:
                    cv.rgb[o * 3:o * 3 + 3] = bytes(col)
            if labels and k % 2 == 0:
                text(cv, 3, y - 12, ("%.1f" % (k * 0.1)).rstrip("0").rstrip(".") if k else "0")
    if labels:
        text(cv, cv.w - 30, cv.h - 14, labels[0])
        text(cv, 4, 4, labels[1])


def draw_bones(cv, cam, scale, bones, joint_color=(255, 60, 60)):
    """bones: list of (head, tail) world points."""
    hw = cv.w * 0.5
    hh = cv.h * 0.5

    def proj(p):
        x, y, z = p
        return (cam[0] * x + cam[1] * y + cam[2] * z + cam[3]) * scale + hw, \
               hh - (cam[4] * x + cam[5] * y + cam[6] * z + cam[7]) * scale

    for head, tail in bones:
        x0, y0 = proj(head)
        x1, y1 = proj(tail)
        cv.line(x0, y0, x1, y1, (255, 230, 0), 2)
        cv.dot(int(x0), int(y0), 3, joint_color)


def render_sheet(pos, nrm, cols, out_path, views=("front", "side", "top", "q"),
                 centre=(0.0, 0.45, 0.0), scale=480.0, size=420, bones=None, cols_n=2):
    n = len(views)
    rows = (n + cols_n - 1) // cols_n
    sheet = Canvas(size * cols_n, size * rows)
    for i, name in enumerate(views):
        yaw, pitch, labels = VIEWS[name]
        cam = make_cam(yaw, pitch, centre)
        cv = render_points(pos, nrm, cols, cam, size, size, scale, centre)
        draw_grid(cv, scale, labels)
        if bones:
            draw_bones(cv, cam, scale, bones)
        text(cv, size - 70, 4, name.upper(), (120, 220, 255))
        sheet.blit(cv, (i % cols_n) * size, (i // cols_n) * size)
    write_png(out_path, sheet.w, sheet.h, bytes(sheet.rgb))
    return out_path


def main():
    args = sys.argv[1:]
    glb, vcol, out = args[0], args[1], args[2]
    views = ("front", "side", "top", "q")
    centre = (0.0, 0.45, 0.0)
    scale = 480.0
    size = 420
    i = 3
    while i < len(args):
        if args[i] == "--views":
            views = tuple(args[i + 1].split(","))
            i += 2
        elif args[i] == "--centre":
            centre = tuple(float(v) for v in args[i + 1].split(","))
            i += 2
        elif args[i] == "--scale":
            scale = float(args[i + 1])
            i += 2
        elif args[i] == "--size":
            size = int(args[i + 1])
            i += 2
        else:
            raise SystemExit("unknown argument " + args[i])
    mesh = Mesh(glb, vcol)
    render_sheet(mesh.pos, mesh.nrm, mesh.col, out, views, centre, scale, size,
                 cols_n=min(len(views), 2))
    print("wrote", out, "verts", mesh.count, "welded", mesh.ucount)


if __name__ == "__main__":
    main()
