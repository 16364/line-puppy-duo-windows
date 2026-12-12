"""Skin weights for the puppies (pure stdlib).

Method
  1. every part (torso, head, ears, arms, legs, tail) owns a handful of seed
     points; the geodesic distance from each vertex to the nearest seed of a
     part is a multi-source Dijkstra over the welded triangle mesh;
  2. part weights are inverse-distance weights  (d + eps)^-p  over the three
     nearest parts, which gives a smooth hand-over at shoulders / hips / neck;
  3. inside a part the weight is spread over the part's bone chain by the
     arc length of the vertex's closest point on the chain polyline, blended
     with a smoothstep around every interior joint;
  4. props (hearts, flower) are rigid: they are picked by colour / box and
     bound 100% to their prop bone;
  5. the four largest influences are kept and normalised.

The result is cached in  <cache_dir>/skin_<key>.bin / .json.
"""
import array
import json
import math
import os
import struct
import sys
import time

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from rig_common import Mesh, classify, geodesic, smoothstep
from rig_config import BONE_INDEX, BONES, PART_COLORS

EPS = 0.015
POWER = 4
MAX_PARTS = 3
MAX_INFLUENCES = 4


def chain_param(p, pts, cum):
    """Arc length of the closest point of p on the polyline pts."""
    best_d = 1e30
    best_s = 0.0
    for i in range(len(pts) - 1):
        a = pts[i]
        b = pts[i + 1]
        abx = b[0] - a[0]
        aby = b[1] - a[1]
        abz = b[2] - a[2]
        l2 = abx * abx + aby * aby + abz * abz
        px = p[0] - a[0]
        py = p[1] - a[1]
        pz = p[2] - a[2]
        if l2 > 1e-12:
            t = (px * abx + py * aby + pz * abz) / l2
            t = 0.0 if t < 0.0 else (1.0 if t > 1.0 else t)
        else:
            t = 0.0
        dx = px - abx * t
        dy = py - aby * t
        dz = pz - abz * t
        d = dx * dx + dy * dy + dz * dz
        if d < best_d:
            best_d = d
            best_s = cum[i] + t * math.sqrt(l2)
    return best_s


def chain_weights(s, n, cum, bw):
    """Partition of unity over n chain bones for arc length s."""
    if n == 1:
        return (1.0,)
    b = [0.0] * n
    for i in range(1, n):
        b[i] = smoothstep((s - cum[i]) / (2.0 * bw) + 0.5)
    w = [0.0] * n
    w[0] = 1.0 - b[1]
    for i in range(1, n - 1):
        w[i] = b[i] * (1.0 - b[i + 1])
    w[n - 1] = b[n - 1]
    return w


class Skin:
    """Per-welded-vertex skin: 4 bone indices + 4 weights."""

    def __init__(self, mesh, cfg, uj, uw, part_of):
        self.mesh = mesh
        self.cfg = cfg
        self.uj = uj
        self.uw = uw
        self.part_of = part_of

    # -- cache ------------------------------------------------------------
    def save(self, cache_dir):
        os.makedirs(cache_dir, exist_ok=True)
        key = self.cfg["key"]
        with open(os.path.join(cache_dir, "skin_%s.bin" % key), "wb") as fh:
            fh.write(bytes(bytearray(b for quad in self.uj for b in quad)))
            fh.write(array.array("f", [w for quad in self.uw for w in quad]).tobytes())
        meta = {
            "key": key,
            "welded_vertices": self.mesh.ucount,
            "bones": [b for b, _ in BONES],
            "part_of": self.part_of,
        }
        with open(os.path.join(cache_dir, "skin_%s.json" % key), "w", encoding="utf-8") as fh:
            json.dump(meta, fh)

    @staticmethod
    def load(mesh, cfg, cache_dir):
        key = cfg["key"]
        with open(os.path.join(cache_dir, "skin_%s.json" % key), "r", encoding="utf-8") as fh:
            meta = json.load(fh)
        with open(os.path.join(cache_dir, "skin_%s.bin" % key), "rb") as fh:
            raw = fh.read()
        nu = meta["welded_vertices"]
        if nu != mesh.ucount:
            raise ValueError("skin cache does not match the mesh")
        jb = raw[:nu * 4]
        wf = array.array("f")
        wf.frombytes(raw[nu * 4:nu * 4 + nu * 16])
        uj = [tuple(jb[i * 4:i * 4 + 4]) for i in range(nu)]
        uw = [tuple(wf[i * 4:i * 4 + 4]) for i in range(nu)]
        return Skin(mesh, cfg, uj, uw, meta["part_of"])

    # -- colours ----------------------------------------------------------
    def part_colors(self):
        """Vertex colours that show the part each vertex belongs to."""
        out = []
        for u in range(self.mesh.ucount):
            name = self.part_of[u]
            if name is None:
                out.append(bytes((128, 128, 128)))
            else:
                out.append(bytes(PART_COLORS.get(name, (128, 128, 128))))
        return out

    def weight_colors(self):
        """Vertex colours that show the dominant bone of each vertex."""
        out = []
        for u in range(self.mesh.ucount):
            b = self.uj[u][0]
            hue = (b * 0.61803398875) % 1.0
            import colorsys
            r, g, bl = colorsys.hsv_to_rgb(hue, 0.55, 1.0)
            out.append(bytes((int(r * 255), int(g * 255), int(bl * 255))))
        return out


def compute_skin(mesh, cfg, log=print):
    t0 = time.time()
    upos = mesh.upos
    nu = mesh.ucount
    parts = cfg["parts"]
    ucls = [classify(c) for c in mesh.ucol]

    # 1. rigid props
    hard = [-1] * nu
    hard_name = [None] * nu
    for hp in cfg.get("hard_parts", []):
        bi = BONE_INDEX[hp["bone"]]
        count = 0
        test = hp["test"]
        for u in range(nu):
            if hard[u] < 0 and test(upos[u], ucls[u]):
                hard[u] = bi
                hard_name[u] = hp["name"]
                count += 1
        log("hard part %-12s -> %-10s %6d verts" % (hp["name"], hp["bone"], count))

    # 2. geodesic distance to every part
    inv = []
    for part in parts:
        seeds = []
        for pt in part["seeds"]:
            u, d = mesh.nearest_unique(pt)
            if d > 0.05:
                log("WARNING seed %r of part %s is %.3f m from the surface" % (pt, part["name"], d))
            seeds.append(u)
        dist = geodesic(mesh, seeds)
        inv.append([1.0 / ((d + EPS) ** POWER) for d in dist])
        log("geodesic %-6s seeds %2d  (%.1fs)" % (part["name"], len(seeds), time.time() - t0))

    # 3. chain setup
    chains = []
    for part in parts:
        pts = [cfg["joints"][n] for n in part["chain"]]
        cum = [0.0]
        for i in range(len(pts) - 1):
            a = pts[i]
            b = pts[i + 1]
            cum.append(cum[-1] + math.sqrt((a[0] - b[0]) ** 2 + (a[1] - b[1]) ** 2 + (a[2] - b[2]) ** 2))
        chains.append(([BONE_INDEX[b] for b in part["bones"]], pts, cum, part["blend"]))

    # 4. per vertex
    uj = [None] * nu
    uw = [None] * nu
    part_of = [None] * nu
    nparts = len(parts)
    for u in range(nu):
        if hard[u] >= 0:
            uj[u] = (hard[u], 0, 0, 0)
            uw[u] = (1.0, 0.0, 0.0, 0.0)
            part_of[u] = hard_name[u]
            continue
        vals = [(inv[pi][u], pi) for pi in range(nparts)]
        vals.sort(reverse=True)
        top = vals[:MAX_PARTS]
        total = sum(v for v, _ in top)
        acc = {}
        best_part = None
        best_w = -1.0
        p = upos[u]
        for v, pi in top:
            pw = v / total
            if pw < 0.004:
                continue
            if pw > best_w:
                best_w = pw
                best_part = parts[pi]["name"]
            bones, pts, cum, bw = chains[pi]
            n = len(bones)
            if n == 1:
                acc[bones[0]] = acc.get(bones[0], 0.0) + pw
            else:
                s = chain_param(p, pts, cum)
                for bi, bwgt in zip(bones, chain_weights(s, n, cum, bw)):
                    if bwgt > 0.0:
                        acc[bi] = acc.get(bi, 0.0) + pw * bwgt
        items = sorted(acc.items(), key=lambda kv: -kv[1])[:MAX_INFLUENCES]
        total = sum(w for _, w in items)
        j = [0, 0, 0, 0]
        w = [0.0, 0.0, 0.0, 0.0]
        for k, (bi, bwgt) in enumerate(items):
            j[k] = bi
            w[k] = bwgt / total
        uj[u] = tuple(j)
        uw[u] = tuple(w)
        part_of[u] = best_part
    log("skin done: %d welded vertices in %.1fs" % (nu, time.time() - t0))
    return Skin(mesh, cfg, uj, uw, part_of)


def bone_segments(cfg):
    """(head, tail) pairs for drawing the skeleton over a preview."""
    j = cfg["joints"]
    segs = [
        (j["pelvis"], j["spine_01"]), (j["spine_01"], j["spine_02"]), (j["spine_02"], j["neck"]),
        (j["neck"], j["head"]), (j["head"], j["head_top"]),
        (j["upperarm_L"], j["lowerarm_L"]), (j["lowerarm_L"], j["hand_L"]), (j["hand_L"], j["hand_L_tip"]),
        (j["upperarm_R"], j["lowerarm_R"]), (j["lowerarm_R"], j["hand_R"]), (j["hand_R"], j["hand_R_tip"]),
        (j["thigh_L"], j["calf_L"]), (j["calf_L"], j["foot_L"]), (j["foot_L"], j["foot_L_tip"]),
        (j["thigh_R"], j["calf_R"]), (j["calf_R"], j["foot_R"]), (j["foot_R"], j["foot_R_tip"]),
        (j["tail_01"], j["tail_02"]), (j["tail_02"], j["tail_03"]), (j["tail_03"], j["tail_tip"]),
        (j["ear_L_01"], j["ear_L_02"]), (j["ear_L_02"], j["ear_L_tip"]),
        (j["ear_R_01"], j["ear_R_02"]), (j["ear_R_02"], j["ear_R_tip"]),
        (j["prop_L_01"], j["prop_L_02"]), (j["prop_L_02"], j["prop_L_tip"]),
        (j["prop_R_01"], j["prop_R_02"]), (j["prop_R_02"], j["prop_R_tip"]),
    ]
    return segs
