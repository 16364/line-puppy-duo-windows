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
        if isinstance(v, dict) and "returnValue" in v:
            return v["returnValue"]
        return v
    except Exception:
        return txt

AST = "editor_toolset.toolsets.asset.AssetTools"
SC = "editor_toolset.toolsets.scene.SceneTools"
ACT = "editor_toolset.toolsets.actor.ActorTools"
OBJ = "editor_toolset.toolsets.object.ObjectTools"
MAT = "editor_toolset.toolsets.material.MaterialTools"

MAP_DIR = "/Game/Characters/Maps"
MAP = MAP_DIR + "/L_Showcase"

def j(x):
    return json.dumps(x, ensure_ascii=False)[:300]

if call(AST, "exists", {"asset_path": MAP}):
    call(AST, "delete", {"path": MAP})
call(AST, "create_folder", {"path": MAP_DIR})
print("dup:", j(call(AST, "duplicate", {"path": "/Engine/Maps/Templates/Template_Default", "new_path": MAP})))
print("load:", j(call(SC, "load_level", {"level_path": MAP})))
print("current:", j(call(SC, "get_current_level", {})))

# studio floor material
fm = call(MAT, "create_material", {"folder_path": "/Game/Characters/Materials", "asset_name": "M_StudioFloor"})
col = call(MAT, "add_expression", {"material_or_function": fm,
    "expression_class": {"refPath": "/Script/Engine.MaterialExpressionConstant3Vector"}, "x": -420, "y": -120})
call(OBJ, "set_properties", {"instance": col, "values": json.dumps({"constant": {"r": 0.86, "g": 0.86, "b": 0.88, "a": 1.0}})})
call(MAT, "connect_to_output", {"expression": col, "output_name": "", "material_property": "MP_BaseColor"})
rgh = call(MAT, "add_expression", {"material_or_function": fm,
    "expression_class": {"refPath": "/Script/Engine.MaterialExpressionConstant"}, "x": -420, "y": 140})
call(OBJ, "set_properties", {"instance": rgh, "values": json.dumps({"r": 0.92})})
call(MAT, "connect_to_output", {"expression": rgh, "output_name": "", "material_property": "MP_Roughness"})
call(MAT, "recompile", {"material_or_function": fm})

def place(name, cls, loc, rot=None, scale=None):
    xf = {"location": loc}
    if rot: xf["rotation"] = rot
    if scale: xf["scale"] = scale
    a = call(SC, "add_to_scene_from_class", {"actor_type": {"refPath": cls}, "name": name, "xform": xf})
    print("place", name, j(a))
    return a

w = place("BP_WhitePuppy_Inst", "/Game/Characters/Blueprints/BP_WhitePuppy.BP_WhitePuppy_C", {"x": -115, "y": 0, "z": 0})
t = place("BP_TanPuppy_Inst", "/Game/Characters/Blueprints/BP_TanPuppy.BP_TanPuppy_C", {"x": 115, "y": 0, "z": 0})

key = place("KeyLight", "/Script/Engine.DirectionalLight", {"x": -120, "y": 180, "z": 260},
            rot={"pitch": -42, "yaw": -35, "roll": 0})
fill = place("FillLight", "/Script/Engine.DirectionalLight", {"x": 160, "y": -140, "z": 150},
             rot={"pitch": -25, "yaw": 140, "roll": 0})
sky = place("SkyLight", "/Script/Engine.SkyLight", {"x": 0, "y": 0, "z": 200})
sky2 = place("SkyLightFill", "/Script/Engine.SkyLight", {"x": 0, "y": 0, "z": 220})

floor = place("StudioFloor", "/Script/Engine.StaticMeshActor", {"x": 0, "y": 0, "z": -1.5},
              scale={"x": 18, "y": 18, "z": 1})
if isinstance(floor, dict) and "refPath" in floor:
    comp = call(ACT, "add_component", {"owner": floor, "component_type": {"refPath": "/Script/Engine.StaticMeshComponent"}, "name": "FloorMesh"})
    print("floor comp:", j(comp))
    call(OBJ, "set_properties", {"instance": comp, "values": json.dumps({"static_mesh": {"refPath": "/Engine/BasicShapes/Plane.Plane"}})})
    call(OBJ, "set_properties", {"instance": comp, "values": json.dumps({"static_materials": [{"material_interface": {"refPath": "/Game/Characters/Materials/M_StudioFloor.M_StudioFloor"}}]})})
    print("floor mats set")

for a in (key, fill):
    if isinstance(a, dict) and "refPath" in a:
        call(OBJ, "set_properties", {"instance": a, "values": json.dumps({"intensity": 3.0})})
for a in (sky, sky2):
    if isinstance(a, dict) and "refPath" in a:
        call(OBJ, "set_properties", {"instance": a, "values": json.dumps({"intensity": 1.0})})

for a in (w, t, key, fill, sky, sky2, floor):
    if isinstance(a, dict) and "refPath" in a:
        call(SC, "save_actor", {"actor": a})
print("save map:", j(call(AST, "save_assets", {"asset_paths": [MAP]})))
print("actors:", j(call(SC, "find_actors", {})))
