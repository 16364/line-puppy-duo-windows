"""Wavefront OBJ (+ .mtl) writer - pure stdlib.

parts: list of dicts {"name": str, "positions": [(x,y,z)], "normals": [(x,y,z)],
                       "indices": [i,...], "material": int}
materials: list of dicts {"name": str, "base_color": [r,g,b,a], "metallic": float, "roughness": float}
"""
import os


def write_obj(path, parts, materials, mtl_name=None):
    mtl_name = mtl_name or (os.path.splitext(os.path.basename(path))[0] + ".mtl")
    mtl_path = os.path.join(os.path.dirname(path), mtl_name)

    lines = ["# LinePuppyDuo SDF mesh", "mtllib " + mtl_name]
    v_offset = 1
    vn_offset = 1
    for part in parts:
        lines.append("o " + part["name"])
        lines.append("usemtl " + materials[part["material"]]["name"])
        for p in part["positions"]:
            lines.append("v %.6f %.6f %.6f" % (p[0], p[1], p[2]))
        for n in part["normals"]:
            lines.append("vn %.6f %.6f %.6f" % (n[0], n[1], n[2]))
        idx = part["indices"]
        for i in range(0, len(idx), 3):
            a = idx[i] + v_offset
            b = idx[i + 1] + v_offset
            c = idx[i + 2] + v_offset
            an = a + vn_offset
            bn = b + vn_offset
            cn = c + vn_offset
            lines.append("f %d//%d %d//%d %d//%d" % (a, an, b, bn, c, cn))
        v_offset += len(part["positions"])
        vn_offset += len(part["normals"])
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")

    mtl = ["# LinePuppyDuo materials"]
    for m in materials:
        c = m.get("base_color", [1, 1, 1, 1])
        mtl.append("newmtl " + m["name"])
        mtl.append("Kd %.6f %.6f %.6f" % (c[0], c[1], c[2]))
        mtl.append("Ka 0.000000 0.000000 0.000000")
        mtl.append("Ks 0.040000 0.040000 0.040000")
        mtl.append("Ns %.1f" % (2.0 / max(0.02, m.get("roughness", 0.6)) ** 2))
        mtl.append("d %.4f" % c[3])
        mtl.append("illum 2")
    with open(mtl_path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(mtl) + "\n")
    return {"obj": path, "mtl": mtl_path,
            "vertices": sum(len(p["positions"]) for p in parts),
            "triangles": sum(len(p["indices"]) for p in parts) // 3}
