"""Dump TEXCOORD_0 of the first primitive as float32 pairs (for the colour sampler)."""
import struct
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from glb_io import Glb

glb_path, out_path = sys.argv[1], sys.argv[2]
g = Glb(glb_path)
prim = g.json["meshes"][0]["primitives"][0]
uv = g.accessor_flat(prim["attributes"]["TEXCOORD_0"])
with open(out_path, "wb") as fh:
    fh.write(struct.pack("<%df" % len(uv), *uv))
print("uv pairs", len(uv) // 2, "->", out_path)
