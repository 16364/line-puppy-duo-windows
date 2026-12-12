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
SM = "editor_toolset.toolsets.static_mesh.StaticMeshTools"
AST = "editor_toolset.toolsets.asset.AssetTools"

SPEC = [
    ("M_ClayWhite", (0.965, 0.955, 0.935), 0.62),
    ("M_ClayTan",   (0.880, 0.690, 0.470), 0.60),
    ("M_ClayBlack", (0.045, 0.045, 0.048), 0.33),
    ("M_ClayPink",  (0.950, 0.550, 0.630), 0.44),
    ("M_ClayYellow",(0.980, 0.820, 0.330), 0.50),
    ("M_ClayGreen", (0.360, 0.630, 0.310), 0.55),
]

for name, rgb, rough in SPEC:
    path = "/Game/Characters/Materials/" + name
    existing = call(AST, "exists", {"asset_path": path})
    if existing:
        call(AST, "delete", {"asset_paths": [path]})
    m = call(MAT, "create_material", {"folder_path": "/Game/Characters/Materials", "asset_name": name})
    if isinstance(m, str):
        print("!! create failed", name, m); continue
    col = call(MAT, "add_expression", {
        "material_or_function": m,
        "expression_class": {"refPath": "/Script/Engine.MaterialExpressionConstant3Vector"},
        "x": -420, "y": -120})
    call(OBJ, "set_properties", {"instance": col,
        "values": json.dumps({"constant": {"r": rgb[0], "g": rgb[1], "b": rgb[2], "a": 1.0}})})
    call(MAT, "connect_to_output", {"expression": col, "output_name": "", "material_property": "MP_BaseColor"})
    rgh = call(MAT, "add_expression", {
        "material_or_function": m,
        "expression_class": {"refPath": "/Script/Engine.MaterialExpressionConstant"},
        "x": -420, "y": 140})
    call(OBJ, "set_properties", {"instance": rgh, "values": json.dumps({"r": rough})})
    call(MAT, "connect_to_output", {"expression": rgh, "output_name": "", "material_property": "MP_Roughness"})
    res = call(MAT, "recompile", {"material_or_function": m})
    print(name, "->", json.dumps(res, ensure_ascii=False)[:200])

ASSIGN = [
    ("/Game/Characters/Meshes/SM_WhitePuppy", {"White": "M_ClayWhite", "Black": "M_ClayBlack", "Pink": "M_ClayPink"}),
    ("/Game/Characters/Meshes/SM_TanPuppy", {"Tan": "M_ClayTan", "Black": "M_ClayBlack", "Pink": "M_ClayPink"}),
    ("/Game/Characters/Meshes/SM_WhitePuppy_Flower", {"Yellow": "M_ClayYellow", "Green": "M_ClayGreen"}),
]
for mesh_path, mapping in ASSIGN:
    for slot, mat in mapping.items():
        r = call(SM, "set_material", {
            "mesh": {"refPath": mesh_path + "." + mesh_path.split("/")[-1]},
            "slot_name": slot,
            "material": {"refPath": "/Game/Characters/Materials/" + mat + "." + mat}})
        print("assign", mesh_path.split("/")[-1], slot, "->", mat, json.dumps(r, ensure_ascii=False)[:120])

print("save:", json.dumps(call(AST, "save_assets", {"asset_paths": []}), ensure_ascii=False)[:300])
