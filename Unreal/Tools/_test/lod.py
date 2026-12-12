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
AST = "editor_toolset.toolsets.asset.AssetTools"
for n in ("SM_WhitePuppy", "SM_WhitePuppy_Flower", "SM_TanPuppy"):
    p = "/Game/Characters/Meshes/" + n
    ref = {"refPath": p + "." + n}
    print(n, "lods:", call(SM, "get_lod_count", {"mesh": ref}),
          "tris:", call(SM, "get_triangle_count", {"mesh": ref}),
          "slots:", call(SM, "get_material_slots", {"mesh": ref}),
          "materials:", call(SM, "get_material", {"mesh": ref, "slot_name": "Tan" if n=="SM_TanPuppy" else ("Yellow" if "Flower" in n else "White")}))
    print("   gen lods:", json.dumps(call(SM, "generate_lods", {"mesh": ref}), ensure_ascii=False)[:200])
    print("   convex:", json.dumps(call(SM, "generate_convex_collisions", {"mesh": ref}), ensure_ascii=False)[:150])
print("save:", json.dumps(call(AST, "save_assets", {"asset_paths": []}), ensure_ascii=False)[:120])
