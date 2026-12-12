"""Geometry analysis for the two source models (pure stdlib).

Prints: welded vertex count, connected components (with bounds), and ASCII
silhouettes for front / side / top views in glTF world space (Y up).
"""
import sys
import time

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from glb_io import Glb


def load_world(path):
    g = Glb(path)
    j = g.json
    prim = j["meshes"][0]["primitives"][0]
    pos = g.accessor_rows(prim["attributes"]["POSITION"])
    idx = g.accessor_flat(prim["indices"])
    rot = j["nodes"][0].get("rotation", [0, 0, 0, 1])
    # rotation +90 deg about X: (x, y, z) -> (x, -z, y)
    assert abs(rot[0] - 0.7071068) < 1e-4 and abs(rot[3] - 0.7071068) < 1e-4, rot
    world = [(p[0], -p[2], p[1]) for p in pos]
    return g, world, idx


def weld(world, tol=1e-5):
    key = {}
    remap = [0] * len(world)
    unique = []
    for i, p in enumerate(world):
        k = (round(p[0] / tol), round(p[1] / tol), round(p[2] / tol))
        u = key.get(k)
        if u is None:
            u = len(unique)
            key[k] = u
            unique.append(p)
        remap[i] = u
    return unique, remap


def components(unique, idx, remap):
    parent = list(range(len(unique)))

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a

    for t in range(0, len(idx), 3):
        a = find(remap[idx[t]])
        b = find(remap[idx[t + 1]])
        if a != b:
            parent[b] = a
        c = find(remap[idx[t + 2]])
        if a != c:
            parent[c] = a
    comp = {}
    for i in range(len(unique)):
        r = find(i)
        comp[r] = comp.get(r, 0) + 1
    return find, comp


def ascii_view(points, ax_u, ax_v, cols=96, rows=44, flip_v=True, label=""):
    us = [p[ax_u] for p in points]
    vs = [p[ax_v] for p in points]
    u0, u1 = min(us), max(us)
    v0, v1 = min(vs), max(vs)
    grid = [[0] * cols for _ in range(rows)]
    for p in points:
        cu = int((p[ax_u] - u0) / (u1 - u0) * (cols - 1))
        cv = int((p[ax_v] - v0) / (v1 - v0) * (rows - 1))
        if flip_v:
            cv = rows - 1 - cv
        grid[cv][cu] += 1
    chars = " .:-=+*#%@"
    lines = []
    lines.append("%s  u[%d] %.3f..%.3f  v[%d] %.3f..%.3f" % (label, ax_u, u0, u1, ax_v, v0, v1))
    for r in range(rows):
        v = v1 - (r + 0.5) / rows * (v1 - v0) if flip_v else v0 + (r + 0.5) / rows * (v1 - v0)
        row = "".join(chars[min(9, 0 if c == 0 else 1 + int(c ** 0.5))] for c in grid[r])
        lines.append("%7.3f |%s|" % (v, row))
    return "\n".join(lines)


def main():
    path = sys.argv[1]
    t0 = time.time()
    g, world, idx = load_world(path)
    unique, remap = weld(world)
    find, comp = components(unique, idx, remap)
    print("verts", len(world), "welded", len(unique), "tris", len(idx) // 3,
          "components", len(comp), "load %.1fs" % (time.time() - t0))
    order = sorted(comp.items(), key=lambda kv: -kv[1])
    for n, (root, cnt) in enumerate(order[:40]):
        pts = [unique[i] for i in range(len(unique)) if find(i) == root]
        mn = [min(p[k] for p in pts) for k in range(3)]
        mx = [max(p[k] for p in pts) for k in range(3)]
        print("comp %2d  verts %7d  min (%.3f %.3f %.3f)  max (%.3f %.3f %.3f)" % (
            n, cnt, mn[0], mn[1], mn[2], mx[0], mx[1], mx[2]))
    big = order[0][0]
    pts = [unique[i] for i in range(len(unique)) if find(i) == big]
    print(ascii_view(pts, 0, 1, label="FRONT x(->)/y(up)"))
    print(ascii_view(pts, 2, 1, label="SIDE z(->)/y(up)"))
    print(ascii_view(pts, 0, 2, cols=96, rows=28, flip_v=True, label="TOP x(->)/z(up on screen)"))


main()
