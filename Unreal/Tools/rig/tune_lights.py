"""Sets the studio lights and (optionally) the character specular factor.

    python tune_lights.py key=0.8 fill=70 rim=55 [specular=0.4]

The level is loaded first, so the script can be used while iterating on the
sprite sheet look.
"""
import sys

sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\rig")
from ue_setup import ACT, AST, MI, ROOT, SC, Ue

LIGHTS = {"key": "KeyLight", "fill": "FillLight", "rim": "RimLight"}


def main():
    ue = Ue()
    ue.call(AST, "save_assets", {"asset_paths": []})
    ue.call(SC, "load_level", {"level_path": ROOT + "/Maps/L_SpriteStudio"})

    for arg in sys.argv[1:]:
        name, value = arg.split("=")
        value = float(value)
        if name == "specular":
            for c in ("TanPuppy", "WhitePuppy"):
                inst = "%s/%s/Materials/MI_%s" % (ROOT, c, c)
                print("specular", c, ue.call(MI, "set_scalar_parameter", {
                    "instance": ue.ref(inst), "name": "SpecularFactor", "value": value}))
            continue

        actor = ue.find(LIGHTS[name])
        if not actor:
            print(name, "light missing")
            continue
        for comp in ue.call(ACT, "get_components", {"actor": actor[0]}):
            try:
                ue.set_props(comp, {"intensity": value}, strict=False)
            except Exception as exc:
                print("  ", comp["refPath"].split(".")[-1], exc)
        print(name, "->", value)

    print("save:", ue.call(AST, "save_assets", {"asset_paths": []}))


if __name__ == "__main__":
    main()
