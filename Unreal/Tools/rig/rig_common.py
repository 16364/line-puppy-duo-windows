"""Shared helpers for the rigging pipeline (pure stdlib, no third-party deps).

Coordinates: glTF world space of the source model - X = character's left,
Y = up, Z = front, metres.  (UE import maps this to X, Y, Z = x, z, y * 100.)
"""
import heapq
import math
import struct
import zlib

from glb_io import Glb


# ------------------------------------------------------------------ mesh ---
class Mesh:
    """Source model: positions / normals / uvs / colours + welded topology."""

    def __init__(self, glb_path, vcol_path):
        g = Glb(glb_path)
        j = g.json
        rot = j["nodes"][0].get("rotation", [0, 0, 0, 1])
        if not (abs(rot[0] - 0.7071068) < 1e-4 and abs(rot[3] - 0.7071068) < 1e-4):
            raise ValueError("unexpected node rotation %r" % (rot,))
        prim = j["meshes"][0]["primitives"][0]
        P = g.accessor_flat(prim["attributes"]["POSITION"])
        N = g.accessor_flat(prim["attributes"]["NORMAL"])
        UV = g.accessor_flat(prim["attributes"]["TEXCOORD_0"])
        I = g.accessor_flat(prim["indices"])
        n = len(P) // 3
        self.count = n
        # node rotation is +90 deg about X: world = (x, -z, y)
        self.pos = [(P[3 * i], -P[3 * i + 2], P[3 * i + 1]) for i in range(n)]
        self.nrm = [(N[3 * i], -N[3 * i + 2], N[3 * i + 1]) for i in range(n)]
        self.uv = [(UV[2 * i], UV[2 * i + 1]) for i in range(n)]
        self.idx = list(I)
        with open(vcol_path, "rb") as fh:
            raw = fh.read()
        if len(raw) != n * 3:
            raise ValueError("vertex colour file has %d bytes, expected %d" % (len(raw), n * 3))
        self.col = [raw[i:i + 3] for i in range(0, len(raw), 3)]
        self._weld()
        self._adjacency()

    def _weld(self, tol=1e-5):
        key = {}
        remap = [0] * self.count
        unique = []
        for i, p in enumerate(self.pos):
            k = (round(p[0] / tol), round(p[1] / tol), round(p[2] / tol))
            u = key.get(k)
            if u is None:
                u = len(unique)
                key[k] = u
                unique.append(p)
            remap[i] = u
        self.remap = remap
        self.upos = unique
        self.ucount = len(unique)
        # colour / normal of every welded vertex (first occurrence wins)
        unrm = [None] * self.ucount
        ucol = [None] * self.ucount
        for i, u in enumerate(remap):
            if unrm[u] is None:
                unrm[u] = self.nrm[i]
                ucol[u] = self.col[i]
        self.unrm = unrm
        self.ucol = ucol

    def _adjacency(self):
        nu = self.ucount
        remap = self.remap
        idx = self.idx
        adj = [set() for _ in range(nu)]
        for t in range(0, len(idx), 3):
            a = remap[idx[t]]
            b = remap[idx[t + 1]]
            c = remap[idx[t + 2]]
            adj[a].add(b)
            adj[a].add(c)
            adj[b].add(a)
            adj[b].add(c)
            adj[c].add(a)
            adj[c].add(b)
        off = [0] * (nu + 1)
        nbr = []
        wgt = []
        upos = self.upos
        for u in range(nu):
            off[u] = len(nbr)
            p = upos[u]
            for v in sorted(adj[u]):
                q = upos[v]
                nbr.append(v)
                wgt.append(math.sqrt((p[0] - q[0]) ** 2 + (p[1] - q[1]) ** 2 + (p[2] - q[2]) ** 2))
        off[nu] = len(nbr)
        self.off = off
        self.nbr = nbr
        self.wgt = wgt

    def nearest_unique(self, point):
        """Index of the welded vertex closest to a point, with the distance."""
        best = -1
        bd = 1e30
        px, py, pz = point
        for i, p in enumerate(self.upos):
            d = (p[0] - px) ** 2 + (p[1] - py) ** 2 + (p[2] - pz) ** 2
            if d < bd:
                bd = d
                best = i
        return best, math.sqrt(bd)


def geodesic(mesh, sources, max_dist=1e30):
    """Multi-source Dijkstra over the welded mesh; returns per-vertex distances."""
    nu = mesh.ucount
    off = mesh.off
    nbr = mesh.nbr
    wgt = mesh.wgt
    dist = [1e30] * nu
    heap = []
    for s in sources:
        if dist[s] > 0.0:
            dist[s] = 0.0
            heap.append((0.0, s))
    heapq.heapify(heap)
    pop = heapq.heappop
    push = heapq.heappush
    while heap:
        d, u = pop(heap)
        if d > dist[u]:
            continue
        for k in range(off[u], off[u + 1]):
            v = nbr[k]
            nd = d + wgt[k]
            if nd < dist[v]:
                dist[v] = nd
                push(heap, (nd, v))
    return dist


# ------------------------------------------------------------- colours ----
def classify(c):
    """Coarse colour class of an RGB triple (used for prop segmentation)."""
    r, g, b = c[0] / 255.0, c[1] / 255.0, c[2] / 255.0
    mx = max(r, g, b)
    mn = min(r, g, b)
    v = mx
    d = mx - mn
    s = 0.0 if mx == 0 else d / mx
    if d == 0:
        h = 0.0
    elif mx == r:
        h = ((g - b) / d) % 6.0
    elif mx == g:
        h = (b - r) / d + 2.0
    else:
        h = (r - g) / d + 4.0
    deg = h * 60.0
    if v < 0.33:
        return "D"
    if s < 0.10:
        return "W"
    if deg >= 285 or deg < 12:
        return "P" if v > 0.55 else "R"
    if deg < 42:
        return "T" if s < 0.62 else "O"
    if deg < 70:
        return "Y" if s > 0.45 else "T"
    if deg < 170:
        return "G"
    return "?"


# ---------------------------------------------------------------- maths ---
def v_sub(a, b):
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def v_add(a, b):
    return (a[0] + b[0], a[1] + b[1], a[2] + b[2])


def v_mul(a, s):
    return (a[0] * s, a[1] * s, a[2] * s)


def v_dot(a, b):
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]


def v_cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def v_len(a):
    return math.sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2])


def v_norm(a):
    l = v_len(a)
    if l < 1e-12:
        return (0.0, 0.0, 0.0)
    return (a[0] / l, a[1] / l, a[2] / l)


def smoothstep(x):
    if x <= 0.0:
        return 0.0
    if x >= 1.0:
        return 1.0
    return x * x * (3.0 - 2.0 * x)


def q_axis_angle(axis, deg):
    """Quaternion (x, y, z, w) for a rotation about a unit-ish axis."""
    a = v_norm(axis)
    half = math.radians(deg) * 0.5
    s = math.sin(half)
    return (a[0] * s, a[1] * s, a[2] * s, math.cos(half))


def q_mul(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return (
        aw * bx + ax * bw + ay * bz - az * by,
        aw * by - ax * bz + ay * bw + az * bx,
        aw * bz + ax * by - ay * bx + az * bw,
        aw * bw - ax * bx - ay * by - az * bz,
    )


def q_norm(q):
    l = math.sqrt(q[0] * q[0] + q[1] * q[1] + q[2] * q[2] + q[3] * q[3])
    if l < 1e-12:
        return (0.0, 0.0, 0.0, 1.0)
    return (q[0] / l, q[1] / l, q[2] / l, q[3] / l)


# 3x4 affine matrices as tuples of 12 floats, row-major:
#   (r00 r01 r02 tx, r10 r11 r12 ty, r20 r21 r22 tz)
IDENTITY = (1.0, 0.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 0.0, 1.0, 0.0)


def m_from_trs(t, q, s):
    x, y, z, w = q
    sx, sy, sz = s
    r00 = (1.0 - 2.0 * (y * y + z * z)) * sx
    r01 = (2.0 * (x * y - z * w)) * sy
    r02 = (2.0 * (x * z + y * w)) * sz
    r10 = (2.0 * (x * y + z * w)) * sx
    r11 = (1.0 - 2.0 * (x * x + z * z)) * sy
    r12 = (2.0 * (y * z - x * w)) * sz
    r20 = (2.0 * (x * z - y * w)) * sx
    r21 = (2.0 * (y * z + x * w)) * sy
    r22 = (1.0 - 2.0 * (x * x + y * y)) * sz
    return (r00, r01, r02, t[0], r10, r11, r12, t[1], r20, r21, r22, t[2])


def m_mul(a, b):
    """a * b (apply b first, then a)."""
    return (
        a[0] * b[0] + a[1] * b[4] + a[2] * b[8],
        a[0] * b[1] + a[1] * b[5] + a[2] * b[9],
        a[0] * b[2] + a[1] * b[6] + a[2] * b[10],
        a[0] * b[3] + a[1] * b[7] + a[2] * b[11] + a[3],
        a[4] * b[0] + a[5] * b[4] + a[6] * b[8],
        a[4] * b[1] + a[5] * b[5] + a[6] * b[9],
        a[4] * b[2] + a[5] * b[6] + a[6] * b[10],
        a[4] * b[3] + a[5] * b[7] + a[6] * b[11] + a[7],
        a[8] * b[0] + a[9] * b[4] + a[10] * b[8],
        a[8] * b[1] + a[9] * b[5] + a[10] * b[9],
        a[8] * b[2] + a[9] * b[6] + a[10] * b[10],
        a[8] * b[3] + a[9] * b[7] + a[10] * b[11] + a[11],
    )


def m_apply(m, p):
    x, y, z = p
    return (
        m[0] * x + m[1] * y + m[2] * z + m[3],
        m[4] * x + m[5] * y + m[6] * z + m[7],
        m[8] * x + m[9] * y + m[10] * z + m[11],
    )


def m_inverse_rigid(m):
    """Inverse of a rigid (rotation + translation) 3x4 matrix."""
    r00, r01, r02, tx, r10, r11, r12, ty, r20, r21, r22, tz = m
    return (
        r00, r10, r20, -(r00 * tx + r10 * ty + r20 * tz),
        r01, r11, r21, -(r01 * tx + r11 * ty + r21 * tz),
        r02, r12, r22, -(r02 * tx + r12 * ty + r22 * tz),
    )


def rot_matrix(yaw_deg=0.0, pitch_deg=0.0, roll_deg=0.0):
    """Camera rotation: world -> camera (x right, y up, z towards the viewer)."""
    m = IDENTITY
    if yaw_deg:
        m = m_mul(m, m_from_trs((0, 0, 0), q_axis_angle((0, 1, 0), yaw_deg), (1, 1, 1)))
    if pitch_deg:
        m = m_mul(m, m_from_trs((0, 0, 0), q_axis_angle((1, 0, 0), pitch_deg), (1, 1, 1)))
    if roll_deg:
        m = m_mul(m, m_from_trs((0, 0, 0), q_axis_angle((0, 0, 1), roll_deg), (1, 1, 1)))
    return m


# ------------------------------------------------------------------ png ---
def write_png(path, width, height, rgb):
    """Writes an 8-bit RGB PNG (rgb = bytes of length width * height * 3)."""
    stride = width * 3
    raw = bytearray()
    for y in range(height):
        raw.append(0)
        raw += rgb[y * stride:(y + 1) * stride]
    comp = zlib.compress(bytes(raw), 6)

    def chunk(tag, data):
        body = tag + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

    with open(path, "wb") as fh:
        fh.write(b"\x89PNG\r\n\x1a\n")
        fh.write(chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0)))
        fh.write(chunk(b"IDAT", comp))
        fh.write(chunk(b"IEND", b""))
    return path


# -------------------------------------------------------------- drawing ---
class Canvas:
    def __init__(self, width, height, bg=(24, 24, 28)):
        self.w = width
        self.h = height
        self.rgb = bytearray(bytes(bg) * (width * height))
        self.depth = [-1e30] * (width * height)

    def blit(self, other, x0, y0):
        for y in range(other.h):
            if y + y0 < 0 or y + y0 >= self.h:
                continue
            s = y * other.w * 3
            d = ((y + y0) * self.w + x0) * 3
            n = min(other.w, self.w - x0) * 3
            self.rgb[d:d + n] = other.rgb[s:s + n]

    def line(self, x0, y0, x1, y1, color, thickness=1):
        dx = abs(x1 - x0)
        dy = abs(y1 - y0)
        steps = int(max(dx, dy)) + 1
        for i in range(steps + 1):
            t = i / steps
            x = int(round(x0 + (x1 - x0) * t))
            y = int(round(y0 + (y1 - y0) * t))
            for oy in range(thickness):
                for ox in range(thickness):
                    xx = x + ox
                    yy = y + oy
                    if 0 <= xx < self.w and 0 <= yy < self.h:
                        o = (yy * self.w + xx) * 3
                        self.rgb[o:o + 3] = bytes(color)

    def dot(self, x, y, radius, color):
        for oy in range(-radius, radius + 1):
            for ox in range(-radius, radius + 1):
                if ox * ox + oy * oy > radius * radius:
                    continue
                xx = x + ox
                yy = y + oy
                if 0 <= xx < self.w and 0 <= yy < self.h:
                    o = (yy * self.w + xx) * 3
                    self.rgb[o:o + 3] = bytes(color)


def render_points(pos, nrm, cols, cam, width, height, scale, centre, light=(0.35, 0.55, 0.76)):
    """Orthographic z-buffered point splat of a vertex cloud.

    cam     : 3x4 matrix (world -> camera, camera z points at the viewer)
    scale   : pixels per metre
    centre  : world point that lands in the middle of the image
    """
    cv = Canvas(width, height)
    depth = cv.depth
    rgb = cv.rgb
    w = width
    h = height
    hw = width * 0.5
    hh = height * 0.5
    c0, c1, c2, c3, c4, c5, c6, c7, c8, c9, c10, c11 = cam
    lx, ly, lz = light
    for i in range(len(pos)):
        x, y, z = pos[i]
        cx = c0 * x + c1 * y + c2 * z + c3
        cy = c4 * x + c5 * y + c6 * z + c7
        cz = c8 * x + c9 * y + c10 * z + c11
        sx = int(cx * scale + hw)
        sy = int(hh - cy * scale)
        if sx < 0 or sy < 0 or sx >= w or sy >= h:
            continue
        o = sy * w + sx
        if cz <= depth[o]:
            continue
        depth[o] = cz
        n = nrm[i]
        nx = c0 * n[0] + c1 * n[1] + c2 * n[2]
        ny = c4 * n[0] + c5 * n[1] + c6 * n[2]
        nz = c8 * n[0] + c9 * n[1] + c10 * n[2]
        lam = nx * lx + ny * ly + nz * lz
        if lam < 0.0:
            lam = 0.0
        sh = 0.42 + 0.58 * lam
        c = cols[i]
        p = o * 3
        r = int(c[0] * sh)
        g = int(c[1] * sh)
        b = int(c[2] * sh)
        rgb[p] = r if r < 255 else 255
        rgb[p + 1] = g if g < 255 else 255
        rgb[p + 2] = b if b < 255 else 255
    return cv


def project(cam, p, scale, width, height):
    x, y, z = p
    cx = cam[0] * x + cam[1] * y + cam[2] * z + cam[3]
    cy = cam[4] * x + cam[5] * y + cam[6] * z + cam[7]
    return (int(cx * scale + width * 0.5), int(height * 0.5 - cy * scale))
