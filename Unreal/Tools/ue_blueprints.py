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

MAT = "editor_toolset.toolsets.material.MaterialTools"
OBJ = "editor_toolset.toolsets.object.ObjectTools"
BP = "editor_toolset.toolsets.blueprint.BlueprintTools"
ACT = "editor_toolset.toolsets.actor.ActorTools"
AST = "editor_toolset.toolsets.asset.AssetTools"

# --- rebuild the clay white material from scratch
for p in ("/Game/Characters/Materials/M_ClayWhite", "/Game/Characters/Materials/M_Probe"):
    print("delete", p, json.dumps(call(AST, "delete", {"path": p}), ensure_ascii=False)[:120])

m = call(MAT, "create_material", {"folder_path": "/Game/Characters/Materials", "asset_name": "M_ClayWhite"})
col = call(MAT, "add_expression", {"material_or_function": m,
    "expression_class": {"refPath": "/Script/Engine.MaterialExpressionConstant3Vector"}, "x": -420, "y": -120})
call(OBJ, "set_properties", {"instance": col, "values": json.dumps({"constant": {"r": 0.965, "g": 0.955, "b": 0.935, "a": 1.0}})})
call(MAT, "connect_to_output", {"expression": col, "output_name": "", "material_property": "MP_BaseColor"})
rgh = call(MAT, "add_expression", {"material_or_function": m,
    "expression_class": {"refPath": "/Script/Engine.MaterialExpressionConstant"}, "x": -420, "y": 140})
call(OBJ, "set_properties", {"instance": rgh, "values": json.dumps({"r": 0.62})})
call(MAT, "connect_to_output", {"expression": rgh, "output_name": "", "material_property": "MP_Roughness"})
call(MAT, "recompile", {"material_or_function": m})
call(SM := "editor_toolset.toolsets.static_mesh.StaticMeshTools", "set_material", {
    "mesh": {"refPath": "/Game/Characters/Meshes/SM_WhitePuppy.SM_WhitePuppy"},
    "slot_name": "White",
    "material": {"refPath": "/Game/Characters/Materials/M_ClayWhite.M_ClayWhite"}})
print("white material rebuilt")

# --- blueprints
def make_bp(name, comps):
    path = "/Game/Characters/Blueprints/" + name
    if call(AST, "exists", {"asset_path": path}):
        call(AST, "delete", {"path": path})
    b = call(BP, "create", {"folder_path": "/Game/Characters/Blueprints", "asset_name": name,
                            "asset_type": {"refPath": "/Script/Engine.Actor"}})
    print("bp", name, json.dumps(b, ensure_ascii=False)[:200])
    for cname, mesh in comps:
        comp = call(ACT, "add_component", {"owner": b, "component_type": {"refPath": "/Script/Engine.StaticMeshComponent"},
                                           "name": cname})
        print("  comp", cname, json.dumps(comp, ensure_ascii=False)[:200])
        call(OBJ, "set_properties", {"instance": comp, "values": json.dumps({"static_mesh": {"refPath": mesh}})})
    call(BP, "compile_blueprint", {"blueprint": b})
    return b

make_bp("BP_WhitePuppy", [
    ("Body", "/Game/Characters/Meshes/SM_WhitePuppy.SM_WhitePuppy"),
    ("Flower", "/Game/Characters/Meshes/SM_WhitePuppy_Flower.SM_WhitePuppy_Flower"),
])
make_bp("BP_TanPuppy", [
    ("Body", "/Game/Characters/Meshes/SM_TanPuppy.SM_TanPuppy"),
])
print("save:", json.dumps(call(AST, "save_assets", {"asset_paths": []}), ensure_ascii=False)[:200])
