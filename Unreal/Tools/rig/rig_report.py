"""Colour-aware geometry report (pure stdlib).

Usage: python rig_report.py <glb> <vcol.bin> [views]

Prints the dominant vertex colours, colour clusters (with bounds) and ASCII
maps of the front / side / top views where each cell shows the majority
colour class of the vertices that fall into it.
"""
import colorsys
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from glb_io import Glb


def load(glb_path, vcol_path):
    g = Glb(glb_path)
    prim = g.json["meshes"][0]["primitives"][0]
    pos = g.accessor_rows(prim["attributes"]["POSITION"])
    world = [(p[0], -p[2], p[1]) for p in pos]
    with open(vcol_path, "rb") as fh:
        raw = fh.read()
    cols = [raw[i:i + 3] for i in range(0, len(raw), 3)]
    return world, cols


def classify(c):
    r, gg, b = c[0] / 255.0, c[1] / 255.0, c[2] / 255.0
    h, s, v = colorsys.rgb_to_hsv(r, gg, b)
    deg = h * 360.0
    if v < 0.33:
        return "D"
    if s < 0.10:
        return "W"
    if 285 <= deg or deg < 12:
        return "P" if v > 0.55 else "R"
    if 12 <= deg < 42:
        return "T" if s < 0.62 else "O"
    if 42 <= deg < 70:
        return "Y" if s > 0.45 else "T"
    if 70 <= deg < 170:
        return "G"
    return "?"


def clusters(points, classes, want, voxel=0.02):
    cells = {}
    for p, c in zip(points, classes):
        if c == want:
            k = (int(p[0] / voxel), int(p[1] / voxel), int(p[2] / voxel))
            cells.setdefault(k, []).append(p)
    keys = list(cells.keys())
    parent = {k: k for k in keys}

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a

    for k in keys:
        for dx in (-1, 0, 1):
            for dy in (-1, 0, 1):
                for dz in (-1, 0, 1):
                    n = (k[0] + dx, k[1] + dy, k[2] + dz)
                    if n in parent and n != k:
                        a, b = find(k), find(n)
                        if a != b:
                            parent[b] = a
    groups = {}
    for k in keys:
        groups.setdefault(find(k), []).extend(cells[k])
    out = []
    for pts in groups.values():
        mn = [min(p[i] for p in pts) for i in range(3)]
        mx = [max(p[i] for p in pts) for i in range(3)]
        cen = [sum(p[i] for p in pts) / len(pts) for i in range(3)]
        out.append((len(pts), mn, mx, cen))
    out.sort(key=lambda t: -t[0])
    return out


def ascii_map(points, classes, ax_u, ax_v, cols, rows, label):
    us = [p[ax_u] for p in points]
    vs = [p[ax_v] for p in points]
    u0, u1 = min(us), max(us)
    v0, v1 = min(vs), max(vs)
    grid = [[None] * cols for _ in range(rows)]
    for p, c in zip(points, classes):
        cu = min(cols - 1, int((p[ax_u] - u0) / (u1 - u0) * cols))
        cv = min(rows - 1, int((p[ax_v] - v0) / (v1 - v0) * rows))
        cv = rows - 1 - cv
        cell = grid[cv][cu]
        if cell is None:
            cell = {}
            grid[cv][cu] = cell
        cell[c] = cell.get(c, 0) + 1
    lines = ["%s  u[%d] %.3f..%.3f  v[%d] %.3f..%.3f" % (label, ax_u, u0, u1, ax_v, v0, v1)]
    for r in range(rows):
        v = v1 - (r + 0.5) / rows * (v1 - v0)
        row = ""
        for c in range(cols):
            cell = grid[r][c]
            if not cell:
                row += " "
            else:
                row += max(cell.items(), key=lambda kv: kv[1])[0]
        lines.append("%6.3f |%s|" % (v, row))
    return "\n".join(lines)


def main():
    glb_path, vcol_path = sys.argv[1], sys.argv[2]
    views = sys.argv[3] if len(sys.argv) > 3 else "front,side,top,clusters"
    world, cols = load(glb_path, vcol_path)
    classes = [classify(c) for c in cols]
    hist = {}
    for c in classes:
        hist[c] = hist.get(c, 0) + 1
    print("verts", len(world), "classes", sorted(hist.items(), key=lambda kv: -kv[1]))
    q = {}
    for c in cols:
        k = (c[0] >> 4, c[1] >> 4, c[2] >> 4)
        e = q.setdefault(k, [0, 0, 0, 0])
        e[0] += 1
        e[1] += c[0]
        e[2] += c[1]
        e[3] += c[2]
    top = sorted(q.values(), key=lambda e: -e[0])[:14]
    print("top colours:", ", ".join("(%d,%d,%d)x%d" % (e[1] // e[0], e[2] // e[0], e[3] // e[0], e[0]) for e in top))
    if "clusters" in views:
        for want in "PDGYR":
            cl = clusters(world, classes, want)
            print("clusters of", want, len(cl))
            for n, mn, mx, cen in cl[:12]:
                if n < 40:
                    continue
                print("   n=%6d min(%.3f %.3f %.3f) max(%.3f %.3f %.3f) cen(%.3f %.3f %.3f)" % (
                    n, mn[0], mn[1], mn[2], mx[0], mx[1], mx[2], cen[0], cen[1], cen[2]))
    if "front" in views:
        print(ascii_map(world, classes, 0, 1, 104, 50, "FRONT x(->) y(up)"))
    if "side" in views:
        print(ascii_map(world, classes, 2, 1, 56, 50, "SIDE z(->) y(up)"))
    if "top" in views:
        print(ascii_map(world, classes, 0, 2, 104, 28, "TOP x(->) z(up on screen)"))


main()
