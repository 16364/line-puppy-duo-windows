"""Dims the lights of L_Showcase so the 3D puppies keep their colours."""
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from ue_setup import ACT, AST, OBJ, SC, Ue

FACTOR = float(sys.argv[1]) if len(sys.argv) > 1 else 0.55

ue = Ue()
ue.call(AST, "save_assets", {"asset_paths": []})
ue.call(SC, "load_level", {"level_path": "/Game/Characters/Maps/L_Showcase"})
for actor in ue.find(""):
    for comp in ue.call(ACT, "get_components", {"actor": actor}):
        try:
            cls = ue.call(OBJ, "get_class", {"instance": comp})["refPath"].split(".")[-1]
            if "Light" in cls and "Arrow" not in cls:
                current = ue.props(comp, ["intensity"])["intensity"]
                ue.set_props(comp, {"intensity": round(current * FACTOR, 3)}, strict=False)
                print(actor["refPath"].split(".")[-1], current, "->", round(current * FACTOR, 3))
        except Exception:
            pass
print("save:", ue.call(AST, "save_assets", {"asset_paths": []}))
