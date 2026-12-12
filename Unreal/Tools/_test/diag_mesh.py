import sys, json
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
from ue_mcp import UnrealMcp
c = UnrealMcp(); c.initialize()
def call(ts, tool, args):
    r = c.call("call_tool", {"toolset_name": ts, "tool_name": tool, "arguments": args})
    txt = r["result"]["content"][0]["text"]
    try:
        v = json.loads(txt)
        return v.get("returnValue", v) if isinstance(v, dict) else v
    except Exception:
        return txt
SM = "editor_toolset.toolsets.static_mesh.StaticMeshTools"
for n in ("SM_WhitePuppy", "SM_WhitePuppy_Flower", "SM_TanPuppy"):
    p = "/Game/Characters/Meshes/" + n
    print(n, "tris:", call(SM, "get_triangle_count", {"mesh": {"refPath": p + "." + n}}),
          "verts:", call(SM, "get_vertex_count", {"mesh": {"refPath": p + "." + n}}),
          "slots:", call(SM, "get_material_slots", {"mesh": {"refPath": p + "." + n}}))
    print("   bounds:", json.dumps(call(SM, "get_bounds", {"mesh": {"refPath": p + "." + n}}), ensure_ascii=False))
