"""Export the built meshes to glTF 2.0 (.glb) for portable use."""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import build_models as B
import gltf


def export(name, parts):
    used = []
    for part in parts:
        if part["material"] not in used:
            used.append(part["material"])
    materials = [{"name": m, "base_color": list(B.MATERIALS[m]["base_color"]),
                   "metallic": B.MATERIALS[m]["metallic"],
                   "roughness": B.MATERIALS[m]["roughness"]} for m in used]
    out = []
    for part in parts:
        out.append({"name": part["name"], "positions": part["positions"],
                    "normals": part["normals"], "indices": part["indices"],
                    "material": used.index(part["material"])})
    path = os.path.join(B.OUT, name + ".glb")
    stats = gltf.write_glb(path, out, materials)
    return stats


def main():
    os.makedirs(B.OUT, exist_ok=True)
    parts, _ = B.build_white()
    print("white:", export("SM_WhitePuppy", parts))
    print("flower:", export("SM_WhitePuppy_Flower", B.build_white_flower()))
    parts, _ = B.build_tan()
    print("tan:", export("SM_TanPuppy", parts))


if __name__ == "__main__":
    main()
