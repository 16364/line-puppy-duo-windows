"""Extract embedded images of a .glb to a folder (pure stdlib)."""
import os
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from glb_io import Glb

glb_path, out_dir = sys.argv[1], sys.argv[2]
os.makedirs(out_dir, exist_ok=True)
g = Glb(glb_path)
for i, im in enumerate(g.json.get("images", [])):
    if "bufferView" not in im:
        continue
    raw = g.buffer_view_bytes(im["bufferView"])
    ext = ".png" if im.get("mimeType") == "image/png" else ".bin"
    name = (im.get("name") or ("image_%d" % i)) + ext
    path = os.path.join(out_dir, name)
    with open(path, "wb") as fh:
        fh.write(raw)
    print(path, len(raw))
