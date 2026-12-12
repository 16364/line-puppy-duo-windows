import sys, json
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp

c = UnrealMcp()
c.initialize()

def call(toolset, tool, args):
    r = c.call("call_tool", {"toolset_name": toolset, "tool_name": tool, "arguments": args})
    txt = r["result"]["content"][0]["text"]
    try:
        return json.loads(txt).get("returnValue")
    except Exception:
        return txt

MAT = "editor_toolset.toolsets.material.MaterialTools"
OBJ = "editor_toolset.toolsets.object.ObjectTools"

m = call(MAT, "create_material", {"folder_path": "/Game/Characters/Materials", "asset_name": "M_ClayWhite"})
print("created:", m)
node = call(MAT, "add_expression", {
    "material_or_function": m,
    "expression_class": {"refPath": "/Script/Engine.MaterialExpressionConstant3Vector"},
    "x": -300, "y": 0})
print("node:", node)
props = call(OBJ, "list_properties", {"instance": node})
print("props:", json.dumps(props, ensure_ascii=False)[:2000])
