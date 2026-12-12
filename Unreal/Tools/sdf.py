"""SDF primitives, smooth blending, and a watertight Marching Tetrahedra mesher.

Pure stdlib. Units are Unreal units (1 unit = 1 cm).
Convention: f(p) < 0 inside the surface.

Meshing uses marching tetrahedra: every grid cube is split into 6 tetrahedra
around its main diagonal, which keeps the surface watertight and every
triangle consistently wound (outward normals).
"""
import math


class Prim:
    __slots__ = ("kind", "c", "r", "r2", "a", "b", "k", "bound")

    def __init__(self, kind, k=0.0, c=None, r=None, r2=None, a=None, b=None):
        self.kind = kind
        self.k = k
        self.c = c
        self.r = r
        self.r2 = r2
        self.a = a
        self.b = b
        if kind == "sphere":
            self.bound = r
        elif kind == "ellipsoid":
            self.bound = max(r2)
        elif kind == "capsule":
            dx = b[0] - a[0]
            dy = b[1] - a[1]
            dz = b[2] - a[2]
            self.bound = math.sqrt(dx * dx + dy * dy + dz * dz) * 0.5 + r
        elif kind == "torus":
            self.bound = r[0] + r[1]
        else:
            self.bound = 1e9


def sphere(c, r, k=0.0):
    return Prim("sphere", k, c=c, r=r)


def ellipsoid(c, r2, k=0.0):
    return Prim("ellipsoid", k, c=c, r2=r2)


def capsule(a, b, r, k=0.0):
    return Prim("capsule", k, a=a, b=b, r=r)


def torus(c, major, minor, axis="y", k=0.0):
    return Prim("torus", k, c=c, r=(major, minor), a=axis)


def _sd_prim(prim, x, y, z):
    kind = prim.kind
    if kind == "sphere":
        cx, cy, cz = prim.c
        dx = x - cx
        dy = y - cy
        dz = z - cz
        return math.sqrt(dx * dx + dy * dy + dz * dz) - prim.r
    if kind == "ellipsoid":
        cx, cy, cz = prim.c
        rx, ry, rz = prim.r2
        dx = (x - cx) / rx
        dy = (y - cy) / ry
        dz = (z - cz) / rz
        k0 = math.sqrt(dx * dx + dy * dy + dz * dz)
        if k0 < 1e-9:
            return -min(rx, ry, rz)
        return (k0 - 1.0) * min(rx, ry, rz)
    if kind == "capsule":
        ax, ay, az = prim.a
        bx, by, bz = prim.b
        pax = x - ax
        pay = y - ay
        paz = z - az
        bax = bx - ax
        bay = by - ay
        baz = bz - az
        denom = bax * bax + bay * bay + baz * baz
        if denom < 1e-12:
            return math.sqrt(pax * pax + pay * pay + paz * paz) - prim.r
        h = (pax * bax + pay * bay + paz * baz) / denom
        if h < 0.0:
            h = 0.0
        elif h > 1.0:
            h = 1.0
        dx = pax - bax * h
        dy = pay - bay * h
        dz = paz - baz * h
        return math.sqrt(dx * dx + dy * dy + dz * dz) - prim.r
    if kind == "torus":
        cx, cy, cz = prim.c
        major, minor = prim.r
        if prim.a == "y":
            qx = math.hypot(x - cx, z - cz) - major
            qy = y - cy
        else:
            qx = math.hypot(x - cx, y - cy) - major
            qy = z - cz
        return math.hypot(qx, qy) - minor
    return 1e9


def _smin(a, b, k):
    if k <= 0.0:
        return a if a < b else b
    h = k - abs(a - b)
    if h <= 0.0:
        return a if a < b else b
    h = h / k
    return min(a, b) - h * h * k * 0.25


class Field:
    """Smooth union of primitives."""

    def __init__(self, prims):
        if isinstance(prims, Prim):
            prims = [prims]
        self.prims = list(prims)

    def __call__(self, x, y, z):
        d = 1e9
        for prim in self.prims:
            b = prim.bound
            if prim.c is not None:
                cx, cy, cz = prim.c
            else:
                cx, cy, cz = prim.a[0], prim.a[1], prim.a[2]
            dx = x - cx
            dy = y - cy
            dz = z - cz
            if b < 1e8:
                dist = math.sqrt(dx * dx + dy * dy + dz * dz)
                if dist - b > d + prim.k:
                    continue
            d = _smin(d, _sd_prim(prim, x, y, z), prim.k)
        return d

    def gradient(self, x, y, z, h):
        gx = self(x + h, y, z) - self(x - h, y, z)
        gy = self(x, y + h, z) - self(x, y - h, z)
        gz = self(x, y, z + h) - self(x, y, z - h)
        n = math.sqrt(gx * gx + gy * gy + gz * gz)
        if n < 1e-12:
            return (0.0, 0.0, 1.0)
        return (gx / n, gy / n, gz / n)


# cube corner offsets, index bits: x=1, y=2, z=4
_CORNERS = ((0, 0, 0), (1, 0, 0), (0, 1, 0), (1, 1, 0),
            (0, 0, 1), (1, 0, 1), (0, 1, 1), (1, 1, 1))

# six tetrahedra around the 0-7 diagonal, each listed with positive orientation
_TETS = (
    (0, 1, 3, 7),
    (0, 5, 1, 7),
    (0, 4, 5, 7),
    (0, 6, 4, 7),
    (0, 2, 6, 7),
    (0, 3, 2, 7),
)


def marching_tets(field, bbox, cell, min_grid=4, smooth_normals=True):
    """Watertight isosurface extraction. Returns (positions, normals, indices)."""
    x0, y0, z0, x1, y1, z1 = bbox
    nx = max(min_grid, int(math.ceil((x1 - x0) / cell)))
    ny = max(min_grid, int(math.ceil((y1 - y0) / cell)))
    nz = max(min_grid, int(math.ceil((z1 - z0) / cell)))
    sx = (x1 - x0) / nx
    sy = (y1 - y0) / ny
    sz = (z1 - z0) / nz

    gx_n = nx + 1
    gy_n = ny + 1
    stride_y = gx_n
    stride_z = gx_n * gy_n
    values = [0.0] * (gx_n * gy_n * (nz + 1))
    for k in range(nz + 1):
        pz = z0 + k * sz
        base_k = k * stride_z
        for j in range(ny + 1):
            py = y0 + j * sy
            base_j = base_k + j * stride_y
            for i in range(nx + 1):
                values[base_j + i] = field(x0 + i * sx, py, pz)

    positions = []
    indices = []
    vertex_map = {}

    def grid_index(i, j, k):
        return (k * gy_n + j) * gx_n + i

    def crossing(ga, gb, pa, pb, va, vb):
        """Vertex on the segment between two grid points, cached by grid pair."""
        key = (ga, gb) if ga < gb else (gb, ga)
        vid = vertex_map.get(key)
        if vid is not None:
            return vid
        t = va / (va - vb)
        if t < 0.0:
            t = 0.0
        elif t > 1.0:
            t = 1.0
        positions.append((pa[0] + (pb[0] - pa[0]) * t,
                          pa[1] + (pb[1] - pa[1]) * t,
                          pa[2] + (pb[2] - pa[2]) * t))
        vid = len(positions) - 1
        vertex_map[key] = vid
        return vid

    for k in range(nz):
        for j in range(ny):
            for i in range(nx):
                cube_vals = []
                cube_pts = []
                cube_ids = []
                for c in range(8):
                    ox, oy, oz = _CORNERS[c]
                    gi = i + ox
                    gj = j + oy
                    gk = k + oz
                    cube_vals.append(values[(gk * gy_n + gj) * gx_n + gi])
                    cube_pts.append((x0 + gi * sx, y0 + gj * sy, z0 + gk * sz))
                    cube_ids.append(grid_index(gi, gj, gk))
                inside = [v < 0.0 for v in cube_vals]
                if all(inside) or not any(inside):
                    continue
                for tet in _TETS:
                    vals = [cube_vals[c] for c in tet]
                    ins = [v < 0.0 for v in vals]
                    n_in = sum(ins)
                    if n_in == 0 or n_in == 4:
                        continue
                    pts = [cube_pts[c] for c in tet]
                    gids = [cube_ids[c] for c in tet]

                    def edge(a, b):
                        va = vals[a]
                        vb = vals[b]
                        return crossing(gids[a], gids[b], pts[a], pts[b], va, vb)

                    if n_in == 1:
                        a = ins.index(True)
                        others = [i for i in range(4) if i != a]
                        indices += [edge(a, others[0]), edge(a, others[1]), edge(a, others[2])]
                    elif n_in == 3:
                        a = ins.index(False)
                        others = [i for i in range(4) if i != a]
                        indices += [edge(a, others[0]), edge(a, others[1]), edge(a, others[2])]
                    else:
                        inside_idx = [i for i in range(4) if ins[i]]
                        outside_idx = [i for i in range(4) if not ins[i]]
                        a, b = inside_idx
                        c, d = outside_idx
                        v_ac = edge(a, c)
                        v_ad = edge(a, d)
                        v_bd = edge(b, d)
                        v_bc = edge(b, c)
                        indices += [v_ac, v_ad, v_bd, v_ac, v_bd, v_bc]

    if smooth_normals:
        h = max(sx, sy, sz) * 0.40
        normals = [field.gradient(p[0], p[1], p[2], h) for p in positions]
    else:
        normals = [(0.0, 0.0, 1.0)] * len(positions)

    # Consistent winding: the gradient normals point outwards, so a triangle
    # whose geometric normal opposes them is reversed.
    for i in range(0, len(indices), 3):
        a, b, c = indices[i], indices[i + 1], indices[i + 2]
        pa, pb, pc = positions[a], positions[b], positions[c]
        ux = pb[0] - pa[0]
        uy = pb[1] - pa[1]
        uz = pb[2] - pa[2]
        vx = pc[0] - pa[0]
        vy = pc[1] - pa[1]
        vz = pc[2] - pa[2]
        nx = uy * vz - uz * vy
        ny = uz * vx - ux * vz
        nz = ux * vy - uy * vx
        if nx * nx + ny * ny + nz * nz < 1e-18:
            continue
        ga = normals[a]
        gb = normals[b]
        gc = normals[c]
        rx = ga[0] + gb[0] + gc[0]
        ry = ga[1] + gb[1] + gc[1]
        rz = ga[2] + gb[2] + gc[2]
        if nx * rx + ny * ry + nz * rz < 0.0:
            indices[i + 1], indices[i + 2] = indices[i + 2], indices[i + 1]

    return positions, normals, indices


def ray_surface(field, origin, direction, max_dist=300.0, eps=0.02):
    """Sphere-trace from origin along direction; returns (point, normal) or None."""
    ox, oy, oz = origin
    dx, dy, dz = direction
    t = 0.0
    for _ in range(300):
        p = (ox + dx * t, oy + dy * t, oz + dz * t)
        d = field(*p)
        if abs(d) < eps:
            return p, field.gradient(p[0], p[1], p[2], eps)
        t += max(d * 0.85, eps * 0.5)
        if t > max_dist:
            return None
    return None
