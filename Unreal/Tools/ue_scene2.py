import sys, json
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

c = UnrealMcp()
c.initialize()

def call(toolset, tool, args):
    r = c.call("call_tool", {"toolset_name": toolset, "tool_name": tool, "arguments": args})
    txt = r["result"]["content"][0]["text"]
    try:
        v = json.loads(txt)
        return v.get("returnValue", v) if isinstance(v, dict) else v
    except Exception:
        return txt

def j(x):
    return json.dumps(x, ensure_ascii=False)[:280]

AST = "editor_toolset.toolsets.asset.AssetTools"
SC = "editor_toolset.toolsets.scene.SceneTools"
ACT = "editor_toolset.toolsets.actor.ActorTools"
OBJ = "editor_toolset.toolsets.object.ObjectTools"
APP = "EditorToolset.EditorAppToolset"
MAP = "/Game/Characters/Maps/L_Showcase"

def place(name, cls, loc, rot=None, scale=None):
    xf = {"location": loc}
    if rot: xf["rotation"] = rot
    if scale: xf["scale"] = scale
    a = call(SC, "add_to_scene_from_class", {"actor_type": {"refPath": cls}, "name": name, "xform": xf})
    print("place", name, j(a))
    return a

w = place("BP_WhitePuppy_Inst", "/Game/Characters/Blueprints/BP_WhitePuppy.BP_WhitePuppy_C", {"x": -115, "y": 0, "z": 0})
t = place("BP_TanPuppy_Inst", "/Game/Characters/Blueprints/BP_TanPuppy.BP_TanPuppy_C", {"x": 115, "y": 0, "z": 0})
key = place("KeyLight", "/Script/Engine.DirectionalLight", {"x": -160, "y": 220, "z": 300},
            rot={"pitch": -38, "yaw": -32, "roll": 0})
fill = place("FillLight", "/Script/Engine.DirectionalLight", {"x": 220, "y": -180, "z": 180},
             rot={"pitch": -28, "yaw": 145, "roll": 0})
sky = place("SkyLight", "/Script/Engine.SkyLight", {"x": 0, "y": 0, "z": 220})
floor = place("StudioFloor", "/Script/Engine.StaticMeshActor", {"x": 0, "y": 0, "z": -1.5},
              scale={"x": 20, "y": 20, "z": 1})
if isinstance(floor, dict) and "refPath" in floor:
    comp = call(ACT, "add_component", {"owner": floor, "component_type": {"refPath": "/Script/Engine.StaticMeshComponent"}, "name": "FloorMesh"})
    call(OBJ, "set_properties", {"instance": comp, "values": json.dumps({"static_mesh": {"refPath": "/Engine/BasicShapes/Plane.Plane"}})})
    print("floor mesh set")

for a in (key, fill):
    call(OBJ, "set_properties", {"instance": a, "values": json.dumps({"intensity": 3.2})})
call(OBJ, "set_properties", {"instance": sky, "values": json.dumps({"intensity": 1.0})})

for a in (w, t, key, fill, sky, floor):
    if isinstance(a, dict) and "refPath" in a:
        call(SC, "save_actor", {"actor": a})
print("save map:", j(call(AST, "save_assets", {"asset_paths": [MAP]})))

print("camera:", j(call(APP, "SetCameraTransform", {"transform": {
    "location": {"x": 0, "y": 300, "z": 42},
    "rotation": {"pitch": -4, "yaw": -90, "roll": 0}}})))
