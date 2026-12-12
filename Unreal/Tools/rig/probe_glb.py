import json
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from glb_io import Glb

for path in sys.argv[1:]:
    g = Glb(path)
    d = g.describe()
    print("=====", path)
    print("bin bytes:", d["bin_bytes"], "skins:", d["skins"], "anims:", d["animations"],
          "ext:", d["extensionsUsed"])
    print("scenes:", json.dumps(d["scenes"])[:400])
    for n in d["nodes"]:
        print("node", json.dumps(n))
    for m in d["meshes"]:
        for p in m["primitives"]:
            print("mesh", m["i"], m["name"], "verts", p["vertex_count"], "idx", p["index_count"],
                  "mat", p["material"], "mode", p["mode"], "targets", p["target_count"])
            print("   attrs", list(p["attributes"].keys()))
            print("   min", p["min"], "max", p["max"])
    for i, m in enumerate(d["materials"]):
        print("material", i, json.dumps(m)[:500])
    for im in d["images"]:
        print("image", json.dumps(im))
    print("textures:", json.dumps(g.json.get("textures", []))[:400])
    print("samplers:", json.dumps(g.json.get("samplers", []))[:300])
