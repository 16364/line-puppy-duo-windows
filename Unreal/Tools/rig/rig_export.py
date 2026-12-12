"""Writes the rigged, animated .glb of one character (pure stdlib).

    python rig_export.py <tan|white> <out.glb> [--fps 30]

Layout of the file:
    scene
      Armature
        root -> pelvis -> ...           (29 joints, identity bind rotation)
        <asset>_Mesh (skinned)          (skin 0, joints = the 29 bones)
    13 animations, one per pet state, sampled at --fps with linear keys.
Materials / textures are left out on purpose: the UE import assigns the
already imported Material_001 instance to the skeletal mesh.
"""
import math
import os
import struct
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from glb_io import FLOAT, UINT8, UINT32, GlbBuilder
from rig_anims import ANIMS, ORDER, duration
from rig_build_skin import OUT, load_mesh
from rig_config import BONE_INDEX, BONE_PARENT, BONES
from rig_pose import bind_offsets, euler_quat
from rig_skin import Skin

MATERIAL_NAME = "Material_001"


def build_glb(key, out_path, fps=30, log=print):
    cfg = None
    from rig_config import CHARACTERS
    cfg = CHARACTERS[key]
    mesh = load_mesh(key)
    skin = Skin.load(mesh, cfg, OUT)
    j = cfg["joints"]
    nb = len(BONES)
    b = GlbBuilder()
    n = mesh.count

    # ---- mesh -----------------------------------------------------------
    pos = mesh.pos
    flat = [c for p in pos for c in p]
    mn = [min(flat[i::3]) for i in range(3)]
    mx = [max(flat[i::3]) for i in range(3)]
    a_pos = b.add_accessor(struct.pack("<%df" % (3 * n), *flat), FLOAT, n, "VEC3", 34962, (mn, mx))
    flat = [c for v in mesh.nrm for c in v]
    a_nrm = b.add_accessor(struct.pack("<%df" % (3 * n), *flat), FLOAT, n, "VEC3", 34962)
    flat = [c for v in mesh.uv for c in v]
    a_uv = b.add_accessor(struct.pack("<%df" % (2 * n), *flat), FLOAT, n, "VEC2", 34962)
    remap = mesh.remap
    jb = bytearray(n * 4)
    wf = [0.0] * (n * 4)
    for i in range(n):
        u = remap[i]
        jj = skin.uj[u]
        ww = skin.uw[u]
        o = i * 4
        jb[o] = jj[0]
        jb[o + 1] = jj[1]
        jb[o + 2] = jj[2]
        jb[o + 3] = jj[3]
        wf[o] = ww[0]
        wf[o + 1] = ww[1]
        wf[o + 2] = ww[2]
        wf[o + 3] = ww[3]
    a_jnt = b.add_accessor(bytes(jb), UINT8, n, "VEC4", 34962)
    a_wgt = b.add_accessor(struct.pack("<%df" % (4 * n), *wf), FLOAT, n, "VEC4", 34962)
    a_idx = b.add_accessor(struct.pack("<%dI" % len(mesh.idx), *mesh.idx), UINT32, len(mesh.idx), "SCALAR", 34963)

    # ---- skeleton -------------------------------------------------------
    ibm = []
    for name, _ in BONES:
        p = j[name]
        ibm += [1.0, 0.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 0.0, 1.0, 0.0, -p[0], -p[1], -p[2], 1.0]
    a_ibm = b.add_accessor(struct.pack("<%df" % len(ibm), *ibm), FLOAT, nb, "MAT4")

    offsets = bind_offsets(cfg)
    nodes = [{"name": "Armature", "children": [1, nb + 1]}]
    for i, (name, _) in enumerate(BONES):
        node = {"name": name, "translation": [offsets[i][0], offsets[i][1], offsets[i][2]]}
        kids = [k + 1 for k in range(nb) if BONE_PARENT[k] == i]
        if kids:
            node["children"] = kids
        nodes.append(node)
    nodes.append({"name": "SK_" + cfg["asset_name"], "mesh": 0, "skin": 0})

    # ---- animations -----------------------------------------------------
    animations = []
    for anim_name in ORDER:
        a = ANIMS[anim_name]
        total = duration(anim_name)
        steps = max(1, int(round(total * fps)))
        times = [k / float(fps) for k in range(steps + 1)]
        poses = [a["fn"](t % a["loop"] if t < total else 0.0, cfg) for t in times]
        # a looped animation must end exactly where it started
        poses[-1] = poses[0] if anim_name != "Spin" else poses[-1]
        t_acc = b.add_accessor(struct.pack("<%df" % len(times), *times), FLOAT, len(times), "SCALAR",
                               None, ([times[0]], [times[-1]]))
        samplers = []
        channels = []
        for i, (bone, _) in enumerate(BONES):
            rot = [euler_quat(*p[bone]) if bone in p else (0.0, 0.0, 0.0, 1.0) for p in poses]
            if any(abs(q[0]) + abs(q[1]) + abs(q[2]) > 1e-6 for q in rot) or bone == "root":
                flat = [c for q in rot for c in q]
                acc = b.add_accessor(struct.pack("<%df" % len(flat), *flat), FLOAT, len(rot), "VEC4")
                samplers.append({"input": t_acc, "output": acc, "interpolation": "LINEAR"})
                channels.append({"sampler": len(samplers) - 1,
                                 "target": {"node": i + 1, "path": "rotation"}})
            if any(bone + ".pos" in p for p in poses):
                off = offsets[i]
                trs = []
                for p in poses:
                    d = p.get(bone + ".pos", (0.0, 0.0, 0.0))
                    trs.append((off[0] + d[0], off[1] + d[1], off[2] + d[2]))
                flat = [c for v in trs for c in v]
                acc = b.add_accessor(struct.pack("<%df" % len(flat), *flat), FLOAT, len(trs), "VEC3")
                samplers.append({"input": t_acc, "output": acc, "interpolation": "LINEAR"})
                channels.append({"sampler": len(samplers) - 1,
                                 "target": {"node": i + 1, "path": "translation"}})
            if any(bone + ".scale" in p for p in poses):
                scs = [p.get(bone + ".scale", (1.0, 1.0, 1.0)) for p in poses]
                flat = [c for v in scs for c in v]
                acc = b.add_accessor(struct.pack("<%df" % len(flat), *flat), FLOAT, len(scs), "VEC3")
                samplers.append({"input": t_acc, "output": acc, "interpolation": "LINEAR"})
                channels.append({"sampler": len(samplers) - 1,
                                 "target": {"node": i + 1, "path": "scale"}})
        animations.append({"name": "AS_" + cfg["asset_name"] + "_" + anim_name,
                           "samplers": samplers, "channels": channels})
        log("anim %-10s %5.2fs  %3d keys  %2d channels" % (anim_name, total, len(times), len(channels)))

    gltf = {
        "asset": {"version": "2.0", "generator": "LinePuppyDuo rig pipeline"},
        "scene": 0,
        "scenes": [{"name": "Scene", "nodes": [0]}],
        "nodes": nodes,
        "meshes": [{
            # the mesh name becomes the folder the importer creates, so it
            # stays the character name - the node name is the asset name
            "name": cfg["asset_name"],
            "primitives": [{
                "attributes": {"POSITION": a_pos, "NORMAL": a_nrm, "TEXCOORD_0": a_uv,
                               "JOINTS_0": a_jnt, "WEIGHTS_0": a_wgt},
                "indices": a_idx, "material": 0, "mode": 4,
            }],
        }],
        "materials": [{"name": MATERIAL_NAME,
                       "pbrMetallicRoughness": {"baseColorFactor": [1.0, 1.0, 1.0, 1.0],
                                                "metallicFactor": 0.0, "roughnessFactor": 0.6}}],
        "skins": [{"name": "SK_" + cfg["asset_name"] + "_Skeleton", "joints": list(range(1, nb + 1)),
                   "skeleton": 1, "inverseBindMatrices": a_ibm}],
        "animations": animations,
    }
    info = b.finish(out_path, gltf)
    log("wrote %s  %.1f MB  verts %d  tris %d" % (out_path, info["bytes"] / 1e6, n, len(mesh.idx) // 3))
    return info


def main():
    args = sys.argv[1:]
    key = args[0]
    out = args[1]
    fps = int(args[args.index("--fps") + 1]) if "--fps" in args else 30
    os.makedirs(os.path.dirname(out), exist_ok=True)
    build_glb(key, out, fps)


if __name__ == "__main__":
    main()
