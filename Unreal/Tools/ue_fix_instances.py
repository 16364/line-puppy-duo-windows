import sys, json
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp
import ue_capture

c = ue_capture.client()
def call(ts, tool, args):
    r = c.call("call_tool", {"toolset_name": ts, "tool_name": tool, "arguments": args})
    txt = r["result"]["content"][0]["text"]
    try:
        v = json.loads(txt)
        return v.get("returnValue", v) if isinstance(v, dict) else v
    except Exception:
        return txt
def j(x): return json.dumps(x, ensure_ascii=False)[:300]

OBJ = "editor_toolset.toolsets.object.ObjectTools"
ACT = "editor_toolset.toolsets.actor.ActorTools"
SC = "editor_toolset.toolsets.scene.SceneTools"
AST = "editor_toolset.toolsets.asset.AssetTools"

WHITE = "/Game/Characters/Maps/L_Showcase.L_Showcase:PersistentLevel.BP_WhitePuppy_C_0"
TAN = "/Game/Characters/Maps/L_Showcase.L_Showcase:PersistentLevel.BP_TanPuppy_C_0"

for actor, mapping in ((WHITE, {"Body": "/Game/Characters/Meshes/SM_WhitePuppy.SM_WhitePuppy",
                                "Flower": "/Game/Characters/Meshes/SM_WhitePuppy_Flower.SM_WhitePuppy_Flower"}),
                       (TAN, {"Body": "/Game/Characters/Meshes/SM_TanPuppy.SM_TanPuppy"})):
    comps = call(ACT, "get_components", {"actor": {"refPath": actor}})
    print(actor.split(":")[-1], "components:", j(comps))
    for comp in comps:
        name = comp["refPath"].split(":")[-1].split(".")[-1]
        if name in mapping:
            print("  set", name, j(call(OBJ, "set_properties", {"instance": comp,
                "values": json.dumps({"staticMesh": {"refPath": mapping[name]}})})))
            print("  read:", j(call(OBJ, "get_properties", {"instance": comp, "properties": ["staticMesh", "bVisible", "relativeLocation"]})))
    print("  transform:", j(call(ACT, "get_actor_transform", {"actor": {"refPath": actor}})))
    print("  bounds:", j(call(ACT, "get_actor_bounds", {"actor": {"refPath": actor}})))

print("save:", j(call(AST, "save_assets", {"asset_paths": []})))
ue_capture.capture("showcase_both", {"x": 0, "y": 300, "z": 42}, {"pitch": -4, "yaw": -90, "roll": 0})
