"""Deletes the imported puppy assets so they can be re-imported."""
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from ue_setup import AST, ROOT, STATES, Ue

ue = Ue()
for c in ("TanPuppy", "WhitePuppy"):
    paths = ["%s/%s/SK_%s" % (ROOT, c, c),
             "%s/%s/SK_%s_Skeleton" % (ROOT, c, c),
             "%s/%s/SK_%s_PhysicsAsset" % (ROOT, c, c)]
    paths += ["%s/%s/Animations/AS_%s_%s" % (ROOT, c, c, s) for s in STATES]
    paths += ["%s/%s/Materials/MI_%s" % (ROOT, c, c)]
    for path in paths:
        if ue.exists(path):
            print("delete", path, ue.call(AST, "delete", {"path": path}))
print("save:", ue.call(AST, "save_assets", {"asset_paths": []}))
