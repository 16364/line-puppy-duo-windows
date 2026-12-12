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
def j(x): return json.dumps(x, ensure_ascii=False)[:260]

OBJ = "editor_toolset.toolsets.object.ObjectTools"
BP = "editor_toolset.toolsets.blueprint.BlueprintTools"
ACT = "editor_toolset.toolsets.actor.ActorTools"
AST = "editor_toolset.toolsets.asset.AssetTools"

COMPS = [
    ("/Game/Characters/Blueprints/BP_WhitePuppy.BP_WhitePuppy_C:Body_GEN_VARIABLE",
     "/Game/Characters/Meshes/SM_WhitePuppy.SM_WhitePuppy"),
    ("/Game/Characters/Blueprints/BP_WhitePuppy.BP_WhitePuppy_C:Flower_GEN_VARIABLE",
     "/Game/Characters/Meshes/SM_WhitePuppy_Flower.SM_WhitePuppy_Flower"),
    ("/Game/Characters/Blueprints/BP_TanPuppy.BP_TanPuppy_C:Body_GEN_VARIABLE",
     "/Game/Characters/Meshes/SM_TanPuppy.SM_TanPuppy"),
]
for comp, mesh in COMPS:
    print("set", comp.split(":")[1], j(call(OBJ, "set_properties", {"instance": {"refPath": comp},
        "values": json.dumps({"staticMesh": {"refPath": mesh}})})))
    print("   readback:", j(call(OBJ, "get_properties", {"instance": {"refPath": comp}, "properties": ["staticMesh"]}))[:200])

for bp in ("/Game/Characters/Blueprints/BP_WhitePuppy.BP_WhitePuppy",
           "/Game/Characters/Blueprints/BP_TanPuppy.BP_TanPuppy"):
    print("compile", bp, j(call(BP, "compile_blueprint", {"blueprint": {"refPath": bp}})))
    print("components:", j(call(ACT, "get_components", {"actor": {"refPath": bp}})))

# floor material via overrideMaterials
floor_comp = {"refPath": "/Game/Characters/Maps/L_Showcase.L_Showcase:PersistentLevel.StaticMeshActor_1.FloorMesh"}
print("floor mesh:", j(call(OBJ, "set_properties", {"instance": floor_comp,
    "values": json.dumps({"staticMesh": {"refPath": "/Engine/BasicShapes/Plane.Plane"}})})))
print("floor mats:", j(call(OBJ, "set_properties", {"instance": floor_comp,
    "values": json.dumps({"overrideMaterials": [{"refPath": "/Game/Characters/Materials/M_StudioFloor.M_StudioFloor"}]})})))

print("save:", j(call(AST, "save_assets", {"asset_paths": []})))
ue_capture.capture("showcase_both", {"x": 0, "y": 300, "z": 42}, {"pitch": -4, "yaw": -90, "roll": 0})
