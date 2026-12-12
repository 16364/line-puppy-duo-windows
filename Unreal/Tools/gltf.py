"""Minimal glTF 2.0 (.glb) writer - pure stdlib, no dependencies.

parts: list of dicts:
    {"name": str, "positions": [(x,y,z), ...], "normals": [(x,y,z), ...],
     "indices": [i0, i1, ...], "material": int}
materials: list of dicts:
    {"name": str, "base_color": [r,g,b,a], "metallic": float, "roughness": float}
"""
import json
import struct

FLOAT = 5126
UINT32 = 5125


def _pad(data, alignment, fill=b"\x00"):
    rem = len(data) % alignment
    if rem:
        data += fill * (alignment - rem)
    return data


def write_glb(path, parts, materials):
    bin_chunks = []
    views = []
    accessors = []

    def add_view(raw, target=None):
        offset = sum(len(c) for c in bin_chunks)
        bin_chunks.append(raw)
        view = {"buffer": 0, "byteOffset": offset, "byteLength": len(raw)}
        if target is not None:
            view["target"] = target
        views.append(view)
        return len(views) - 1

    primitives = []
    for part in parts:
        pos = part["positions"]
        nrm = part["normals"]
        idx = part["indices"]

        xs = [p[0] for p in pos]
        ys = [p[1] for p in pos]
        zs = [p[2] for p in pos]
        minp = [min(xs), min(ys), min(zs)]
        maxp = [max(xs), max(ys), max(zs)]

        pos_raw = struct.pack("<%df" % (3 * len(pos)), *[c for p in pos for c in p])
        pos_view = add_view(_pad(pos_raw, 4), 34962)
        accessors.append({
            "bufferView": pos_view, "componentType": FLOAT, "count": len(pos),
            "type": "VEC3", "min": minp, "max": maxp,
        })
        pos_acc = len(accessors) - 1

        nrm_raw = struct.pack("<%df" % (3 * len(nrm)), *[c for p in nrm for c in p])
        nrm_view = add_view(_pad(nrm_raw, 4), 34962)
        accessors.append({
            "bufferView": nrm_view, "componentType": FLOAT, "count": len(nrm),
            "type": "VEC3",
        })
        nrm_acc = len(accessors) - 1

        idx_raw = struct.pack("<%dI" % len(idx), *idx)
        idx_view = add_view(_pad(idx_raw, 4), 34963)
        accessors.append({
            "bufferView": idx_view, "componentType": UINT32, "count": len(idx),
            "type": "SCALAR",
        })
        idx_acc = len(accessors) - 1

        prim = {"attributes": {"POSITION": pos_acc, "NORMAL": nrm_acc},
                "indices": idx_acc, "mode": 4}
        if part.get("material") is not None:
            prim["material"] = part["material"]
        primitives.append(prim)

    bin_data = b"".join(bin_chunks)

    mats = []
    for m in materials:
        mats.append({
            "name": m["name"],
            "doubleSided": True,
            "pbrMetallicRoughness": {
                "baseColorFactor": m.get("base_color", [1, 1, 1, 1]),
                "metallicFactor": m.get("metallic", 0.0),
                "roughnessFactor": m.get("roughness", 0.6),
            },
        })

    gltf = {
        "asset": {"version": "2.0", "generator": "LinePuppyDuo SDF mesh builder"},
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": [{"mesh": 0, "name": parts[0].get("name", "Mesh") if parts else "Mesh"}],
        "meshes": [{"name": "mesh", "primitives": primitives}],
        "materials": mats,
        "accessors": accessors,
        "bufferViews": views,
        "buffers": [{"byteLength": len(bin_data)}],
    }

    json_bytes = _pad(json.dumps(gltf, separators=(",", ":")).encode("utf-8"), 4, b" ")
    bin_bytes = _pad(bin_data, 4, b"\x00")

    total = 12 + 8 + len(json_bytes) + 8 + len(bin_bytes)
    with open(path, "wb") as f:
        f.write(struct.pack("<III", 0x46546C67, 2, total))
        f.write(struct.pack("<II", len(json_bytes), 0x4E4F534A))
        f.write(json_bytes)
        f.write(struct.pack("<II", len(bin_bytes), 0x004E4942))
        f.write(bin_bytes)
    return {"path": path, "vertices": sum(len(p["positions"]) for p in parts),
            "triangles": sum(len(p["indices"]) for p in parts) // 3}


def cube(size=1.0):
    h = size / 2.0
    faces = [
        ((0, 0, h), (1, 0, 0), (0, 1, 0)),
        ((0, 0, -h), (-1, 0, 0), (0, -1, 0)),
        ((h, 0, 0), (0, 0, -1), (0, 1, 0)),
        ((-h, 0, 0), (0, 0, 1), (0, 1, 0)),
        ((0, h, 0), (1, 0, 0), (0, 0, -1)),
        ((0, -h, 0), (1, 0, 0), (0, 0, 1)),
    ]
    positions, normals, indices = [], [], []
    for origin, u, v in faces:
        n = (u[0] + v[0], u[1] + v[1], u[2] + v[2])
        base = len(positions)
        for su, sv in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            positions.append((origin[0] + u[0] * su * h + v[0] * sv * h,
                              origin[1] + u[1] * su * h + v[1] * sv * h,
                              origin[2] + u[2] * su * h + v[2] * sv * h))
            normals.append(n)
        indices += [base, base + 1, base + 2, base, base + 2, base + 3]
    return [{"name": "cube", "positions": positions, "normals": normals,
             "indices": indices, "material": 0}], [{"name": "Test", "base_color": [0.9, 0.4, 0.3, 1.0]}]
